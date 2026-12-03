using System.Runtime.CompilerServices;
using Arcanic.Mediator.Command.Abstractions.Handler;

namespace Arcanic.Mediator.Command.Tests.Data.Commands.Error;

public class WrappedErrorCommandHandler : ICommandHandler<WrappedErrorCommand, ErrorCommandResponse>
{
    public Task<ErrorCommandResponse> HandleAsync(WrappedErrorCommand command, CancellationToken cancellationToken = default)
    {
        try
        {
            Parse(command.InnerErrorMessage);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException(command.ErrorMessage, ex);
        }

        return Task.FromResult(new ErrorCommandResponse());
    }

    // Not inlined, so the inner exception's stack trace names it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Parse(string message) => throw new FormatException(message);
}
