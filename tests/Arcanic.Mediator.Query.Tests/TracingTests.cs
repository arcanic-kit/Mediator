using System.Diagnostics;
using System.Reflection;
using Arcanic.Mediator.Query.Tests.Data.Queries.Error;
using Arcanic.Mediator.Query.Tests.Data.Queries.Simple;
using Arcanic.Mediator.Request.Abstractions;
using Arcanic.Mediator.Tests.Shared;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator.Query.Tests;

public class TracingTests
{
    [Fact]
    public async Task SendAsync_WithListener_EmitsSendSpanWithMessageTags()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new SimpleQuery { Value = 7 });

        var span = telemetry.Span("Send SimpleQuery");
        span.ParentSpanId.Should().Be(telemetry.Root.SpanId);
        span.GetTagItem("arcanic.mediator.message.kind").Should().Be("Query");
        span.GetTagItem("arcanic.mediator.message.type").Should().Be(typeof(SimpleQuery).FullName);
        span.Status.Should().Be(ActivityStatusCode.Unset);
        telemetry.ChildNames(span).Should().Equal(
            "PreHandle SimpleQueryPreHandler",
            "Handle SimpleQueryHandler",
            "PostHandle SimpleQueryPostHandler");
    }

    [Fact]
    public async Task SendAsync_WhenHandlerThrows_MarksSpanAsError()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        var act = () => mediator.SendAsync(new ErrorQuery { ErrorMessage = "boom" });

        await act.Should().ThrowAsync<InvalidOperationException>();
        var handler = telemetry.Span("Handle ErrorQueryHandler");
        handler.Status.Should().Be(ActivityStatusCode.Error);
        handler.Events.Should().ContainSingle(e => e.Name == "exception");

        var span = telemetry.Span("Send ErrorQuery");
        span.Status.Should().Be(ActivityStatusCode.Error);
        span.GetTagItem("error.type").Should().Be(typeof(InvalidOperationException).FullName);
        span.Events.Should().NotContain(e => e.Name == "exception");
    }

    [Fact]
    public async Task SendAsync_WithListener_RecordsDispatchDuration()
    {
        var mediator = BuildMediator();
        using var telemetry = new TelemetryCollector();

        await mediator.SendAsync(new SimpleQuery { Value = 1 });

        var measurement = telemetry.Measurements.Should().ContainSingle().Subject;
        measurement.Tags["arcanic.mediator.message.kind"].Should().Be("Query");
        measurement.Tags["arcanic.mediator.message.type"].Should().Be(typeof(SimpleQuery).FullName);
    }

    private static IMediator BuildMediator()
    {
        var services = new ServiceCollection();
        services.AddArcanicMediator().AddQueries(Assembly.GetExecutingAssembly());
        services.AddSingleton<ExecutedTypeTracker>();
        return services.BuildServiceProvider().GetRequiredService<IMediator>();
    }
}
