using DynamicWhere.ex.Policies.Attributes;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// Reads whether a type declares <c>[DwEntity(RefuseJoins = true)]</c>.
/// </summary>
/// <remarks>
/// Read from the attribute the type carries or inherits, as <see cref="SelectsRefusal"/> reads its own. Only
/// a request with joins asks, so the answer is not kept.
/// </remarks>
internal static class JoinsRefusal
{
    /// <summary>What a refusal, and the decision recorded for it, names as its source.</summary>
    internal const string Origin = "DwEntityAttribute(RefuseJoins = true)";

    /// <summary>True when <paramref name="type"/> takes part in no join a caller writes.</summary>
    internal static bool Declared(Type type) =>
        Attribute.GetCustomAttribute(type, typeof(DwEntityAttribute)) is DwEntityAttribute { RefuseJoins: true };
}
