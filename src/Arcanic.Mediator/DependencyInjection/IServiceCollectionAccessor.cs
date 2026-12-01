using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator.DependencyInjection;

/// <summary>
/// Exposes the <see cref="IServiceCollection"/> a mediator builder or service registrar registers into, so add-on
/// packages (for example <c>Arcanic.Mediator.OpenTelemetry</c>) can register their own services from a builder
/// extension.
/// </summary>
/// <remarks>
/// Implemented by <see cref="DefaultArcanicMediatorBuilder"/> and <see cref="ServiceRegistrar"/>. A custom builder or
/// registrar implements it to support those add-ons.
/// </remarks>
public interface IServiceCollectionAccessor
{
    /// <summary>
    /// Gets the service collection the mediator registers its services into.
    /// </summary>
    IServiceCollection Services { get; }
}
