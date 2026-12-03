<p align="center">
  <img src="https://raw.githubusercontent.com/arcanic-kit/mediator/main/assets/images/logo.png" alt="Arcanic Mediator logo" width="140" />
</p>

<h1 align="center">Arcanic Mediator</h1>

<p align="center">
  ✨ A fast, modular mediator for .NET — commands, queries and events with pipeline behaviors,<br />
  built on <code>Microsoft.Extensions.DependencyInjection</code>.
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/Arcanic.Mediator"><img src="https://img.shields.io/nuget/v/Arcanic.Mediator?style=for-the-badge&logo=nuget&logoColor=white&label=NuGet&color=8258E0" alt="NuGet version" /></a>
  <a href="https://www.nuget.org/packages/Arcanic.Mediator"><img src="https://img.shields.io/nuget/dt/Arcanic.Mediator?style=for-the-badge&logo=nuget&logoColor=white&label=Downloads&color=9B45D6" alt="NuGet downloads" /></a>
  <a href="https://dotnet.microsoft.com"><img src="https://img.shields.io/badge/.NET-10%20%7C%2011-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10 | 11" /></a>
  <a href="https://github.com/arcanic-kit/mediator/blob/main/LICENSE"><img src="https://img.shields.io/github/license/arcanic-kit/mediator?style=for-the-badge&color=B026B5" alt="MIT license" /></a>
</p>

## 🌟 Features

- 🧭 **CQRS out of the box** — commands, queries and events, each in its own package
- 🔗 **Pipeline behaviors** — for all messages, or just commands, queries or events
- 🪝 **Pre & post handlers** — validation, logging, caching around any handler
- 📣 **Fan-out events** — every handler runs, in registration order
- ⚡ **Fast** — dispatchers are cached per message type
- 🔭 **OpenTelemetry** — a span and a duration metric for every command, query and event, with one call
- 🧪 **Easy to test** — mock `SendAsync` and `PublishAsync` directly

## 📦 Installation

Install only what you need:

```bash
dotnet add package Arcanic.Mediator.Command
dotnet add package Arcanic.Mediator.Query
dotnet add package Arcanic.Mediator.Event
```

> 🎯 Targets **.NET 10** and **.NET 11**. On .NET 11 the packages depend on nothing outside Arcanic.Mediator — `Microsoft.Extensions.DependencyInjection.Abstractions` ships with the framework.
>
> 🔢 The major version follows .NET: **11.x** supports .NET 10 and 11. Still on .NET 8 or 9? Use **10.1.0**.

## 🚀 Quick start

### 1️⃣ Register

```csharp
builder.Services.AddArcanicMediator()
    .AddCommands(Assembly.GetExecutingAssembly())
    .AddQueries(Assembly.GetExecutingAssembly())
    .AddEvents(Assembly.GetExecutingAssembly());
```

Handlers are discovered automatically in the assemblies you pass.

### 2️⃣ Write a command ✍️

```csharp
public record CreateProductCommand(string Name, decimal Price) : ICommand<int>;

public class CreateProductCommandHandler(IPublisher publisher) : ICommandHandler<CreateProductCommand, int>
{
    public async Task<int> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken = default)
    {
        var id = 42; // save the product...

        await publisher.PublishAsync(new ProductCreatedEvent(id, command.Name), cancellationToken);
        return id;
    }
}
```

> 💡 Use `ICommand` and `ICommandHandler<TCommand>` for commands that return nothing.

### 3️⃣ Write a query 🔍

```csharp
public record GetProductQuery(int Id) : IQuery<ProductDto>;

public class GetProductQueryHandler : IQueryHandler<GetProductQuery, ProductDto>
{
    public Task<ProductDto> HandleAsync(GetProductQuery query, CancellationToken cancellationToken = default)
        => Task.FromResult(new ProductDto(query.Id, "Sample product", 19.99m));
}
```

### 4️⃣ Handle an event 📣

```csharp
public record ProductCreatedEvent(int Id, string Name) : IEvent;

public class SendWelcomeEmail : IEventHandler<ProductCreatedEvent>
{
    public Task HandleAsync(ProductCreatedEvent @event, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"📧 New product: {@event.Name}");
        return Task.CompletedTask;
    }
}
```

An event can have any number of handlers — they all run, one after another, in registration order. Publishing an event with no handlers does nothing.

### 5️⃣ Send it 📬

```csharp
[ApiController]
[Route("products")]
public class ProductsController(IMediator mediator) : ControllerBase
{
    [HttpGet("{id}")]
    public Task<ProductDto> Get(int id) => mediator.SendAsync(new GetProductQuery(id));

    [HttpPost]
    public Task<int> Create(CreateProductCommand command) => mediator.SendAsync(command);
}
```

