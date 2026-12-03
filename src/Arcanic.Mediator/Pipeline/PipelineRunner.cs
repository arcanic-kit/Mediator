using System.Diagnostics;
using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Pipeline;
using Arcanic.Mediator.Diagnostics;

namespace Arcanic.Mediator.Pipeline;

/// <summary>
/// Composes pipeline behaviors around a handler and executes the resulting chain.
/// Shared by the command, query and event dispatchers.
/// </summary>
/// <remarks>
/// Behaviors are supplied as layers, innermost layer first (for example: command behaviors, then request
/// behaviors, then generic behaviors). Within each layer the first registered behavior runs outermost.
/// The chain is built by indexing the resolved arrays backwards, avoiding LINQ iterators on every dispatch.
/// </remarks>
internal static class PipelineRunner
{
    /// <summary>
    /// Wraps <paramref name="handler"/> with the behaviors of each layer and runs the chain.
    /// </summary>
    /// <param name="message">The message flowing through the pipeline.</param>
    /// <param name="kind">The kind of message, used to name the dispatch span and tag its metrics.</param>
    /// <param name="handler">The terminal handler delegate.</param>
    /// <param name="serviceProvider">The provider the behavior layers are resolved from.</param>
    /// <param name="cancellationToken">
    /// The token for the dispatch. A behavior that calls <c>next()</c> without a token gets this token,
    /// so cancellation keeps flowing through the chain.
    /// </param>
    /// <param name="innermostLayer">Resolves the behaviors closest to the handler (for example module-specific behaviors).</param>
    /// <param name="middleLayer">Resolves the behaviors wrapping the innermost layer, or <c>null</c>.</param>
    /// <param name="outermostLayer">Resolves the behaviors wrapping everything else, or <c>null</c>.</param>
    /// <remarks>
    /// <para>
    /// Layers are passed as resolvers, not resolved behaviors, so that when telemetry is on they are resolved inside
    /// the dispatch span: a behavior that fails to construct is recorded on the span and in the duration metric.
    /// Callers pass <c>static</c> lambdas, which the compiler caches, so resolvers cost no allocation.
    /// </para>
    /// <para>
    /// When a trace or metric listener is subscribed, the whole chain runs inside one dispatch span and its duration
    /// is recorded. Otherwise the chain runs exactly as without telemetry: no extra allocation or state machine.
    /// </para>
    /// </remarks>
    public static Task<TResponse> RunAsync<TMessage, TResponse>(
        TMessage message,
        MessageKind kind,
        PipelineDelegate<TResponse> handler,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken,
        LayerResolver<TMessage, TResponse> innermostLayer,
        LayerResolver<TMessage, TResponse>? middleLayer = null,
        LayerResolver<TMessage, TResponse>? outermostLayer = null)
        where TMessage : IMessage
    {
        if (!MediatorTelemetry.IsEnabled)
        {
            return BuildChain(message, handler, serviceProvider, traced: false, cancellationToken,
                innermostLayer, middleLayer, outermostLayer)(cancellationToken);
        }

        return RunInstrumentedAsync(message, kind, handler, serviceProvider, cancellationToken,
            innermostLayer, middleLayer, outermostLayer);
    }

    /// <summary>
    /// Resolves the behavior layers and wraps <paramref name="handler"/> with them, innermost layer first.
    /// </summary>
    private static PipelineDelegate<TResponse> BuildChain<TMessage, TResponse>(
        TMessage message,
        PipelineDelegate<TResponse> handler,
        IServiceProvider serviceProvider,
        bool traced,
        CancellationToken cancellationToken,
        LayerResolver<TMessage, TResponse> innermostLayer,
        LayerResolver<TMessage, TResponse>? middleLayer,
        LayerResolver<TMessage, TResponse>? outermostLayer)
        where TMessage : IMessage
    {
        PipelineDelegate<TResponse> next = t => handler(t == default ? cancellationToken : t);

        next = Wrap(message, next, innermostLayer(serviceProvider), traced, cancellationToken);

        if (middleLayer is not null)
        {
            next = Wrap(message, next, middleLayer(serviceProvider), traced, cancellationToken);
        }

        if (outermostLayer is not null)
        {
            next = Wrap(message, next, outermostLayer(serviceProvider), traced, cancellationToken);
        }

        return next;
    }

