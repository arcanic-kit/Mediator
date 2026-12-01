namespace Arcanic.Mediator;

/// <summary>
/// Options for <see cref="ArcanicMediatorTelemetryBuilderExtensions.AddTelemetry"/>.
/// </summary>
public class ArcanicMediatorTelemetryOptions
{
    /// <summary>
    /// Gets or sets whether mediator spans are added to the application's OpenTelemetry tracer provider.
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool EnableTracing { get; set; } = true;

    /// <summary>
    /// Gets or sets whether mediator metrics are added to the application's OpenTelemetry meter provider.
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool EnableMetrics { get; set; } = true;

    /// <summary>
    /// Gets or sets whether exception messages are recorded in span statuses and exception events.
    /// Defaults to <c>true</c>.
    /// </summary>
    /// <remarks>
    /// Messages of validation or domain exceptions often contain user input. Set this to <c>false</c> to keep them out
    /// of your telemetry backend: failed spans still get the <c>Error</c> status, <c>error.type</c> and the exception
    /// type and stack trace. The setting applies to the whole process, like the mediator's activity source.
    /// </remarks>
    public bool RecordExceptionMessages { get; set; } = true;
}
