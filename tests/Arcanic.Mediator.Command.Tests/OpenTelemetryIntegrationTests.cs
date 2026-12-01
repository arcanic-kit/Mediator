using System.Diagnostics;
using System.Reflection;
using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Configuration;
using Arcanic.Mediator.Abstractions.DependencyInjection;
using Arcanic.Mediator.Command.Tests.Data.Commands.Simple;
using Arcanic.Mediator.Diagnostics;
using Arcanic.Mediator.Request.Abstractions;
using Arcanic.Mediator.Tests.Shared;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Arcanic.Mediator.Command.Tests;

/// <summary>
/// Exercises <c>AddTelemetry()</c> against the OpenTelemetry SDK. Exported spans are filtered by a per-test root
/// activity, because other tests running in parallel dispatch the same command types.
/// </summary>
public class OpenTelemetryIntegrationTests
{
    [Fact]
    public async Task AddTelemetry_ExportsMediatorSpansAndMetrics()
    {
        using var app = TestApp.Create(mediator => mediator.AddTelemetry());

        await app.SendInRootAsync(new SimpleCommand { Value = 1 });

        // Exported as they end: the steps first, then the send span that contains them.
        app.ExportedSpans.Select(span => span.DisplayName).Should().Equal(
            "PreHandle SimpleCommandPreHandler",
            "Handle SimpleCommandHandler",
            "PostHandle SimpleCommandPostHandler",
            "Send SimpleCommand");
        app.ExportedDispatchDurationPoints(typeof(SimpleCommand)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task WithoutAddTelemetry_ExportsNoMediatorTelemetry()
    {
        using var app = TestApp.Create(_ => { });

        await app.SendInRootAsync(new SimpleCommand { Value = 1 });

        app.ExportedSpans.Should().BeEmpty();
        app.ExportedDispatchDurationPoints(typeof(SimpleCommand)).Should().BeEmpty();
    }

    [Fact]
    public async Task AddTelemetry_WithMetricsDisabled_ExportsSpansOnly()
    {
        using var app = TestApp.Create(mediator => mediator.AddTelemetry(options => options.EnableMetrics = false));

        await app.SendInRootAsync(new SimpleCommand { Value = 1 });

        app.ExportedSpans.Should().ContainSingle(span => span.DisplayName == "Send SimpleCommand");
        app.ExportedDispatchDurationPoints(typeof(SimpleCommand)).Should().BeEmpty();
    }

    [Fact]
    public async Task AddTelemetry_CalledTwice_ExportsEachSpanOnce()
    {
        using var app = TestApp.Create(mediator => mediator.AddTelemetry().AddTelemetry());

        await app.SendInRootAsync(new SimpleCommand { Value = 1 });

        app.ExportedSpans.Should().ContainSingle(span => span.DisplayName == "Send SimpleCommand");
    }

    [Fact]
    public void AddTelemetry_WithCustomServiceRegistrar_ThrowsWithGuidance()
    {
        var builder = new CustomRegistrarBuilder();

        var act = () => builder.AddTelemetry();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*AddSource(\"{ArcanicMediatorDiagnostics.ActivitySourceName}\")*");
    }

    private sealed class TestApp : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly List<Activity> _spans = [];
        private readonly List<Metric> _metrics = [];
        private Activity? _root;

        private TestApp(Action<IArcanicMediatorBuilder> configureMediator)
        {
            var services = new ServiceCollection();
            configureMediator(services.AddArcanicMediator().AddCommands(Assembly.GetExecutingAssembly()));
            services.AddSingleton<ExecutedTypeTracker>();

            // The application's own OpenTelemetry setup: providers and exporters only, nothing mediator-specific.
            services.AddOpenTelemetry()
                .WithTracing(tracing => tracing.SetSampler(new AlwaysOnSampler()).AddInMemoryExporter(_spans))
                .WithMetrics(metrics => metrics.AddInMemoryExporter(_metrics));

            _provider = services.BuildServiceProvider();

            // The providers are normally built by the hosted service; resolve them so they start listening.
            _provider.GetRequiredService<TracerProvider>();
            _provider.GetRequiredService<MeterProvider>();
        }

        public static TestApp Create(Action<IArcanicMediatorBuilder> configureMediator) => new(configureMediator);

        public IReadOnlyList<Activity> ExportedSpans
        {
            get
            {
                _provider.GetRequiredService<TracerProvider>().ForceFlush();
                return _spans.Where(span => span.TraceId == _root!.TraceId).ToList();
            }
        }

        public async Task SendInRootAsync<TResponse>(IRequest<TResponse> request)
        {
            _root = new Activity("arcanic-mediator-test-root");
            _root.ActivityTraceFlags = ActivityTraceFlags.Recorded;
            _root.Start();

            try
            {
                await _provider.GetRequiredService<IMediator>().SendAsync(request);
            }
            finally
            {
                _root.Stop();
            }
        }

        public IReadOnlyList<MetricPoint> ExportedDispatchDurationPoints(Type messageType)
        {
            _provider.GetRequiredService<MeterProvider>().ForceFlush();

            var points = new List<MetricPoint>();
            foreach (var metric in _metrics.Where(m => m.Name == ArcanicMediatorDiagnostics.DispatchDurationMetricName))
            {
                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    foreach (var tag in point.Tags)
                    {
                        if (tag.Key == "arcanic.mediator.message.type" && Equals(tag.Value, messageType.FullName))
                        {
                            points.Add(point);
                        }
                    }
                }
            }

            return points;
        }

        public void Dispose() => _provider.Dispose();
    }

    private sealed class CustomRegistrarBuilder : IArcanicMediatorBuilder
    {
        public IServiceRegistrar ServiceRegistrar { get; } = new CustomRegistrar();

        public IArcanicMediatorBuilder AddPipelineBehavior(Type pipelineBehaviorType) => this;

        private sealed class CustomRegistrar : IServiceRegistrar
        {
            public ArcanicMediatorConfiguration Configuration { get; } = new();
            public IServiceRegistrar Register(Type serviceType, Type implementationType) => this;
            public IServiceRegistrar TryRegister(Type serviceType, Type implementationType) => this;
            public IServiceRegistrar TryRegister(Type serviceType, Type implementationType, InstanceLifetime lifetime) => this;
            public bool IsRegistered(Type serviceType) => false;
        }
    }
}
