using Arcanic.Mediator.Command.Abstractions.Handler;

namespace Arcanic.Mediator.Command.Tests.Data.Commands.Timeout;

public class TimeoutCommandHandler : ICommandHandler<TimeoutCommand>
{
    public Task HandleAsync(TimeoutCommand command, CancellationToken cancellationToken = default) =>
        throw new TaskCanceledException("The request timed out.");
}
