using System.Diagnostics;
using System.Reflection;
using Arcanic.Mediator.Event.Abstractions;
using Arcanic.Mediator.Event.Tests.Data.Events.Error;
using Arcanic.Mediator.Event.Tests.Data.Events.MultiHandler;
using Arcanic.Mediator.Event.Tests.Data.Events.Simple;
using Arcanic.Mediator.Tests.Shared;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator.Event.Tests;

public class TracingTests
{
    [Fact]
    public async Task PublishAsync_WithListener_EmitsPublishSpanWithOneChildPerHandler()
    {
        var publisher = BuildPublisher();
        using var telemetry = new TelemetryCollector();

        await publisher.PublishAsync(new MultiHandlerEvent());

        var publish = telemetry.Activities.Should().ContainSingle(a => a.DisplayName == "Publish MultiHandlerEvent").Subject;
        publish.ParentSpanId.Should().Be(telemetry.Root.SpanId);
        publish.GetTagItem("arcanic.mediator.message.kind").Should().Be("Event");
        publish.GetTagItem("arcanic.mediator.message.type").Should().Be(typeof(MultiHandlerEvent).FullName);

        var handlers = telemetry.Activities.Where(a => a.ParentSpanId == publish.SpanId).ToList();
        handlers.Select(a => a.DisplayName).Should().Equal(
            "Handle MultiHandlerEventFirstHandler",
            "Handle MultiHandlerEventSecondHandler");
        handlers[0].GetTagItem("arcanic.mediator.handler.type").Should().Be(typeof(MultiHandlerEventFirstHandler).FullName);
        handlers[0].GetTagItem("arcanic.mediator.message.type").Should().Be(typeof(MultiHandlerEvent).FullName);
    }

    [Fact]
    public async Task PublishAsync_WithListener_TracesPreHandlerHandlerAndPostHandler()
    {
        var publisher = BuildPublisher();
        using var telemetry = new TelemetryCollector();

        await publisher.PublishAsync(new SimpleEvent { Value = 1, Message = "traced" });

        telemetry.ChildNames(telemetry.Span("Publish SimpleEvent")).Should().Equal(
            "PreHandle SimpleEventPreHandler",
            "Handle SimpleEventHandler",
            "PostHandle SimpleEventPostHandler");
    }

    [Fact]
    public async Task PublishAsync_WhenHandlerThrows_MarksHandlerAndPublishSpansAsError()
    {
        var publisher = BuildPublisher();
        using var telemetry = new TelemetryCollector();

        var act = () => publisher.PublishAsync(new ErrorEvent { ErrorMessage = "boom" });

        await act.Should().ThrowAsync<InvalidOperationException>();
        var handler = telemetry.Activities.Should().ContainSingle(a => a.DisplayName == "Handle ErrorEventHandler").Subject;
        var publish = telemetry.Activities.Should().ContainSingle(a => a.DisplayName == "Publish ErrorEvent").Subject;

        handler.ParentSpanId.Should().Be(publish.SpanId);
        handler.Status.Should().Be(ActivityStatusCode.Error);
        handler.Events.Should().ContainSingle(e => e.Name == "exception");
        publish.Status.Should().Be(ActivityStatusCode.Error);
        publish.GetTagItem("error.type").Should().Be(typeof(InvalidOperationException).FullName);
    }

    [Fact]
    public async Task PublishAsync_WithListener_RecordsDispatchDuration()
    {
        var publisher = BuildPublisher();
        using var telemetry = new TelemetryCollector();

        await publisher.PublishAsync(new MultiHandlerEvent());

        var measurement = telemetry.Measurements.Should().ContainSingle().Subject;
        measurement.Tags["arcanic.mediator.message.kind"].Should().Be("Event");
        measurement.Tags["arcanic.mediator.message.type"].Should().Be(typeof(MultiHandlerEvent).FullName);
    }

    private static IPublisher BuildPublisher()
    {
        var services = new ServiceCollection();
        services.AddArcanicMediator().AddEvents(Assembly.GetExecutingAssembly());
        services.AddSingleton<ExecutedTypeTracker>();
        return services.BuildServiceProvider().GetRequiredService<IPublisher>();
    }
}
