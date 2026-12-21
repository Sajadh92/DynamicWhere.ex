using System.Linq.Dynamic.Core;
using DynamicWhere.ex.Classes.Core;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Shared pagination math and <c>Skip</c>/<c>Take</c> helpers used by both plain query extensions
/// and <see cref="JoinQueryEngine"/>.
/// </summary>
internal static class QueryPaging
{
    /// <summary>
    /// The number of rows before a page, held to what <c>Skip</c> can take.
    /// </summary>
    /// <remarks>
    /// Worked out in 64 bits. In 32 the product wraps for a large enough page number, and a negative
    /// offset is an error on SQL Server and PostgreSQL and the first page again on SQLite and in memory,
    /// where the answer to a page past the last row is an empty page.
    /// </remarks>
    internal static int Offset(PageBy page) =>
        (int)Math.Min((long)(page.PageNumber - 1) * page.PageSize, int.MaxValue);

    /// <summary>
    /// The total number of pages for <paramref name="totalCount"/> rows at <paramref name="pageSize"/> rows per page.
    /// </summary>
    internal static int PageCount(int totalCount, int pageSize) =>
        pageSize == 0
            ? (totalCount == 0 ? 0 : 1)
            : (int)Math.Ceiling((double)totalCount / pageSize);

    /// <summary>Applies <paramref name="page"/> to a non-generic query.</summary>
    internal static IQueryable Apply(IQueryable query, PageBy page) =>
        query.Skip(Offset(page)).Take(page.PageSize);

    /// <summary>Applies <paramref name="page"/> to a typed query.</summary>
    internal static IQueryable<T> Apply<T>(IQueryable<T> query, PageBy page) =>
        query.Skip(Offset(page)).Take(page.PageSize);
}
