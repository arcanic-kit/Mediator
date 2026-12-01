namespace Arcanic.Mediator.Tests.Shared;

/// <summary>
/// Tests that assert on process-wide telemetry settings (such as whether exception messages are recorded) join this
/// collection, so they never run in parallel with each other.
/// </summary>
[CollectionDefinition(Name)]
public sealed class TelemetryCollection
{
    public const string Name = "Telemetry";
}
