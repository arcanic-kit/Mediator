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
}