## 🪝 Pre & post handlers

Run extra logic before or after a specific handler — no registration needed beyond `AddCommands` / `AddQueries` / `AddEvents`:

```csharp
public class ValidateCreateProduct : ICommandPreHandler<CreateProductCommand>
{
    public Task HandleAsync(CreateProductCommand command, CancellationToken cancellationToken = default)
    {
        if (command.Price <= 0) throw new ArgumentException("Price must be positive.");
        return Task.CompletedTask;
    }
}
```

Also available: `ICommandPostHandler<T>`, `IQueryPreHandler<T>`, `IQueryPostHandler<T>`, `IEventPreHandler<T>`, `IEventPostHandler<T>`.

## 🔗 Pipeline behaviors

Wrap messages with cross-cutting logic. Pick the scope you need:

| Interface | Runs for | Register with |
|-----------|----------|---------------|
| `IPipelineBehavior<,>` | 🌍 everything | `AddPipelineBehavior` |
| `IRequestPipelineBehavior<,>` | commands + queries | `AddRequestPipelineBehavior` |
| `ICommandPipelineBehavior<,>` | ✍️ commands | `AddCommandPipelineBehavior` |
| `IQueryPipelineBehavior<,>` | 🔍 queries | `AddQueryPipelineBehavior` |
| `IEventPipelineBehavior<,>` | 📣 events | `AddEventPipelineBehavior` |

```csharp
public class LoggingBehavior<TMessage, TResponse>(ILogger<LoggingBehavior<TMessage, TResponse>> logger)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    public async Task<TResponse> HandleAsync(TMessage message, PipelineDelegate<TResponse> next, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("▶️ {Message}", typeof(TMessage).Name);
        var response = await next(cancellationToken);
        logger.LogInformation("✅ {Message}", typeof(TMessage).Name);
        return response;
    }
}

builder.Services.AddArcanicMediator()
    .AddPipelineBehavior(typeof(LoggingBehavior<,>))
    .AddCommands(Assembly.GetExecutingAssembly());
```

**Execution order** — behaviors run in registration order, from the broadest scope to the narrowest:

```
🌍 Generic behaviors
  → Request behaviors
    → Command / Query / Event behaviors
      → 🪝 Pre-handlers
        → 🎯 Handler
      → 🪝 Post-handlers
```

## ⚙️ Configuration

Lifetimes default to `Transient`:

```csharp
builder.Services.AddArcanicMediator(config =>
{
    config.MediatorLifetime = InstanceLifetime.Scoped; // IMediator, IPublisher
    config.HandlerLifetime = InstanceLifetime.Scoped;  // handlers, pre/post handlers, behaviors
});
```

> ⚠️ Handlers that use scoped services (like a `DbContext`) should be `Scoped` or `Transient`. A `Singleton` mediator with `Scoped` handlers is rejected at startup.

## 🔭 OpenTelemetry

Trace every command, query and event, and measure how long they take:

```bash
dotnet add package Arcanic.Mediator.OpenTelemetry
```

```csharp
builder.Services.AddArcanicMediator()
    .AddCommands(Assembly.GetExecutingAssembly())
    .AddEvents(Assembly.GetExecutingAssembly())
    .AddTelemetry(); // 🔭 that's all the mediator needs
```

`AddTelemetry()` plugs the mediator into your app's OpenTelemetry setup. Your app still chooses where telemetry goes, as it already does for ASP.NET Core:

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation())
    .UseOtlpExporter(); // Aspire dashboard, Jaeger, Grafana, ...
```

A request then reads as one trace:

```
POST /products
└─ Send CreateProductCommand
   └─ Behavior LoggingBehavior
      ├─ PreHandle ValidateCreateProduct
      ├─ Handle CreateProductCommandHandler
      │  └─ Publish ProductCreatedEvent
      │     ├─ Handle SendWelcomeEmail
      │     └─ Handle UpdateSearchIndex
      └─ PostHandle AuditCreateProduct
