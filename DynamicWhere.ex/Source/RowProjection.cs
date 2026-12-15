using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Runs the projections the library builds as text, whose rows are types the parser emits.
/// </summary>
internal static class RowProjection
{
    /// <summary>The indexer every emitted row type inherits, spelled exactly so.</summary>
    private const string Indexer = "Item";

    private static readonly Regex IndexerColumn = new(@"(?<!\w)Item\s*[,)]", RegexOptions.CultureInvariant);

    /// <summary>Projects a query with a <c>new(...)</c> selector.</summary>
    /// <remarks>
    /// Against a provider the parser sets the members of a row one by one, each looked up by name, and a column
    /// called <c>Item</c> shares its name with the row type's indexer: the lookup raised
    /// <see cref="AmbiguousMatchException"/> and an order line could not be read with its <c>Item</c>. Such a
    /// selector is built through the row type's constructor instead, as the parser builds it for rows in
    /// memory, so the rows have the same type and members as any other. The members are then named on the
    /// outermost row, which is what lets an order or a filter composed on the result reach them.
    /// </remarks>
    /// <param name="source">The query to project.</param>
    /// <param name="selector">The selector, as the library wrote it.</param>
    internal static IQueryable Project(this IQueryable source, string selector)
    {
        if (source.Provider is EnumerableQuery || !NamesIndexer(selector))
        {
            return source.Select(DynamicLinq.Config, selector);
        }

        LambdaExpression row = DynamicExpressionParser.ParseLambda(
            DynamicLinq.Config, createParameterCtor: true, source.ElementType, resultType: null, selector);

        if (row.Body is NewExpression { Members: null, Constructor: { } constructor } built)
        {
            MemberInfo[] members = constructor.GetParameters()
                .Select(parameter => (MemberInfo)Column(built.Type, parameter.Name!))
                .ToArray();

            row = Expression.Lambda(Expression.New(constructor, built.Arguments, members), row.Parameters);
        }

        return source.Provider.CreateQuery(Expression.Call(
            typeof(Queryable),
            nameof(Queryable.Select),
            new[] { source.ElementType, row.Body.Type },
            source.Expression,
            Expression.Quote(row)));
    }

    /// <summary>The column of an emitted row type, never its indexer.</summary>
    private static PropertyInfo Column(Type row, string name) =>
        row.GetProperties().First(property => property.Name == name && property.GetIndexParameters().Length == 0);

    /// <summary>
    /// True when a row the selector builds may have a column called <c>Item</c>, written after <c>as</c> or taken
    /// from the member that ends the column.
    /// </summary>
    private static bool NamesIndexer(string selector) =>
        selector.Contains(Indexer, StringComparison.Ordinal) && IndexerColumn.IsMatch(selector);
}
