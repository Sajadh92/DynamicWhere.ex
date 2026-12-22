using DynamicWhere.ex.Policies.Attributes;

namespace DynamicWhere.API.Models;

/// <summary>
/// An employee card, projected from <see cref="Employee"/> and read whole.
/// </summary>
/// <remarks>
/// New in 3.5.0: <see cref="DwEntityAttribute.RefuseSelects"/>. A card is shown as one unit, and a caller
/// narrowing it would get a row reporting an empty string for every member they did not name, which reads
/// as data. The policy refuses a non-empty <c>Selects</c> for it with <c>SelectsRefused</c>, and because the
/// refusal is the policy's own it is traced, audited and simulated. Paired with <c>RequirePolicy</c>,
/// because an unguarded query never reads the flag.
/// <para>
/// New in 3.6.0: <see cref="DwEntityAttribute.RefuseJoins"/>. No caller may combine a card with another
/// source, as the root of a join or as its target.
/// </para>
/// </remarks>
[DwEntity(RequirePolicy = true, RefuseSelects = true, RefuseJoins = true)]
public class EmployeeCardRow
{
    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Department { get; set; } = string.Empty;

    public string Position { get; set; } = string.Empty;
}

/// <summary>
/// An employee work queue, projected from <see cref="Employee"/> and paged by a field many rows share.
/// </summary>
/// <remarks>
/// New in 3.5.0: <see cref="DwEntityAttribute.DefaultOrderAsTiebreak"/>. A caller paging by
/// <c>Department</c>, which every member of a team shares, leaves the order of a team's rows to the
/// database, and PostgreSQL may break those ties differently on every page, so a row can show on two pages
/// and another on none. The declared default follows the caller's orders and ends on the key, so the order
/// is total.
/// </remarks>
[DwEntity(RequirePolicy = true, DefaultOrder = "LastName, Id", DefaultOrderAsTiebreak = true)]
public class EmployeeQueueRow
{
    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Department { get; set; } = string.Empty;

    public string Position { get; set; } = string.Empty;
}

/// <summary>
/// An employee directory projection demonstrating guarded dynamic self-joins across foreign-key IDs:
/// forced active-only scoping on the joined manager source, masked + aliased email, generalized salary
/// with a k-anonymity group floor, a join-restricted sync key, and a non-selectable internal note.
/// </summary>
[DwEntity(RequirePolicy = true)]
public class EmployeeDirectoryRow
{
    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    [DwAlias("staff_email")]
    [DwMask(DynamicWhere.ex.Policies.Enums.MaskStrategy.Email)]
    [DwNoOrder]
    public string Email { get; set; } = string.Empty;

    public string Department { get; set; } = string.Empty;

    [DwForceWhere(DynamicWhere.ex.Enums.Operator.Equal, Value = "true")]
    public bool IsActive { get; set; }

    [DwGeneralize(DynamicWhere.ex.Policies.Enums.GeneralizeMode.Round, Step = 5000, AllowAggregate = true, MinGroupSize = 2)]
    [DwNoOrder]
    public decimal Salary { get; set; }

    public Guid? ManagerId { get; set; }

    [DwNoJoin]
    public Guid? RestrictedSyncKey { get; set; }

    [DwNoSelect]
    public string InternalNote { get; set; } = string.Empty;
}

/// <summary>
/// The line a directory shows for an employee's manager, projected from <see cref="Employee"/> and read
/// through a join only.
/// </summary>
/// <remarks>
/// New in 3.8.0: <see cref="DwEntityAttribute.RefuseFrom"/>. One endpoint offers several sources by name and
/// the request's <c>From</c> picks the root. A source declared with it is never that root: the policy
/// refuses it with <c>FromSourceDenied</c>, and under the strict tier exactly as a name the host never
/// listed. A join still reaches it, which is what it is there for; <c>RefuseJoins</c> would close that too.
/// Paired with <c>RequirePolicy</c>, because an unguarded query never reads the flag.
/// </remarks>
[DwEntity(RequirePolicy = true, RefuseFrom = true)]
public class EmployeeManagerRow
{
    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Department { get; set; } = string.Empty;
}
