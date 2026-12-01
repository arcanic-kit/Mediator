namespace Arcanic.Mediator.Diagnostics;

/// <summary>
/// A step of a dispatch that gets its own child span under the send or publish span.
/// </summary>
internal enum PipelineStep
{
    /// <summary>A pipeline behavior, for example <c>Behavior LoggingBehavior</c>.</summary>
    Behavior,

    /// <summary>A pre-handler, for example <c>PreHandle ValidateCreateProduct</c>.</summary>
    PreHandler,

    /// <summary>The handler (or, for an event, each handler), for example <c>Handle CreateProductCommandHandler</c>.</summary>
    Handler,

    /// <summary>A post-handler, for example <c>PostHandle AuditCreateProduct</c>.</summary>
    PostHandler
}
