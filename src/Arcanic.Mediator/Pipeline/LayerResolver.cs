using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Pipeline;

namespace Arcanic.Mediator.Pipeline;

/// <summary>
/// Resolves one layer of pipeline behaviors (for example all command behaviors) for a dispatch.
/// </summary>
/// <typeparam name="TMessage">The message type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
/// <param name="serviceProvider">The provider of the current dispatch.</param>
internal delegate IEnumerable<IPipelineBehavior<TMessage, TResponse>> LayerResolver<TMessage, TResponse>(
    IServiceProvider serviceProvider)
    where TMessage : IMessage;
