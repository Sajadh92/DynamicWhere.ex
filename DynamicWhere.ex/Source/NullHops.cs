using DynamicWhere.ex.Optimization.Cache.Source;

namespace DynamicWhere.ex.Source;

/// <summary>
/// What a path passes through that may not be there.
/// </summary>
/// <remarks>
/// A database answers null for anything beneath a navigation that is absent. Expressions do not: one that reads
/// a value as the plain type it is declared with fails when the row comes back with null in it, and rows in
/// memory fail at the missing object itself. So a clause lifts such a value to its nullable type for a
/// database, and over rows in memory asks about each object first.
/// </remarks>
internal static class NullHops
{
    /// <summary>True when a member of this type can hold null.</summary>
    internal static bool CanBeNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

    /// <summary>The proper prefixes of a path that can hold null, or null when the path crosses a collection.</summary>
    /// <param name="owner">The type the path begins on.</param>
    /// <param name="path">The validated path.</param>
    internal static List<string>? Of(Type owner, string path)
    {
        string[] segments = path.Split('.');
        List<string> hops = new();
        Type type = owner;

        for (int i = 0; i < segments.Length; i++)
        {
            type = CacheReflection.FindProperty(type, segments[i])!.PropertyType;

            if (CacheReflection.GetCollectionElementType(type) is not null)
            {
                return null;
            }

            if (i < segments.Length - 1 && CanBeNull(type))
            {
                hops.Add(string.Join('.', segments.Take(i + 1)));
            }
        }

        return hops;
    }

    /// <summary>True where every object a path passes through is there, or an empty text when nothing can be missing.</summary>
    internal static string Present(IEnumerable<string> hops) => string.Join(" && ", hops.Select(hop => $"{hop} != null"));

    /// <summary>An expression that is null where any object it passes through is missing.</summary>
    internal static string OrNull(IReadOnlyCollection<string> hops, string expression) => hops.Count == 0
        ? expression
        : $"({string.Join(" || ", hops.Select(hop => $"{hop} == null"))} ? null : {expression})";

    /// <summary>
    /// A value read the way a grouping or an aggregate needs it: null where an object on its path is missing.
    /// </summary>
    /// <param name="owner">The type the path begins on.</param>
    /// <param name="path">The validated path.</param>
    /// <param name="inMemory">True over rows in memory, false where a provider translates the query.</param>
    internal static string Value(Type owner, string path, bool inMemory)
    {
        if (Of(owner, path) is not { Count: > 0 } hops)
        {
            return path;
        }

        return inMemory ? OrNull(hops, path) : Lifted(CacheReflection.GetFieldType(owner, path), path);
    }

    /// <summary>A value as its nullable type, which a provider reads as the same column.</summary>
    internal static string Lifted(Type type, string expression) =>
        CanBeNull(type) ? expression : $"(true ? {expression} : null)";
}
