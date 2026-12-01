using Arcanic.Mediator.Abstractions.Pipeline;
using Arcanic.Mediator.Command.Abstractions;
using Arcanic.Mediator.Command.Abstractions.Pipeline;

namespace Arcanic.Mediator.Command.Tests.Data.Pipelines;

/// <summary>
/// A behavior whose dependency is never registered, so resolving it throws. Only registered by the tests that need it.
/// </summary>
public class UnresolvableCommandPipelineBehavior<TCommand, TResponse>(UnresolvableCommandPipelineBehavior<TCommand, TResponse>.IMissingDependency dependency)
    : ICommandPipelineBehavior<TCommand, TResponse>
    where TCommand : ICommand
{
    public interface IMissingDependency;

    public Task<TResponse> HandleAsync(TCommand command, PipelineDelegate<TResponse> next, CancellationToken cancellationToken = default)
    {
        _ = dependency;
        return next(cancellationToken);
    }
}
