using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Pipeline;
using Arcanic.Mediator.Command.Abstractions;
using Arcanic.Mediator.Command.Abstractions.Handler;
using Arcanic.Mediator.Command.Abstractions.Pipeline;
using Arcanic.Mediator.Request.Abstractions.Pipeline;
using Arcanic.Mediator.Diagnostics;
using Arcanic.Mediator.Pipeline;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator.Command.Dispatcher;

/// <summary>
/// Concrete implementation of command dispatcher for a specific command type.
/// Handles the dispatch of the appropriate command handler and applies any registered pipeline behaviors.
/// </summary>
/// <typeparam name="TCommand">The type of command to dispatch.</typeparam>
public class CommandDispatcher<TCommand> : CommandDispatcherBase
    where TCommand : ICommand
{
    /// <summary>
    /// Dispatches the specified command using the provided service provider and cancellation token.
    /// Casts the command to the appropriate type and delegates to the strongly-typed dispatcher.
    /// </summary>
    /// <param name="command">The command to dispatch (as an object).</param>
    /// <param name="serviceProvider">The service provider for resolving dependencies.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task representing the asynchronous operation, with an optional result object.
    /// </returns>
    public override async Task<object?> DispatchAsync(object command, IServiceProvider serviceProvider,
        CancellationToken cancellationToken) =>
        await DispatchAsync((ICommand) command, serviceProvider, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Dispatches the specified command using the provided service provider and cancellation token.
    /// Resolves the appropriate command handler and applies all registered pipeline behaviors in reverse order.
    /// </summary>
    /// <param name="command">The command to dispatch.</param>
    /// <param name="serviceProvider">The service provider for resolving dependencies.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A task representing the asynchronous operation, with a result of type <see cref="Unit"/>.
    /// </returns>
    private Task<Unit> DispatchAsync(ICommand command, IServiceProvider serviceProvider,
        CancellationToken cancellationToken)
    {
        // Defines the core handler delegate that invokes the command handler.
        async Task<Unit> Handler(CancellationToken t = default)
        {
            // No locals here: they would become fields of this async state machine on every dispatch.
            await InvokeHandlerAsync(serviceProvider.GetRequiredService<ICommandHandler<TCommand>>(), (TCommand) command,
                t == default ? cancellationToken : t).ConfigureAwait(false);

            return Unit.Value;
        }

        return PipelineRunner.RunAsync((TCommand) command, MessageKind.Command, Handler, serviceProvider, cancellationToken,
            static sp => sp.GetServices<ICommandPipelineBehavior<TCommand, Unit>>(),
            static sp => sp.GetServices<IRequestPipelineBehavior<TCommand, Unit>>(),
            static sp => sp.GetServices<IPipelineBehavior<TCommand, Unit>>());
    }

    /// <summary>
    /// Runs <paramref name="handler"/>, inside a <c>Handle {Name}</c> span when tracing.
    /// </summary>
    private static Task InvokeHandlerAsync(ICommandHandler<TCommand> handler, TCommand command,
        CancellationToken cancellationToken) =>
        MediatorTelemetry.IsTracingEnabled
            ? TraceHandlerAsync(handler, command, cancellationToken)
            : handler.HandleAsync(command, cancellationToken);

    /// <summary>
    /// Runs <paramref name="handler"/> inside a <c>Handle {Name}</c> span. A separate method so its closure is only
    /// allocated when tracing.
    /// </summary>
    private static Task TraceHandlerAsync(ICommandHandler<TCommand> handler, TCommand command,
        CancellationToken cancellationToken) =>
        MediatorTelemetry.TraceStepAsync<TCommand>(PipelineStep.Handler, handler.GetType(),
            () => handler.HandleAsync(command, cancellationToken), cancellationToken);
}