```

| Span | Attributes |
|------|------------|
| `Send {Command or Query}` | `arcanic.mediator.message.kind` (`Command` / `Query`), `arcanic.mediator.message.type` |
| `Publish {Event}` | `arcanic.mediator.message.kind` (`Event`), `arcanic.mediator.message.type` |
| `Behavior {PipelineBehavior}` — one per behavior, wrapping the rest of the pipeline | `arcanic.mediator.behavior.type`, `arcanic.mediator.message.type` |
| `PreHandle {PreHandler}` / `PostHandle {PostHandler}` | `arcanic.mediator.handler.type`, `arcanic.mediator.message.type` |
| `Handle {Handler}` — one per handler for events | `arcanic.mediator.handler.type`, `arcanic.mediator.message.type` |

Behaviors nest in the order they run, so you see exactly where the time goes. When something throws, the step that threw gets the exception (type, message and stack trace) as a span event, and every span it passes through gets an `Error` status and an `error.type` attribute, so the trace carries the stack trace only once. A cancellation the caller asked for, through the token passed to `SendAsync` or `PublishAsync`, isn't an error: the spans and the metric record it without one.

📊 The metric `arcanic.mediator.dispatch.duration` (histogram, seconds) records every dispatch, with `arcanic.mediator.message.kind`, `arcanic.mediator.message.type` and, on failure, `error.type`. Its count is the number of dispatches.

> 💡 `AddTelemetry(o => o.EnableMetrics = false)` keeps tracing only (or `EnableTracing = false` for metrics only). Not using `Arcanic.Mediator.OpenTelemetry`? Subscribe directly with `AddSource("Arcanic.Mediator")` and `AddMeter("Arcanic.Mediator")`.
>
> 🔒 Exception messages often contain user input. `AddTelemetry(o => o.RecordExceptionMessages = false)` keeps them out of your telemetry backend; failed spans still get the status, `error.type`, and the types and stack traces of the exception and its inner exceptions.
>
> ⚡ With no listener attached, dispatching costs exactly what it did before: no span, no allocation.

## 🧪 Testing

`SendAsync` and `PublishAsync` are regular interface members of `IMediator` and `IPublisher`, so you can mock them directly with your favorite library.

### 🎭 Mock `IMediator` with Moq

```csharp
var mediator = new Mock<IMediator>();
mediator
    .Setup(m => m.SendAsync(It.IsAny<GetProductQuery>(), It.IsAny<CancellationToken>()))
    .ReturnsAsync(new ProductDto(1, "Test", 9.99m));

var controller = new ProductsController(mediator.Object);
var product = await controller.Get(1); // ✅ returns the mocked ProductDto

await controller.Create(new CreateProductCommand("Lamp", 10m));
mediator.Verify(m => m.SendAsync(
    It.Is<CreateProductCommand>(c => c.Name == "Lamp"),
    It.IsAny<CancellationToken>()), Times.Once);
```

### 🎭 Or with NSubstitute

```csharp
var mediator = Substitute.For<IMediator>();
mediator.SendAsync(Arg.Any<GetProductQuery>(), Arg.Any<CancellationToken>())
    .Returns(new ProductDto(1, "Test", 9.99m));

var controller = new ProductsController(mediator);

await controller.Create(new CreateProductCommand("Lamp", 10m));
await mediator.Received(1).SendAsync(
    Arg.Is<CreateProductCommand>(c => c.Name == "Lamp"),
    Arg.Any<CancellationToken>());
```

### 📣 Mock `IPublisher`

Check that a handler publishes the right event:

```csharp
var publisher = new Mock<IPublisher>();
var handler = new CreateProductCommandHandler(publisher.Object);

await handler.HandleAsync(new CreateProductCommand("Lamp", 10m));

publisher.Verify(p => p.PublishAsync(
    It.Is<ProductCreatedEvent>(e => e.Name == "Lamp"),
    It.IsAny<CancellationToken>()), Times.Once);
```

## 🧩 Packages

| Package | What it's for |
|---------|---------------|
| `Arcanic.Mediator.Command` | ✍️ Commands (writes) |
| `Arcanic.Mediator.Query` | 🔍 Queries (reads) |
| `Arcanic.Mediator.Event` | 📣 Events (notifications) |
| `Arcanic.Mediator.OpenTelemetry` | 🔭 Tracing and metrics — `AddTelemetry()` |
| `Arcanic.Mediator` | ⚙️ Core registration — pulled in automatically |
| `*.Abstractions` | 🪶 Interfaces only — reference these from your domain/application layers |

## 📂 Sample

See [samples/CleanArchitecture](https://github.com/arcanic-kit/mediator/tree/main/samples/CleanArchitecture) for a complete Clean Architecture app:

```bash
cd samples/CleanArchitecture/CleanArchitecture.WebApi
dotnet run
```

🔭 To see the traces and metrics, start it through [Aspire](https://aspire.dev) instead. The app host launches the API and opens the Aspire dashboard:

```bash
cd samples/CleanArchitecture/CleanArchitecture.AppHost
dotnet run
```

## 💬 Support

- 🐛 [Report an issue](https://github.com/arcanic-kit/mediator/issues)
- 📝 [Release notes](https://github.com/arcanic-kit/mediator/releases)

## 📄 License

MIT — see [LICENSE](https://github.com/arcanic-kit/mediator/blob/main/LICENSE).
