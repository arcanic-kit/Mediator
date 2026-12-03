using Arcanic.Mediator.Command.Abstractions;

namespace Arcanic.Mediator.Command.Tests.Data.Commands.Timeout;

/// <summary>Fails with a cancellation its caller didn't ask for, like an HTTP client timing out inside a handler.</summary>
public class TimeoutCommand : ICommand;
