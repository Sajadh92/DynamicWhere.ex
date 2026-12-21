using DynamicWhere.ex.Policies.Attributes;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// Reads whether a type declares <c>[DwEntity(RefuseFrom = true)]</c>.
/// </summary>
/// <remarks>
/// Read from the attribute the type carries or inherits, as <see cref="JoinsRefusal"/> and
/// <see cref="SelectsRefusal"/> read their own.
/// </remarks>
internal static class FromRefusal
{
    /// <summary>What a refusal, and the decision recorded for it, names as its source.</summary>
    internal const string Origin = "DwEntityAttribute(RefuseFrom = true)";

    /// <summary>What a refusal names when <c>RequireCatalogForFrom</c> rejects an unexposed source.</summary>
    internal const string CatalogOrigin = "DwPolicyOptions.RequireCatalogForFrom";

    /// <summary>True when <paramref name="type"/> may not be selected as a dynamic <c>From</c> root source.</summary>
    internal static bool Declared(Type type) =>
        Attribute.GetCustomAttribute(type, typeof(DwEntityAttribute)) is DwEntityAttribute { RefuseFrom: true };
}
