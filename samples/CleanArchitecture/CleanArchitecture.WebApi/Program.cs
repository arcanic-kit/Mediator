using CleanArchitecture.Infrastructure;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.AddInfrastructureServices();

// App-wide OpenTelemetry setup. The mediator's spans and metrics join it through .AddTelemetry()
// in ApplicationExtensions. Exported over OTLP: run CleanArchitecture.AppHost and Aspire sets the
// OTEL_* environment variables (endpoint, service name) so everything shows up in the Aspire dashboard.
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation())
    .UseOtlpExporter();

var app = builder.Build();

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();
app.Run();
