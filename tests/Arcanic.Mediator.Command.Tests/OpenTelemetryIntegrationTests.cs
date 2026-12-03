using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Configuration;
using Arcanic.Mediator.Abstractions.DependencyInjection;
using Arcanic.Mediator.Command.Tests.Data.Commands.Error;
using Arcanic.Mediator.Command.Tests.Data.Commands.Simple;
using Arcanic.Mediator.DependencyInjection;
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
/// Exercises <c>AddTelemetry()</c> against the OpenTelemetry SDK.
/// </summary>
/// <remarks>
/// The SDK listens to the process-wide <c>Arcanic.Mediator</c> source, so it also sees spans from tests running in
/// parallel: only spans in this test's own trace are collected, into a thread-safe queue. Metrics are exported only
/// when the test flushes, on the test thread. In the telemetry collection because <c>RecordExceptionMessages</c> is
/// process-wide.
/// </remarks>
[Collection(TelemetryCollection.Name)]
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
    public async Task AddTelemetry_WithExceptionMessagesDisabled_LeavesMessagesOutOfSpans()
    {
        using var app = TestApp.Create(mediator => mediator.AddTelemetry(options => options.RecordExceptionMessages = false));

        var act = () => app.SendInRootAsync(new ErrorCommand { ErrorMessage = "secret user input" });

        await act.Should().ThrowAsync<InvalidOperationException>();
        var handler = app.ExportedSpans.Should().ContainSingle(span => span.DisplayName == "Handle ErrorCommandHandler").Subject;
        handler.Status.Should().Be(ActivityStatusCode.Error);
        handler.StatusDescription.Should().BeNull();

        var exceptionEvent = handler.Events.Should().ContainSingle(e => e.Name == "exception").Subject;
        exceptionEvent.Tags.Should().Contain(tag => tag.Key == "exception.type"
            && Equals(tag.Value, typeof(InvalidOperationException).FullName));
        exceptionEvent.Tags.Should().NotContain(tag => tag.Key == "exception.message");
        exceptionEvent.Tags.Select(tag => tag.Value as string ?? string.Empty)
            .Should().NotContain(text => text.Contains("secret user input"));

        app.ExportedSpans.Should().ContainSingle(span => span.DisplayName == "Send ErrorCommand")
            .Which.StatusDescription.Should().BeNull();
    }

    [Fact]
    public async Task AddTelemetry_WithExceptionMessagesDisabled_KeepsInnerExceptionsInTheStackTrace()
    {
        using var app = TestApp.Create(mediator => mediator.AddTelemetry(options => options.RecordExceptionMessages = false));

        var act = () => app.SendInRootAsync(new WrappedErrorCommand
        {
            ErrorMessage = "secret user input",
            InnerErrorMessage = "inner secret input"
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
        var handler = app.ExportedSpans.Should().ContainSingle(span => span.DisplayName == "Handle WrappedErrorCommandHandler").Subject;
        var exceptionEvent = handler.Events.Should().ContainSingle(e => e.Name == "exception").Subject;
        var stackTrace = exceptionEvent.Tags.Should().ContainSingle(tag => tag.Key == "exception.stacktrace")
            .Which.Value.Should().BeOfType<string>().Subject;

        stackTrace.Should().StartWith($"{typeof(InvalidOperationException).FullName} ---> {typeof(FormatException).FullName}");
        stackTrace.Should().Contain(nameof(WrappedErrorCommandHandler.Parse));
        stackTrace.Should().NotContain("secret user input").And.NotContain("inner secret input");
    }

    [Fact]
    public void AddTelemetry_WithCustomServiceRegistrar_ThrowsWithGuidance()
    {
        var builder = new CustomRegistrarBuilder(new CustomRegistrar());

        var act = () => builder.AddTelemetry();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*{nameof(IServiceCollectionAccessor)}*AddSource(\"{ArcanicMediatorDiagnostics.ActivitySourceName}\")*");
    }

    [Fact]
    public void AddTelemetry_WithCustomRegistrarExposingServices_ConfiguresTheirServiceCollection()
    {
        var services = new ServiceCollection();
        var builder = new CustomRegistrarBuilder(new CustomRegistrarWithServices(services));

        builder.AddTelemetry();

        services.Should().NotBeEmpty();
    }

    private sealed class TestApp : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly ConcurrentQueue<Activity> _spans = new();
        private readonly List<Metric> _metrics = [];
        private volatile Activity? _root;

        private TestApp(Action<IArcanicMediatorBuilder> configureMediator)
        {
            var services = new ServiceCollection();
            configureMediator(services.AddArcanicMediator().AddCommands(Assembly.GetExecutingAssembly()));
            services.AddSingleton<ExecutedTypeTracker>();

            // The application's own OpenTelemetry setup: providers and exporters only, nothing mediator-specific.
            services.AddOpenTelemetry()
                .WithTracing(tracing => tracing
                    .SetSampler(new AlwaysOnSampler())
                    .AddProcessor(new TraceCollectingProcessor(() => _root?.TraceId, _spans)))
                .WithMetrics(metrics => metrics.AddInMemoryExporter(_metrics, reader =>
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = Timeout.Infinite));

            _provider = services.BuildServiceProvider();

            // The providers are normally built by the hosted service; resolve them so they start listening.
            _provider.GetRequiredService<TracerProvider>();
            _provider.GetRequiredService<MeterProvider>();
        }

        public static TestApp Create(Action<IArcanicMediatorBuilder> configureMediator) => new(configureMediator);

        public IReadOnlyList<Activity> ExportedSpans => _spans.ToList();

        public async Task SendInRootAsync<TResponse>(IRequest<TResponse> request)
        {
            var root = new Activity("arcanic-mediator-test-root");
            root.ActivityTraceFlags = ActivityTraceFlags.Recorded;
            root.Start();
            _root = root;

            try
            {
                await _provider.GetRequiredService<IMediator>().SendAsync(request);
            }
            finally
            {
                root.Stop();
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

        public void Dispose()
        {
            _provider.Dispose();

            // AddTelemetry sets this process-wide; restore the default for the other tests.
            new ServiceCollection().AddArcanicMediator().AddTelemetry();
        }
    }

    /// <summary>
    /// Collects the spans of one trace as they end. Runs on whichever thread ends a span, hence the concurrent queue.
    /// </summary>
    private sealed class TraceCollectingProcessor(Func<ActivityTraceId?> traceId, ConcurrentQueue<Activity> spans)
        : BaseProcessor<Activity>
    {
        public override void OnEnd(Activity data)
        {
            if (data.TraceId == traceId())
            {
                spans.Enqueue(data);
            }
        }
    }

    private sealed class CustomRegistrarBuilder(IServiceRegistrar registrar) : IArcanicMediatorBuilder
    {
        public IServiceRegistrar ServiceRegistrar { get; } = registrar;

        public IArcanicMediatorBuilder AddPipelineBehavior(Type pipelineBehaviorType) => this;
    }

    private class CustomRegistrar : IServiceRegistrar
    {
        public ArcanicMediatorConfiguration Configuration { get; } = new();
        public IServiceRegistrar Register(Type serviceType, Type implementationType) => this;
        public IServiceRegistrar TryRegister(Type serviceType, Type implementationType) => this;
        public IServiceRegistrar TryRegister(Type serviceType, Type implementationType, InstanceLifetime lifetime) => this;
        public bool IsRegistered(Type serviceType) => false;
    }

    private sealed class CustomRegistrarWithServices(IServiceCollection services) : CustomRegistrar, IServiceCollectionAccessor
    {
        public IServiceCollection Services { get; } = services;
    }
}
