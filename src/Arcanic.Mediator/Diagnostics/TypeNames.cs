namespace Arcanic.Mediator.Diagnostics;

/// <summary>
/// Type names as they appear in span names and attributes, the same for messages, handlers and behaviors.
/// </summary>
/// <remarks>A copy of Arcanic.Endpoints' <c>TypeNames</c>: keep both in sync (see <see cref="MediatorTelemetry"/>).</remarks>
internal static class TypeNames
{
    /// <summary>
    /// The type name without generic arity, for span names: <c>LoggingBehavior`2</c> becomes <c>LoggingBehavior</c>.
    /// </summary>
    public static string GetDisplayName(Type type)
    {
        var tick = type.Name.IndexOf('`');

        return tick >= 0 ? type.Name[..tick] : type.Name;
    }

    /// <summary>
    /// The full type name, for attributes. For a closed generic, that of its definition
    /// (<c>Namespace.LoggingBehavior`2</c>): the closed name embeds assembly-qualified type arguments.
    /// </summary>
    public static string GetFullName(Type type) =>
        (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName ?? type.Name;
}
