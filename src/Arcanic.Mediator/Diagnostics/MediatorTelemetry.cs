using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Arcanic.Mediator.Diagnostics;

/// <summary>
/// The activity source and meter shared by the command, query and event modules.
/// </summary>
/// <remarks>
/// <para>
/// Both are static: dispatchers are cached process-wide and are not resolved from the container. Every method is
/// cheap when nobody listens, and callers check <see cref="IsEnabled"/> before doing any instrumentation work.
/// </para>
/// <para>
/// Kept in sync with <c>EndpointTelemetry</c> in Arcanic.Endpoints (github.com/arcanic-kit/Endpoints): the two
/// libraries share no package, so <see cref="RecordException"/>, <see cref="DescribeWithoutMessages"/>, the
/// cancellation rule (<see cref="IsCancellation"/>, <c>IsRequestAborted</c> there) and <c>TypeNames</c> are copies.
/// A fix to one belongs in the other, so that traces of both libraries read the same.
/// </para>
/// </remarks>
internal static class MediatorTelemetry
{
    internal const string MessageKindTag = "arcanic.mediator.message.kind";
    internal const string MessageTypeTag = "arcanic.mediator.message.type";
    internal const string HandlerTypeTag = "arcanic.mediator.handler.type";
    internal const string BehaviorTypeTag = "arcanic.mediator.behavior.type";
    internal const string ErrorTypeTag = "error.type";

    // Created without a version, so traces and metrics carry no instrumentation scope version.
    internal static readonly ActivitySource ActivitySource = new(ArcanicMediatorDiagnostics.ActivitySourceName);

    internal static readonly Meter Meter = new(ArcanicMediatorDiagnostics.MeterName);

    /// <summary>
    /// Duration of a dispatch, in seconds. Bucket boundaries suit in-process calls, from 100 µs to 10 s.
    /// </summary>
    internal static readonly Histogram<double> DispatchDuration = Meter.CreateHistogram(
        ArcanicMediatorDiagnostics.DispatchDurationMetricName,
        unit: "s",
        description: "Duration of command, query and event dispatches, including pipeline behaviors and pre/post handlers.",
        tags: null,
        advice: new InstrumentAdvice<double>
        {
            HistogramBucketBoundaries = [0.0001, 0.0005, 0.001, 0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
        });

    private static readonly ConcurrentDictionary<(PipelineStep Step, Type Type), string> StepSpanNames = new();

    /// <summary>
    /// Exceptions already attached to a span. An exception bubbles through every span around the step that threw it;
    /// attaching it (with its stack trace) only to the first keeps traces small. Weak keys, so nothing is retained.
    /// </summary>
    private static readonly ConditionalWeakTable<Exception, object?> RecordedExceptions = new();

    private static volatile bool _recordExceptionMessages = true;

    /// <summary>
    /// Whether span statuses and exception events include <see cref="Exception.Message"/>, which may contain user
    /// input. Process-wide, like the activity source itself; set through <c>AddTelemetry</c>.
    /// </summary>
    internal static bool RecordExceptionMessages
    {
        get => _recordExceptionMessages;
        set => _recordExceptionMessages = value;
    }

    /// <summary>
    /// <c>true</c> when a trace or metric listener is subscribed, so a dispatch must be instrumented.
    /// </summary>
    internal static bool IsEnabled => ActivitySource.HasListeners() || DispatchDuration.Enabled;

    /// <summary>
    /// <c>true</c> when a trace listener is subscribed, so every pipeline step must run inside its own span.
    /// </summary>
    internal static bool IsTracingEnabled => ActivitySource.HasListeners();

    /// <summary>
    /// Starts the span covering a whole send or publish, or returns <c>null</c> when it is not sampled.
    /// </summary>
    internal static Activity? StartDispatch<TMessage>(MessageKind kind)
    {
        var name = kind == MessageKind.Event
            ? MessageTypeInfo<TMessage>.PublishSpanName
            : MessageTypeInfo<TMessage>.SendSpanName;

        var activity = ActivitySource.StartActivity(name, ActivityKind.Internal);

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(MessageKindTag, GetKindName(kind));
            activity.SetTag(MessageTypeTag, MessageTypeInfo<TMessage>.FullName);
        }

        return activity;
    }

