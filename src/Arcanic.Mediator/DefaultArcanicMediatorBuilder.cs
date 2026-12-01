using Arcanic.Mediator.Abstractions;
using Arcanic.Mediator.Abstractions.Configuration;
using Arcanic.Mediator.Abstractions.DependencyInjection;
using Arcanic.Mediator.Abstractions.Pipeline;
using Arcanic.Mediator.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Arcanic.Mediator;

/// <summary>
/// Default implementation of the Arcanic mediator builder for configuring mediator services.
/// </summary>
public class DefaultArcanicMediatorBuilder: IArcanicMediatorBuilder, IServiceCollectionAccessor
{
    /// <summary>
    /// Lazy singleton accessor for the DependencyRegistry instance.
    /// </summary>
    public IServiceRegistrar ServiceRegistrar { get; }

    /// <inheritdoc />
    public IServiceCollection Services { get; }

    /// <summary>
    /// Initializes a new instance of the DefaultArcanicMediatorBuilder class.
    /// </summary>
    /// <param name="services">The service collection for dependency injection.</param>
    /// <param name="configuration">The configuration settings for the mediator service.</param>
    public DefaultArcanicMediatorBuilder(IServiceCollection services, ArcanicMediatorConfiguration configuration)
    {
        Services = services;
        ServiceRegistrar = new ServiceRegistrar(configuration, services);
    }

    /// <summary>
    /// Adds a pipeline behavior to the mediator configuration.
    /// </summary>
    /// <param name="pipelineBehaviorType">The type implementing the pipeline behavior.</param>
    /// <returns>The current builder instance for method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when pipelineBehaviorType is null.</exception>
    /// <exception cref="ArgumentException">Thrown when pipelineBehaviorType does not implement IPipelineBehavior interface.</exception>
    public IArcanicMediatorBuilder AddPipelineBehavior(Type pipelineBehaviorType)
    {
        PipelineBehaviorValidator.Validate(pipelineBehaviorType, typeof(IPipelineBehavior<,>), nameof(pipelineBehaviorType));

        ServiceRegistrar.TryRegister(typeof(IPipelineBehavior<,>), pipelineBehaviorType);

        return this;
    }
}