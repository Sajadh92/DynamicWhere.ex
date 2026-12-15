using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Exceptions;

namespace DynamicWhere.ex.Source;

/// <summary>
/// The names System.Linq.Dynamic.Core keeps for itself when one begins a field path.
/// </summary>
/// <remarks>
/// Every expression the library builds is text the parser reads back, and it reads its own functions and
/// literals before it looks for a member. A path beginning with one of these never reaches the member:
/// <c>New</c>, <c>Iif</c>, <c>Np</c>, <c>IsNull</c>, <c>Is</c>, <c>As</c> and <c>Cast</c> raised the
/// parser's own <c>ParseException</c>, <c>True</c> and <c>False</c> an <c>InvalidOperationException</c>,
/// and <c>Null</c> was read as the null literal, so the predicate compared null with the caller's value
/// and the query returned no rows and no error.
/// <para>
/// Refused here by name, where a path is validated, so every clause answers the same way and the answer
/// is the library's own. A member that cannot be reached cannot be filtered, sorted, grouped, aggregated
/// or projected; rename the property and map the column with <c>[Column]</c>.
/// </para>
/// <para>
/// Only the first segment is affected: <c>Owner.New</c> reads the member, because the parser looks for a
/// member after a dot. The parser's context keywords — <c>it</c>, <c>root</c>, <c>parent</c> and
/// <c>outerIt</c> — are off (see <see cref="DynamicLinq"/>), so they name members like any other
/// identifier, and its predefined type names (<c>String</c>, <c>Math</c>, <c>Guid</c>, <c>Uri</c> and the
/// rest) are read as members too. Neither is listed here.
/// </para>
/// </remarks>
internal static class ReservedNames
{
    /// <summary>The names, matched whatever their letter case, as the parser matches them.</summary>
    internal static readonly IReadOnlyCollection<string> All = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "new", "iif", "np", "isnull", "is", "as", "cast", "true", "false", "null",
    };

    /// <summary>The words the parser reads as operators, whatever their letter case.</summary>
    private static readonly HashSet<string> Operators = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "andalso", "or", "orelse", "not", "mod",
        "eq", "equal", "ne", "neq", "notequal",
        "lt", "lessthan", "le", "lessthanequal", "gt", "greaterthan", "ge", "greaterthanequal",
    };

    /// <summary>True when any segment of a path is a word the parser reads as an operator.</summary>
    /// <remarks>
    /// Unlike <see cref="All"/>, these are operators wherever an identifier can stand: after a dot, and after
    /// the <c>as</c> that names a column. So a member of such a name cannot be reached by any clause written as
    /// text, and no column can be given it.
    /// </remarks>
    /// <param name="path">A path, or a single name.</param>
    internal static bool HoldsOperator(string? path) =>
        path is not null && path.Split('.').Any(segment => Operators.Contains(segment.Trim()));

    /// <summary>Refuses a path that holds an operator word, for a clause the parser reads.</summary>
    /// <remarks>
    /// Asked by those clauses and not where every path is validated, because a typed projection is built
    /// without the parser and reads such a member.
    /// </remarks>
    /// <param name="path">The path, already validated.</param>
    /// <exception cref="LogicException">
    /// Thrown with <c>FieldPath[{path}]StartsWithReservedName</c>. <c>LogicException.Subject</c> carries the word.
    /// </exception>
    internal static void RefuseOperator(string? path)
    {
        if (HoldsOperator(path))
        {
            throw new LogicException(
                ErrorCode.StartsWithReservedName(path!.Trim()),
                path.Split('.').Select(segment => segment.Trim()).First(Operators.Contains));
        }
    }

    /// <summary>Refuses a condition group any of whose fields holds an operator word.</summary>
    internal static void RefuseOperators(ConditionGroup group)
    {
        foreach (Condition condition in group.Conditions ?? Enumerable.Empty<Condition>())
        {
            RefuseOperator(condition.Field);
        }

        foreach (ConditionGroup sub in group.SubConditionGroups ?? Enumerable.Empty<ConditionGroup>())
        {
            RefuseOperators(sub);
        }
    }

    /// <summary>Refuses a grouping any of whose fields holds an operator word.</summary>
    internal static void RefuseOperators(GroupBy groupBy)
    {
        groupBy.Fields.ForEach(RefuseOperator);
        groupBy.AggregateBy.ForEach(aggregate => RefuseOperator(aggregate.Field));
    }

    /// <summary>True when a path begins with a name the parser keeps for itself.</summary>
    /// <param name="propertyPath">The path as the caller wrote it.</param>
    internal static bool Starts(string? propertyPath)
    {
        if (string.IsNullOrWhiteSpace(propertyPath))
        {
            return false;
        }

        string first = propertyPath!.Split('.')[0].Trim();

        return ((HashSet<string>)All).Contains(first);
    }

    /// <summary>Refuses a path the parser would read as its own.</summary>
    /// <param name="propertyPath">The path as the caller wrote it.</param>
    /// <exception cref="LogicException">
    /// Thrown with <c>FieldPath[{path}]StartsWithReservedName</c> when the first segment is one of these
    /// names. <c>LogicException.Subject</c> carries that segment.
    /// </exception>
    internal static void Refuse(string? propertyPath)
    {
        if (!Starts(propertyPath))
        {
            return;
        }

        throw new LogicException(
            ErrorCode.StartsWithReservedName(propertyPath!.Trim()), propertyPath.Split('.')[0].Trim());
    }
}
