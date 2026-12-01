namespace Arcanic.Mediator.Diagnostics;

/// <summary>
/// Names of the telemetry sources Arcanic Mediator emits through <see cref="System.Diagnostics.ActivitySource"/>
/// and <see cref="System.Diagnostics.Metrics.Meter"/>.
/// </summary>
/// <remarks>
/// Nothing is recorded until a listener subscribes. With OpenTelemetry, call <c>AddTelemetry()</c> on the mediator
/// builder (package <c>Arcanic.Mediator.OpenTelemetry</c>), or subscribe manually with
/// <c>AddSource(ArcanicMediatorDiagnostics.ActivitySourceName)</c> and <c>AddMeter(ArcanicMediatorDiagnostics.MeterName)</c>.
/// </remarks>
public static class ArcanicMediatorDiagnostics
{
    /// <summary>
    /// The name of the <see cref="System.Diagnostics.ActivitySource"/> that emits a span for every send and publish,
    /// with a child span for each pipeline behavior, pre-handler, handler and post-handler.
    /// </summary>
    public const string ActivitySourceName = "Arcanic.Mediator";

    /// <summary>
    /// The name of the <see cref="System.Diagnostics.Metrics.Meter"/> that records mediator metrics.
    /// </summary>
    public const string MeterName = "Arcanic.Mediator";

    /// <summary>
    /// The name of the histogram recording the duration, in seconds, of every command, query and event dispatch,
    /// pipeline behaviors and pre/post handlers included.
    /// </summary>
    public const string DispatchDurationMetricName = "arcanic.mediator.dispatch.duration";
}
