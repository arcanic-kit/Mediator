using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Diagnostics;
using Arcanic.Mediator.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Arcanic.Mediator;

/// <summary>
/// Provides the <see cref="AddTelemetry"/> extension for <see cref="IArcanicMediatorBuilder"/>.
/// </summary>
public static class ArcanicMediatorTelemetryBuilderExtensions
{
    /// <summary>
    /// Sends the mediator's spans and metrics to the application's OpenTelemetry pipeline.
    /// </summary>
    /// <param name="builder">The mediator builder instance to extend.</param>
    /// <param name="configure">An optional action to choose whether tracing and metrics are enabled.</param>
    /// <returns>The mediator builder instance to enable method chaining.</returns>
    /// <remarks>
    /// <para>
    /// Every command, query and event dispatch becomes a span (for example <c>Send CreateProductCommand</c>), with a
    /// child span for each pipeline behavior, pre-handler, handler and post-handler, and every dispatch is recorded
    /// in the <c>arcanic.mediator.dispatch.duration</c> histogram.
    /// </para>
    /// <para>
    /// This only subscribes the mediator's sources to the tracer and meter providers the application builds with
    /// <c>services.AddOpenTelemetry()</c>. The application still configures those providers and their exporters,
    /// for example with <c>.UseOtlpExporter()</c>. Without OpenTelemetry set up, this method has no effect.
    /// Calling it more than once is harmless.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the builder uses a custom <see cref="Abstractions.DependencyInjection.IServiceRegistrar"/> that
    /// does not expose its service collection.
    /// </exception>
    public static IArcanicMediatorBuilder AddTelemetry(this IArcanicMediatorBuilder builder,
        Action<ArcanicMediatorTelemetryOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new ArcanicMediatorTelemetryOptions();
        configure?.Invoke(options);

        if (builder.ServiceRegistrar is not ServiceRegistrar registrar)
        {
            throw new InvalidOperationException(
                $"{nameof(AddTelemetry)} requires the default {nameof(ServiceRegistrar)}. With a custom registrar, " +
                $"subscribe to the mediator sources directly: AddSource(\"{ArcanicMediatorDiagnostics.ActivitySourceName}\") " +
                $"and AddMeter(\"{ArcanicMediatorDiagnostics.MeterName}\").");
        }

        if (options.EnableTracing)
        {
            registrar.Services.ConfigureOpenTelemetryTracerProvider(tracing =>
                tracing.AddSource(ArcanicMediatorDiagnostics.ActivitySourceName));
        }

        if (options.EnableMetrics)
        {
            registrar.Services.ConfigureOpenTelemetryMeterProvider(metrics =>
                metrics.AddMeter(ArcanicMediatorDiagnostics.MeterName));
        }

        return builder;
    }
}
