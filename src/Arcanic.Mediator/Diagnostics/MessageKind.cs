namespace Arcanic.Mediator.Diagnostics;

/// <summary>
/// The kind of message being dispatched, used to name spans and tag telemetry.
/// </summary>
internal enum MessageKind
{
    /// <summary>A command sent through <c>IMediator</c>.</summary>
    Command,

    /// <summary>A query sent through <c>IMediator</c>.</summary>
    Query,

    /// <summary>An event published through <c>IPublisher</c>.</summary>
    Event
}
