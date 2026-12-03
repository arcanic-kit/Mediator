using System.Diagnostics;
using System.Reflection;
using Arcanic.Mediator.Command.Tests.Data.Commands.Cancellable;
using Arcanic.Mediator.Command.Tests.Data.Commands.Error;
using Arcanic.Mediator.Command.Tests.Data.Commands.Simple;
using Arcanic.Mediator.Command.Tests.Data.Commands.Timeout;
using Arcanic.Mediator.Command.Tests.Data.Commands.VoidCommand;
using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Command.Tests.Data.Pipelines;
using Arcanic.Mediator.Request;
using Arcanic.Mediator.Request.Abstractions;
using Arcanic.Mediator.Tests.Shared;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator.Command.Tests;

// Asserts on exception messages, which a process-wide setting can turn off: see TelemetryCollection.
[Collection(TelemetryCollection.Name)]
public class TracingTests
{
    [Fact]
    public async Task SendAsync_WithListener_EmitsSendSpanWithMessageTags()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        var response = await mediator.SendAsync(new SimpleCommand { Value = 7 });

        response.Result.Should().Be(7);
        var span = telemetry.Span("Send SimpleCommand");
        span.Kind.Should().Be(ActivityKind.Internal);
        span.Source.Version.Should().BeNullOrEmpty();
        span.GetTagItem("arcanic.mediator.message.kind").Should().Be("Command");
        span.GetTagItem("arcanic.mediator.message.type").Should().Be(typeof(SimpleCommand).FullName);
        span.Status.Should().Be(ActivityStatusCode.Unset);
    }

    [Fact]
    public async Task SendAsync_WithListener_NestsSpanUnderCurrentActivity()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new SimpleCommand { Value = 1 });

        telemetry.Span("Send SimpleCommand").ParentSpanId.Should().Be(telemetry.Root.SpanId);
        Activity.Current.Should().BeSameAs(telemetry.Root);
    }

    [Fact]
    public async Task SendAsync_WithListener_TracesPreHandlerHandlerAndPostHandler()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new SimpleCommand { Value = 1 });

        telemetry.ChildNames(telemetry.Span("Send SimpleCommand")).Should().Equal(
            "PreHandle SimpleCommandPreHandler",
            "Handle SimpleCommandHandler",
            "PostHandle SimpleCommandPostHandler");

        var handler = telemetry.Span("Handle SimpleCommandHandler");
        handler.GetTagItem("arcanic.mediator.handler.type").Should().Be(typeof(SimpleCommandHandler).FullName);
        handler.GetTagItem("arcanic.mediator.message.type").Should().Be(typeof(SimpleCommand).FullName);
        telemetry.Span("PreHandle SimpleCommandPreHandler").GetTagItem("arcanic.mediator.handler.type")
            .Should().Be(typeof(SimpleCommandPreHandler).FullName);
    }

    [Fact]
    public async Task SendAsync_WithBehaviors_NestsEachBehaviorAroundTheNextStep()
    {
        var mediator = BuildMediator(mediator => mediator
            .AddPipelineBehavior(typeof(ExamplePipelineBehavior<,>))
            .AddRequestPipelineBehavior(typeof(ExampleRequestPipelineBehavior<,>))
            .AddCommandPipelineBehavior(typeof(ExampleCommandPipelineBehavior<,>)));
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new SimpleCommand { Value = 1 });

        // Send → generic behavior → request behavior → command behavior → pre-handler, handler, post-handler.
        var send = telemetry.Span("Send SimpleCommand");
        telemetry.ChildNames(send).Should().Equal("Behavior ExamplePipelineBehavior");

        var generic = telemetry.Span("Behavior ExamplePipelineBehavior");
        telemetry.ChildNames(generic).Should().Equal("Behavior ExampleRequestPipelineBehavior");

        var request = telemetry.Span("Behavior ExampleRequestPipelineBehavior");
        telemetry.ChildNames(request).Should().Equal("Behavior ExampleCommandPipelineBehavior");

        var command = telemetry.Span("Behavior ExampleCommandPipelineBehavior");
        telemetry.ChildNames(command).Should().Equal(
            "PreHandle SimpleCommandPreHandler",
            "Handle SimpleCommandHandler",
            "PostHandle SimpleCommandPostHandler");

        generic.GetTagItem("arcanic.mediator.behavior.type").Should().Be(typeof(ExamplePipelineBehavior<,>).FullName);
        generic.GetTagItem("arcanic.mediator.message.type").Should().Be(typeof(SimpleCommand).FullName);
    }

    [Fact]
    public async Task SendAsync_WithVoidCommand_EmitsSendAndHandleSpans()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new VoidCommand());

        telemetry.ChildNames(telemetry.Span("Send VoidCommand")).Should().Contain("Handle VoidCommandHandler");
    }

    [Fact]
    public async Task SendAsync_WhenHandlerThrows_AttachesExceptionOnceAndMarksEverySpanAsError()
    {
        var mediator = BuildMediator(mediator => mediator
            .AddPipelineBehavior(typeof(ExamplePipelineBehavior<,>)));
        using var telemetry = new TelemetryCollector();

        var act = () => mediator.SendAsync(new ErrorCommand { ErrorMessage = "boom" });

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");

        // The span where the exception was thrown carries it, stack trace included.
        var handler = telemetry.Span("Handle ErrorCommandHandler");
        handler.Status.Should().Be(ActivityStatusCode.Error);
        handler.StatusDescription.Should().Be("boom");
        handler.Events.Should().ContainSingle(e => e.Name == "exception");

        // The spans it bubbled through are marked failed, without another copy of the exception.
        foreach (var name in new[] { "Behavior ExamplePipelineBehavior", "Send ErrorCommand" })
        {
            var span = telemetry.Span(name);
            span.Status.Should().Be(ActivityStatusCode.Error, name);
            span.StatusDescription.Should().Be("boom", name);
            span.GetTagItem("error.type").Should().Be(typeof(InvalidOperationException).FullName, name);
            span.Events.Should().NotContain(e => e.Name == "exception", name);
        }
    }

    [Fact]
    public async Task SendAsync_WhenBehaviorCannotBeConstructed_RecordsFailureOnSendSpanAndDuration()
    {
        var mediator = BuildMediator(mediator => mediator
            .AddCommandPipelineBehavior(typeof(UnresolvableCommandPipelineBehavior<,>)));
        using var telemetry = new TelemetryCollector();

        var act = () => mediator.SendAsync(new SimpleCommand { Value = 1 });

        await act.Should().ThrowAsync<InvalidOperationException>();
        var send = telemetry.Span("Send SimpleCommand");
        send.Status.Should().Be(ActivityStatusCode.Error);
        send.Events.Should().ContainSingle(e => e.Name == "exception");
        telemetry.Measurements.Should().ContainSingle()
            .Which.Tags["error.type"].Should().Be(typeof(InvalidOperationException).FullName);
    }

    [Fact]
    public async Task SendAsync_WithListener_RecordsDispatchDuration()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new SimpleCommand { Value = 1 });

        var measurement = telemetry.Measurements.Should().ContainSingle().Subject;
        measurement.Value.Should().BeGreaterThanOrEqualTo(0);
        measurement.Tags["arcanic.mediator.message.kind"].Should().Be("Command");
        measurement.Tags["arcanic.mediator.message.type"].Should().Be(typeof(SimpleCommand).FullName);
        measurement.Tags.Should().NotContainKey("error.type");
    }

    [Fact]
    public async Task SendAsync_WhenHandlerThrows_RecordsErrorTypeOnDuration()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        var act = () => mediator.SendAsync(new ErrorCommand { ErrorMessage = "boom" });

        await act.Should().ThrowAsync<InvalidOperationException>();
        telemetry.Measurements.Should().ContainSingle()
            .Which.Tags["error.type"].Should().Be(typeof(InvalidOperationException).FullName);
    }

    [Fact]
    public async Task SendAsync_WhenCallerCancels_DoesNotRecordAnError()
    {
        var mediator = BuildMediator(mediator => mediator
            .AddPipelineBehavior(typeof(ExamplePipelineBehavior<,>)));
        using var telemetry = new TelemetryCollector();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var act = () => mediator.SendAsync(new CancellableCommand { DelayMilliseconds = 10_000 }, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        foreach (var name in new[] { "Handle CancellableCommandHandler", "Behavior ExamplePipelineBehavior", "Send CancellableCommand" })
        {
            var span = telemetry.Span(name);
            span.Status.Should().Be(ActivityStatusCode.Unset, name);
            span.GetTagItem("error.type").Should().BeNull(name);
            span.Events.Should().NotContain(e => e.Name == "exception", name);
        }

        telemetry.Measurements.Should().ContainSingle()
            .Which.Tags.Should().NotContainKey("error.type");
    }

    [Fact]
    public async Task SendAsync_WhenHandlerCancelsWithoutTheCallersToken_RecordsAnError()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        var act = () => mediator.SendAsync(new TimeoutCommand());

        await act.Should().ThrowAsync<TaskCanceledException>();
        telemetry.Span("Handle TimeoutCommandHandler").Status.Should().Be(ActivityStatusCode.Error);
        telemetry.Span("Send TimeoutCommand").GetTagItem("error.type").Should().Be(typeof(TaskCanceledException).FullName);
        telemetry.Measurements.Should().ContainSingle()
            .Which.Tags["error.type"].Should().Be(typeof(TaskCanceledException).FullName);
    }

    private static IMediator BuildMediator(Action<IArcanicMediatorBuilder>? configure = null)
    {
        var services = new ServiceCollection();
        var builder = services.AddArcanicMediator();
        configure?.Invoke(builder);
        builder.AddCommands(Assembly.GetExecutingAssembly());
        services.AddSingleton<ExecutedTypeTracker>();
        return services.BuildServiceProvider().GetRequiredService<IMediator>();
    }
}
