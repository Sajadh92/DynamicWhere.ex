using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Source;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// The members that tell one row of a join source from another.
/// </summary>
/// <remarks>
/// Read from the EF Core model for an entity query: its primary key, its alternate keys and its unique
/// indexes. A projection is followed back to the columns its members copy, so a row type that copies the key
/// keeps it. Where no model answers, for rows in memory, a keyless type or a projection that copies no key,
/// the row type says for itself: a member carrying <see cref="KeyAttribute"/>, or failing that one named
/// <c>Id</c> or the type's name followed by <c>Id</c>.
/// </remarks>
internal static class RowKey
{
    /// <summary>A filter that only leaves out rows with an empty key, which no join matches anyway.</summary>
    private static readonly Regex NotNullOnly = new(
        @"^\s*\(?\s*[\w\[\]""`\.]+\s+IS\s+NOT\s+NULL\s*\)?(\s+AND\s+\(?\s*[\w\[\]""`\.]+\s+IS\s+NOT\s+NULL\s*\)?)*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>True when no two rows of the source share a value of the given members taken together.</summary>
    internal static bool IsUnique(IQueryable source, IReadOnlyCollection<string> members) =>
        members.Count > 0
        && Keys(source).Any(key => key.All(part => members.Contains(part, StringComparer.OrdinalIgnoreCase)));

    /// <summary>
    /// The members of the source's first key, or an empty list when nothing says what tells its rows apart.
    /// </summary>
    internal static IReadOnlyList<string> Of(IQueryable source) =>
        Keys(source).FirstOrDefault() ?? (IReadOnlyList<string>)Array.Empty<string>();

    private static IEnumerable<IReadOnlyList<string>> Keys(IQueryable source)
    {
        if (source.Provider is EnumerableQuery)
        {
            return Declared(source.ElementType);
        }

        MethodCallExpression? select = DefaultOrder.BuildsRows(source.Expression)
            ? DefaultOrder.RowSelect(source.Expression)
            : null;

        // A row the chain can hand back twice has no key, whatever its type says.
        if (Repeats(source.Expression, until: select))
        {
            return Array.Empty<IReadOnlyList<string>>();
        }

        // Rows built from others it cannot follow, a grouping's or a join's, have the key their own type
        // marks and nothing read from a name.
        if (select is not null && Repeats(select.Arguments[0], until: null))
        {
            return Marked(source.ElementType);
        }

        if (select is null)
        {
            return QueryRoot.EntityType(source.Expression, source.ElementType) is { } entity
                   && EntityKeys(entity).ToList() is { Count: > 0 } mapped
                ? mapped
                : Declared(source.ElementType);
        }

        List<IReadOnlyList<string>> copied = CopiedKeys(source, select).ToList();

        return copied.Count > 0 ? copied : Declared(source.ElementType, RowShape.OfUntyped(source));
    }

    /// <summary>True when a call along the chain can return one row more than once.</summary>
    private static bool Repeats(Expression expression, MethodCallExpression? until)
    {
        for (Expression? node = expression; node is MethodCallExpression call && !ReferenceEquals(call, until);
             node = call.Arguments.Count > 0 ? call.Arguments[0] : null)
        {
            if (!QueryRoot.KeepsRows(call) || call.Method.Name == nameof(Queryable.Concat))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<IReadOnlyList<string>> EntityKeys(IEntityType entity)
    {
        IKey? primary = entity.FindPrimaryKey();

        IEnumerable<IReadOnlyList<IProperty>> keys = entity.GetKeys()
            .OrderBy(key => ReferenceEquals(key, primary) ? 0 : 1)
            .Select(key => key.Properties)
            .Concat(entity.GetIndexes().Where(CoversEveryKeyedRow).Select(index => index.Properties));

        foreach (IReadOnlyList<IProperty> key in keys)
        {
            // A shadow column tells rows apart and has no member a join could name.
            if (key.All(part => part.PropertyInfo is not null))
            {
                yield return key.Select(part => part.Name).ToList();
            }
        }
    }

    private static bool CoversEveryKeyedRow(IIndex index) =>
        index.IsUnique
        && (index.FindAnnotation("Relational:Filter")?.Value is not string filter || NotNullOnly.IsMatch(filter));

    /// <summary>The keys of the entity beneath a projection whose every part some member copies.</summary>
    private static IEnumerable<IReadOnlyList<string>> CopiedKeys(IQueryable source, MethodCallExpression select)
    {
        LambdaExpression selector = (LambdaExpression)DefaultOrder.StripQuotes(select.Arguments[1]);

        if (QueryRoot.EntityType(source.Expression, selector.Parameters[0].Type) is not { } entity)
        {
            yield break;
        }

        RowShape rows = RowShape.OfUntyped(source);
        Dictionary<string, string> memberOf = new(StringComparer.OrdinalIgnoreCase);

        foreach (PropertyInfo member in CacheReflection.GetTypeProperties(source.ElementType).Values)
        {
            if (rows.CopiedFrom(member.Name) is { } column)
            {
                memberOf.TryAdd(column, member.Name);
            }
        }

        foreach (IReadOnlyList<string> key in EntityKeys(entity))
        {
            if (key.All(memberOf.ContainsKey))
            {
                yield return key.Select(part => memberOf[part]).ToList();
            }
        }
    }

    /// <summary>The key a row type declares for itself, by attribute or by name.</summary>
    /// <param name="type">The row type.</param>
    /// <param name="rows">
    /// What a projection assigns, when the rows come from one. A member known to copy a column that is not a
    /// key is not taken for one by its name.
    /// </param>
    private static IEnumerable<IReadOnlyList<string>> Declared(Type type, RowShape? rows = null)
    {
        IReadOnlyList<IReadOnlyList<string>> marked = Marked(type);

        if (marked.Count > 0)
        {
            return marked;
        }

        return CacheReflection.GetTypeProperties(type).Values
            .Where(member => string.Equals(member.Name, "Id", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(member.Name, type.Name + "Id", StringComparison.OrdinalIgnoreCase))
            .Where(member => rows is null || rows.CopiedFrom(member.Name) is null)
            .Take(1)
            .Select(member => new[] { member.Name });
    }

    /// <summary>The members a type marks with <see cref="KeyAttribute"/>, as one key, or none.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Marked(Type type)
    {
        List<string> marked = CacheReflection.GetTypeProperties(type).Values
            .Where(member => member.IsDefined(typeof(KeyAttribute), inherit: true))
            .Select(member => member.Name)
            .ToList();

        return marked.Count > 0 ? new[] { marked } : Array.Empty<IReadOnlyList<string>>();
    }
}