    /// <summary>
    /// Runs one pipeline step (a behavior, a pre-handler, the handler or a post-handler) inside its own span.
    /// </summary>
    /// <remarks>
    /// The span starts inside this async method so <see cref="Activity.Current"/> stays scoped to the step: once it
    /// completes, the caller's current activity is unchanged and the next step becomes a sibling, not a child.
    /// Callers only reach this when <see cref="IsTracingEnabled"/> is <c>true</c>, from a separate method, so the
    /// closure for <paramref name="step"/> is never allocated on the untraced path.
    /// </remarks>
    /// <param name="stepKind">The kind of step, which names the span.</param>
    /// <param name="componentType">The behavior or handler class.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">The token the step runs with. A cancellation through it is not an error.</param>
    internal static async Task<TResult> TraceStepAsync<TMessage, TResult>(PipelineStep stepKind, Type componentType,
        Func<Task<TResult>> step, CancellationToken cancellationToken)
    {
        using var activity = StartStep<TMessage>(stepKind, componentType);

        try
        {
            return await step().ConfigureAwait(false);
        }
        catch (Exception ex) when (!IsCancellation(ex, cancellationToken))
        {
            RecordException(activity, ex);
            throw;
        }
    }

    /// <inheritdoc cref="TraceStepAsync{TMessage, TResult}(PipelineStep, Type, Func{Task{TResult}}, CancellationToken)"/>
    internal static async Task TraceStepAsync<TMessage>(PipelineStep stepKind, Type componentType, Func<Task> step,
        CancellationToken cancellationToken)
    {
        using var activity = StartStep<TMessage>(stepKind, componentType);

        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception ex) when (!IsCancellation(ex, cancellationToken))
        {
            RecordException(activity, ex);
            throw;
        }
    }

    // The overloads without a token are what the 11.1.0 command, query and event packages call. Those packages accept
    // a newer Arcanic.Mediator, so these must stay: removing them would fail with MissingMethodException at runtime.

    /// <inheritdoc cref="TraceStepAsync{TMessage, TResult}(PipelineStep, Type, Func{Task{TResult}}, CancellationToken)"/>
    internal static Task<TResult> TraceStepAsync<TMessage, TResult>(PipelineStep stepKind, Type componentType,
        Func<Task<TResult>> step) =>
        TraceStepAsync<TMessage, TResult>(stepKind, componentType, step, CancellationToken.None);

    /// <inheritdoc cref="TraceStepAsync{TMessage, TResult}(PipelineStep, Type, Func{Task{TResult}}, CancellationToken)"/>
    internal static Task TraceStepAsync<TMessage>(PipelineStep stepKind, Type componentType, Func<Task> step) =>
        TraceStepAsync<TMessage>(stepKind, componentType, step, CancellationToken.None);

    /// <summary>
    /// <c>true</c> when <paramref name="exception"/> is the cancellation the caller asked for through
    /// <paramref name="cancellationToken"/>, which telemetry doesn't count as an error. A cancellation the token
    /// didn't request, such as an HTTP client's timeout inside a handler, still is one.
    /// </summary>
    internal static bool IsCancellation(Exception exception, CancellationToken cancellationToken) =>
        exception is OperationCanceledException && cancellationToken.IsCancellationRequested;

    /// <summary>
    /// Starts the span of one pipeline step, for example <c>Handle CreateProductCommandHandler</c>, or returns
    /// <c>null</c> when it is not sampled.
    /// </summary>
    private static Activity? StartStep<TMessage>(PipelineStep stepKind, Type componentType)
    {
        var name = StepSpanNames.GetOrAdd((stepKind, componentType),
            static key => GetStepVerb(key.Step) + " " + TypeNames.GetDisplayName(key.Type));
        var activity = ActivitySource.StartActivity(name, ActivityKind.Internal);

        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(stepKind == PipelineStep.Behavior ? BehaviorTypeTag : HandlerTypeTag,
                TypeNames.GetFullName(componentType));
            activity.SetTag(MessageTypeTag, MessageTypeInfo<TMessage>.FullName);
        }

        return activity;
    }

    private static string GetStepVerb(PipelineStep step) => step switch
    {
        PipelineStep.Behavior => "Behavior",
        PipelineStep.PreHandler => "PreHandle",
        PipelineStep.PostHandler => "PostHandle",
        _ => "Handle"
    };

    /// <summary>
    /// Marks <paramref name="activity"/> as failed with an <c>error.type</c> tag, and attaches the exception as a span
    /// event the first time it is seen: the span where it was thrown gets the details, the spans it bubbles through
    /// only get the status. Without <see cref="RecordExceptionMessages"/>, the message is left out of both.
    /// </summary>
    internal static void RecordException(Activity? activity, Exception exception)
    {
        if (activity is null)
        {
            return;
        }

        var recordMessages = RecordExceptionMessages;
        activity.SetStatus(ActivityStatusCode.Error, recordMessages ? exception.Message : null);

        if (!activity.IsAllDataRequested)
        {
            return;
        }

        activity.SetTag(ErrorTypeTag, exception.GetType().FullName);

        if (!RecordedExceptions.TryAdd(exception, null))
        {
            return;
        }

        if (recordMessages)
        {
            activity.AddException(exception);
        }
        else
        {
            // The standard exception event without exception.message.
            activity.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
            {
                { "exception.type", exception.GetType().FullName },
                { "exception.stacktrace", DescribeWithoutMessages(exception) }
            }));
        }
    }

    /// <summary>
    /// The exception as <see cref="Exception.ToString"/> writes it, inner exceptions and stack traces included, but
    /// without any message.
    /// </summary>
    internal static string DescribeWithoutMessages(Exception exception)
    {
        var builder = new StringBuilder();
        Append(builder, exception);
        return builder.ToString();

        static void Append(StringBuilder builder, Exception exception)
        {
            builder.Append(exception.GetType().FullName);

            if (exception is AggregateException aggregate)
            {
                for (var i = 0; i < aggregate.InnerExceptions.Count; i++)
                {
                    builder.Append(" ---> (Inner Exception #").Append(i).Append(") ");
                    Append(builder, aggregate.InnerExceptions[i]);
                    builder.AppendLine().Append("   --- End of inner exception stack trace ---");
                }
            }
            else if (exception.InnerException is { } inner)
            {
                builder.Append(" ---> ");
                Append(builder, inner);
                builder.AppendLine().Append("   --- End of inner exception stack trace ---");
            }

            if (exception.StackTrace is { } stackTrace)
            {
                builder.AppendLine().Append(stackTrace);
            }
        }
    }

    /// <summary>
    /// Records the duration of a dispatch, tagged with the message kind and type, and the error type on failure.
    /// </summary>
    internal static void RecordDispatchDuration<TMessage>(MessageKind kind, TimeSpan elapsed, Exception? exception)
    {
        if (!DispatchDuration.Enabled)
        {
            return;
        }

        var tags = new TagList
        {
            { MessageKindTag, GetKindName(kind) },
            { MessageTypeTag, MessageTypeInfo<TMessage>.FullName }
        };

        if (exception is not null)
        {
            tags.Add(ErrorTypeTag, exception.GetType().FullName);
        }

        DispatchDuration.Record(elapsed.TotalSeconds, tags);
    }

    private static string GetKindName(MessageKind kind) => kind switch
    {
        MessageKind.Command => "Command",
        MessageKind.Query => "Query",
        _ => "Event"
    };
}
