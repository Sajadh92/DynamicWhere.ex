using DynamicWhere.ex.Enums;

namespace DynamicWhere.ex.Classes.Core;

/// <summary>
/// Defines a dynamic join between the current query and a named target <see cref="IQueryable"/> source.
/// </summary>
public class JoinBy
{
    /// <summary>
    /// The execution order of this join relative to other joins in the request. Must be unique within the joins list.
    /// Earlier joins (smaller <see cref="Sort"/>) may be referenced by later joins in <see cref="JoinCondition.LeftField"/>.
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// The join semantics to apply (<see cref="JoinType.Inner"/> or <see cref="JoinType.Left"/>).
    /// Defaults to <see cref="JoinType.Inner"/>.
    /// </summary>
    public JoinType Type { get; set; } = JoinType.Inner;

    /// <summary>
    /// The registered key of the target <see cref="IQueryable"/> in the caller-supplied join sources dictionary.
    /// </summary>
    public string? Target { get; set; }

    /// <summary>
    /// The unique identifier prefix used to reference fields of the joined source across
    /// <c>Selects</c>, <c>ConditionGroup</c>, <c>GroupBy</c>, <c>AggregateBy</c>, and <c>Orders</c>
    /// (e.g., <c>"upload"</c> for <c>"upload.FileName"</c>).
    /// </summary>
    public string? Alias { get; set; }

    /// <summary>
    /// One or more equality key conditions combined with logical <c>AND</c> to form the join's <c>ON</c> clause.
    /// </summary>
    public List<JoinCondition> On { get; set; } = new();

    /// <summary>
    /// Returns a deep copy of this join definition.
    /// </summary>
    /// <returns>A new <see cref="JoinBy"/> with an independent <see cref="On"/> list and cloned conditions.</returns>
    public JoinBy Clone() => new()
    {
        Sort = Sort,
        Type = Type,
        Target = Target,
        Alias = Alias,
        On = On is null ? null! : On.ConvertAll(c => c?.Clone()!)
    };
}
