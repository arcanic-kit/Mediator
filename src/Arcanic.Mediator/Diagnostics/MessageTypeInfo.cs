namespace Arcanic.Mediator.Diagnostics;

/// <summary>
/// Telemetry strings for a message type, computed once per type so a dispatch never allocates them.
/// </summary>
/// <typeparam name="TMessage">The concrete message type.</typeparam>
internal static class MessageTypeInfo<TMessage>
{
    /// <summary>The full name of the message type, used as the <c>arcanic.mediator.message.type</c> tag.</summary>
    public static readonly string FullName = TypeNames.GetFullName(typeof(TMessage));

    /// <summary>The span name for a command or query, for example <c>Send CreateProductCommand</c>.</summary>
    public static readonly string SendSpanName = "Send " + TypeNames.GetDisplayName(typeof(TMessage));

    /// <summary>The span name for an event, for example <c>Publish ProductCreatedEvent</c>.</summary>
    public static readonly string PublishSpanName = "Publish " + TypeNames.GetDisplayName(typeof(TMessage));
}
