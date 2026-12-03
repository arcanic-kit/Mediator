using Arcanic.Mediator.Command.Abstractions;

namespace Arcanic.Mediator.Command.Tests.Data.Commands.Error;

/// <summary>Fails with an exception that wraps another; both messages hold user input.</summary>
public class WrappedErrorCommand : ICommand<ErrorCommandResponse>
{
    public string ErrorMessage { get; set; } = string.Empty;

    public string InnerErrorMessage { get; set; } = string.Empty;
}
