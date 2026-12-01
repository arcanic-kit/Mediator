using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Arcanic.Mediator.Diagnostics;

namespace Arcanic.Mediator.Tests.Shared;

/// <summary>
/// Collects the spans and dispatch-duration measurements the mediator emits during one test.
/// </summary>
/// <remarks>
/// The mediator's activity source and meter are static and xUnit runs test classes in parallel, so other tests'
/// telemetry reaches these listeners too. Creating the collector starts a root activity; only spans in its trace,
/// and measurements recorded while one of them was current, are returned.
/// Create it with <c>using var</c> in the test method itself so the root activity flows into the dispatch.
/// </remarks>
public sealed class TelemetryCollector : IDisposable
{
    private readonly ActivityListener _activityListener;
    private readonly MeterListener _meterListener;
    private readonly ConcurrentQueue<Activity> _activities = new();
    private readonly ConcurrentQueue<DispatchMeasurement> _measurements = new();

    public TelemetryCollector()
    {
        _activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ArcanicMediatorDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => _activities.Enqueue(activity)
        };
        ActivitySource.AddActivityListener(_activityListener);

        _meterListener = new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ArcanicMediatorDiagnostics.MeterName &&
                    instrument.Name == ArcanicMediatorDiagnostics.DispatchDurationMetricName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            }
        };
        _meterListener.SetMeasurementEventCallback<double>((_, value, tags, _) =>
        {
            var tagDictionary = new Dictionary<string, object?>();
            foreach (var tag in tags)
            {
                tagDictionary[tag.Key] = tag.Value;
            }

            _measurements.Enqueue(new DispatchMeasurement(value, tagDictionary, Activity.Current?.TraceId));
        });
        _meterListener.Start();

        Root = new Activity("arcanic-mediator-test-root");
        Root.ActivityTraceFlags = ActivityTraceFlags.Recorded;
        Root.Start();
    }

    /// <summary>The activity every mediator span of this test descends from.</summary>
    public Activity Root { get; }

    /// <summary>Mediator spans of this test, in the order they stopped (children before parents).</summary>
    public IReadOnlyList<Activity> Activities =>
        _activities.Where(activity => activity.TraceId == Root.TraceId).ToList();

    /// <summary>The single span of this test named <paramref name="name"/>.</summary>
    public Activity Span(string name) => Activities.Single(activity => activity.DisplayName == name);

    /// <summary>
    /// Names of the direct children of <paramref name="parent"/>, in execution order. Siblings run one after another,
    /// so the order they stopped in is the order they ran in.
    /// </summary>
    public IReadOnlyList<string> ChildNames(Activity parent) =>
        Activities.Where(activity => activity.ParentSpanId == parent.SpanId).Select(activity => activity.DisplayName).ToList();

    /// <summary>Dispatch-duration measurements of this test.</summary>
    public IReadOnlyList<DispatchMeasurement> Measurements =>
        _measurements.Where(measurement => measurement.TraceId == Root.TraceId).ToList();

    public void Dispose()
    {
        Root.Stop();
        _activityListener.Dispose();
        _meterListener.Dispose();
    }

    public sealed record DispatchMeasurement(double Value, IReadOnlyDictionary<string, object?> Tags, ActivityTraceId? TraceId);
}
