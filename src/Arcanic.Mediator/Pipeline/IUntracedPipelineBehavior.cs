namespace Arcanic.Mediator.Pipeline;

/// <summary>
/// Marks a built-in pipeline behavior that gets no span of its own, because it traces its own steps instead:
/// the pre/post-handler behaviors give each pre-handler and post-handler its own span.
/// </summary>
internal interface IUntracedPipelineBehavior;
