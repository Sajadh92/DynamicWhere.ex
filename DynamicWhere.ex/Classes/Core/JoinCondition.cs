namespace DynamicWhere.ex.Classes.Core;

/// <summary>
/// Represents a single key-equality pair (<c>LeftField = RightField</c>) within a <see cref="JoinBy"/> clause.
/// </summary>
public class JoinCondition
{
    /// <summary>
    /// The field path on the root entity (e.g., <c>"PaymentUploadId"</c>) or on a previously joined alias
    /// (e.g., <c>"upload.FundingAccountId"</c>).
    /// </summary>
    public string? LeftField { get; set; }

    /// <summary>
    /// The field path on the target joined source (e.g., <c>"Id"</c> or <c>"Metadata.ExternalId"</c>).
    /// </summary>
    public string? RightField { get; set; }

    /// <summary>
    /// Returns a deep copy of this join condition.
    /// </summary>
    /// <returns>A new <see cref="JoinCondition"/> carrying the same field paths.</returns>
    public JoinCondition Clone() => new()
    {
        LeftField = LeftField,
        RightField = RightField
    };
}
