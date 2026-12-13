namespace DynamicWhere.ex.Enums;

/// <summary>
/// Specifies the type of relational join to apply between the current query and a target join source.
/// </summary>
public enum JoinType
{
    /// <summary>
    /// Returns only rows that have matching keys in both the outer query and the joined target source (<c>INNER JOIN</c>).
    /// </summary>
    Inner = 0,

    /// <summary>
    /// Returns all rows from the outer query and the matched rows from the joined target source,
    /// or <see langword="null"/> for the joined source when no match exists (<c>LEFT OUTER JOIN</c>).
    /// </summary>
    Left = 1
}
