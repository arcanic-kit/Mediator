using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Pipeline;
using Arcanic.Mediator.Event.Abstractions;
using Arcanic.Mediator.Event.Abstractions.Handler;
using Arcanic.Mediator.Event.Abstractions.Pipeline;
using Arcanic.Mediator.Diagnostics;
using Arcanic.Mediator.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator.Event.Dispatcher;

/// <summary>
/// Concrete implementation of event dispatcher for a specific event type.
/// Handles the dispatch of the appropriate event handler and applies any registered pipeline behaviors.
/// </summary>
/// <typeparam name="TEvent">The type of event to dispatch.</typeparam>
public class EventDispatcher<TEvent> : EventDispatcherBase
    where TEvent : IEvent
{
    /// <summary>
    /// Dispatches the specified event using the provided service provider and cancellation token.
    /// Casts the event to the appropriate type and delegates to the strongly-typed dispatcher.
    /// </summary>
    /// <param name="event">The event to dispatch (as an object).</param>
    /// <param name="serviceProvider">The service provider for resolving dependencies.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task representing the asynchronous operation, with an optional result object.
    /// </returns>
    public override async Task<object?> DispatchAsync(object @event, IServiceProvider serviceProvider,
        CancellationToken cancellationToken) =>
        await DispatchAsync((IEvent) @event, serviceProvider, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Dispatches the specified event using the provided service provider and cancellation token.
    /// Resolves all registered event handlers and applies all registered pipeline behaviors in reverse order.
    /// Handlers are invoked sequentially in registration order; publishing an event with no handlers is a no-op.
    /// </summary>
    /// <param name="event">The event to dispatch.</param>
    /// <param name="serviceProvider">The service provider for resolving dependencies.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task representing the asynchronous operation, with a result of type <see cref="Unit"/>.
    /// </returns>
    private async Task<Unit> DispatchAsync(IEvent @event, IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        // Defines the core handler delegate that invokes every registered event handler.
        async Task<Unit> Handler(CancellationToken t = default)
        {
            var token = t == default ? cancellationToken : t;

            foreach (var handler in serviceProvider.GetServices<IEventHandler<TEvent>>())
            {
                await (MediatorTelemetry.IsTracingEnabled
                    ? HandleWithSpanAsync(handler, (TEvent) @event, token)
                    : handler.HandleAsync((TEvent) @event, token)).ConfigureAwait(false);
            }

            return Unit.Value;
        }

        return await PipelineRunner.RunAsync((TEvent) @event, MessageKind.Event, Handler, serviceProvider, cancellationToken,
            static sp => sp.GetServices<IEventPipelineBehavior<TEvent, Unit>>(),
            static sp => sp.GetServices<IPipelineBehavior<TEvent, Unit>>()).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one handler inside its own <c>Handle {Name}</c> span, so a slow or failing handler stands out under the
    /// publish span. A separate method so its closure is only allocated when tracing, and the handler loop's state
    /// machine stays as small as without telemetry.
    /// </summary>
    private static Task HandleWithSpanAsync(IEventHandler<TEvent> handler, TEvent @event,
        CancellationToken cancellationToken) =>
        MediatorTelemetry.TraceStepAsync<TEvent>(PipelineStep.Handler, handler.GetType(),
            () => handler.HandleAsync(@event, cancellationToken), cancellationToken);
}