    /// <summary>
    /// Resolves the behaviors and runs the chain inside a dispatch span, and records its duration. Starting the span
    /// inside this async method keeps <see cref="Activity.Current"/> scoped to the dispatch: the caller's current
    /// activity is unchanged afterwards.
    /// </summary>
    private static async Task<TResponse> RunInstrumentedAsync<TMessage, TResponse>(
        TMessage message,
        MessageKind kind,
        PipelineDelegate<TResponse> handler,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken,
        LayerResolver<TMessage, TResponse> innermostLayer,
        LayerResolver<TMessage, TResponse>? middleLayer,
        LayerResolver<TMessage, TResponse>? outermostLayer)
        where TMessage : IMessage
    {
        using var activity = MediatorTelemetry.StartDispatch<TMessage>(kind);
        var startTimestamp = Stopwatch.GetTimestamp();
        Exception? exception = null;

        try
        {
            var next = BuildChain(message, handler, serviceProvider, MediatorTelemetry.IsTracingEnabled,
                cancellationToken, innermostLayer, middleLayer, outermostLayer);

            return await next(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!MediatorTelemetry.IsCancellation(ex, cancellationToken))
        {
            // A cancellation the caller asked for isn't an error: no error status, and no error.type on the duration.
            exception = ex;
            MediatorTelemetry.RecordException(activity, ex);
            throw;
        }
        finally
        {
            MediatorTelemetry.RecordDispatchDuration<TMessage>(kind, Stopwatch.GetElapsedTime(startTimestamp), exception);
        }
    }

    /// <summary>
    /// Wraps <paramref name="next"/> with the behaviors of one layer, last registered innermost.
    /// When <paramref name="traced"/> is <c>true</c>, each behavior runs inside its own span, except the built-in
    /// pre/post-handler behaviors, which give each pre- and post-handler a span instead.
    /// </summary>
    private static PipelineDelegate<TResponse> Wrap<TMessage, TResponse>(
        TMessage message,
        PipelineDelegate<TResponse> next,
        IEnumerable<IPipelineBehavior<TMessage, TResponse>> layer,
        bool traced,
        CancellationToken cancellationToken)
        where TMessage : IMessage
    {
        // Microsoft.Extensions.DependencyInjection returns arrays for IEnumerable<T>; other containers may not.
        var behaviors = layer as IReadOnlyList<IPipelineBehavior<TMessage, TResponse>> ?? layer.ToArray();

        for (var i = behaviors.Count - 1; i >= 0; i--)
        {
            var behavior = behaviors[i];
            var inner = next;
            next = traced && behavior is not IUntracedPipelineBehavior
                ? TraceBehavior(message, behavior, inner, cancellationToken)
                : t => behavior.HandleAsync(message, inner, t == default ? cancellationToken : t);
        }

        return next;
    }

    /// <summary>
    /// The delegate that runs <paramref name="behavior"/> inside a <c>Behavior {Name}</c> span. A separate method so
    /// its closures are only allocated when tracing.
    /// </summary>
    private static PipelineDelegate<TResponse> TraceBehavior<TMessage, TResponse>(
        TMessage message,
        IPipelineBehavior<TMessage, TResponse> behavior,
        PipelineDelegate<TResponse> inner,
        CancellationToken cancellationToken)
        where TMessage : IMessage =>
        t =>
        {
            var token = t == default ? cancellationToken : t;
            return MediatorTelemetry.TraceStepAsync<TMessage, TResponse>(PipelineStep.Behavior, behavior.GetType(),
                () => behavior.HandleAsync(message, inner, token), token);
        };
}
