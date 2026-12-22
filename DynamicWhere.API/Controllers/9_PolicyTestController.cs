using DynamicWhere.API.Data;
using DynamicWhere.API.Models;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Audit;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace DynamicWhere.API.Controllers;

/// <summary>
/// Controller for testing the field-level policy layer against a real database.
/// Covers: the unguarded refusal, gating, operator restriction, alias resolution, forced predicates,
/// required filters, all transform kinds, the k-anonymity floor, cost, audit, trace, and the
/// no-write-back guarantee.
/// </summary>
/// <remarks>
/// Every endpoint runs against <see cref="Employee"/>, the one entity no other controller queries,
/// so <c>[DwEntity(RequirePolicy = true)]</c> can refuse unguarded reads here without failing the
/// nine suites next door.
/// <para>
/// These endpoints deviate from the house shape in one way, and for one reason. Most of what a
/// policy does is <em>refuse</em>, so the expected result of half this file is an exception. The
/// usual <c>catch</c>-reports-failure block would mark a working denial as a broken test and a
/// silently removed control as a pass — precisely inverted. <see cref="Refuses"/> asserts the
/// refusal and its error code; <see cref="Allows"/> asserts the query ran.
/// </para>
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class PolicyTestController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<PolicyTestController> _logger;

    public PolicyTestController(AppDbContext context, ILogger<PolicyTestController> logger)
    {
        _context = context;
        _logger = logger;
    }

    // ------------------------------------------------------------------ context and helpers

    /// <summary>
    /// Builds the caller for a request and loads whatever the store pinned to it.
    /// </summary>
    /// <remarks>
    /// Once per request, never once per query. A context carries the snapshot it was served, and the
    /// staleness ceiling measures how old that snapshot is — so a context reused across requests
    /// eventually fails rather than silently serving yesterday's policy.
    /// <para>
    /// An unprepared context is refused by the store provider rather than quietly resolving from
    /// attributes alone, which would look like a working policy with the dynamic half missing.
    /// </para>
    /// </remarks>
    private static async Task<DwPolicyContext> CallerAsync(
        string user = "u-1001", string role = "Support", string? purpose = null)
    {
        var context = new DwPolicyContext
        {
            Purpose = purpose
        };

        context
            .WithSubject(DwSubjectKind.User, user)
            .WithSubject(DwSubjectKind.Role, role)
            .WithSubject(DwSubjectKind.Tenant, "acme");

        return await DwPolicy.PrepareAsync(context);
    }

    /// <summary>A filter naming a department, which <c>[DwRequireWhere]</c> demands.</summary>
    private static ConditionGroup InDepartment(string department = "Engineering") => new()
    {
        Connector = Connector.And,
        Conditions =
        [
            new Condition
            {
                Sort = 1,
                Field = "Department",
                DataType = DataType.Text,
                Operator = Operator.Equal,
                Values = [department]
            }
        ]
    };

    /// <summary>Runs a query that is expected to succeed.</summary>
    private async Task<ActionResult<PerformanceResult>> Allows(
        string name, string expectation, Func<Task<object?>> run)
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        try
        {
            object? output = await run();

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = Count(output);

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = expectation,
                Output = output,
                Success = true,
                Message = expectation
            });
        }
        catch (Exception error)
        {
            _logger.LogError(error, "Policy test {Name} threw where it should have run", name);

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = expectation,
                Success = false,
                Message = $"Expected this to be allowed. It threw: {error.Message}"
            });
        }
    }

    /// <summary>
    /// Runs a query that the policy must refuse, and fails when it is allowed.
    /// </summary>
    /// <remarks>
    /// The error code is asserted, not just the throw. Every refusal on this branch has failed open
    /// at least once during development — twenty-six times across eight phases — and an unmatched
    /// fragment resolves to <em>Allow</em>, so "something threw" is not evidence that the control
    /// under test is the one that fired.
    /// </remarks>
    private async Task<ActionResult<PerformanceResult>> Refuses(
        string name, PolicyErrorCode expected, string why, Func<Task> run)
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        try
        {
            await run();

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = why,
                Success = false,
                Message = $"FAILED OPEN. Expected {expected} and the query was allowed to run."
            });
        }
        catch (PolicyException refusal)
        {
            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;

            bool right = refusal.ErrorCode == expected;

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = why,
                Output = new { refusal.ErrorCode, refusal.Message },
                Success = right,
                Message = right
                    ? $"Refused with {expected}, as it should be. {why}"
                    : $"Refused, but with {refusal.ErrorCode} rather than the expected {expected}."
            });
        }
    }

    private static int Count(object? output) => output switch
    {
        FilterResult<Employee> filter => filter.Data?.Count ?? 0,
        System.Collections.ICollection collection => collection.Count,
        null => 0,
        _ => 1
    };

    #region The unguarded refusal

    /// <summary>
    /// An unguarded query on a type marked RequirePolicy throws instead of returning rows.
    /// </summary>
    [HttpGet("guard/unguarded-is-refused")]
    public Task<ActionResult<PerformanceResult>> TestUnguardedIsRefused() =>
        Refuses(
            "Guard - unguarded read of Employee",
            PolicyErrorCode.PolicyRequired,
            "Employee is [DwEntity(RequirePolicy = true)], so a call that never went through "
            + "ApplyPolicy is refused rather than served. Without this, forgetting the guard on one "
            + "code path returns everything.",
            () =>
            {
                _ = _context.Employees.Select(new List<string> { "Id", "Email" }).Take(1).ToList();
                return Task.CompletedTask;
            });

    #endregion

    #region Gating

    /// <summary>
    /// A field denied for every feature cannot be projected.
    /// </summary>
    [HttpGet("gating/denied-field")]
    public async Task<ActionResult<PerformanceResult>> TestDeniedField()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Gating - project a [DwDenied] field",
            "In the Convenience tier a denied field is DROPPED from the projection, not refused. "
            + "Strict throws instead. Design 2.5: the tier decides whether a blocked action fails "
            + "the request or quietly narrows it, which is why the trace is the only way to tell a "
            + "policy drop from a null value.",
            async () =>
            {
                FilterResult<dynamic> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsyncDynamic(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "WorkSchedule"],
                        Page = new PageBy { PageNumber = 1, PageSize = 3 }
                    });

                List<PolicyDecision> dropped = result.Policy?.Decisions
                    .Where(d => d.Action == PolicyAction.Dropped)
                    .ToList() ?? [];

                if (dropped.TrueForAll(d => !d.FieldPath.Contains("WorkSchedule", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        "FAILED OPEN. WorkSchedule is [DwDenied] and the trace does not record it "
                        + "as dropped.");
                }

                return new { Rows = result.Data, Dropped = dropped };
            });
    }

    /// <summary>
    /// A field restricted to Equal and In refuses a Contains sweep.
    /// </summary>
    [HttpGet("gating/operator-restricted")]
    public async Task<ActionResult<PerformanceResult>> TestOperatorRestricted()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Refuses(
            "Gating - Contains on an operator-restricted field",
            PolicyErrorCode.OperatorNotAllowed,
            "Design 7.3. Permitting WHERE on a protected field lets TotalCount count the matches "
            + "without selecting anything. [DwOperators(Allow = Equal, In)] lets a caller confirm a "
            + "code it already knows and refuses the sweep that would discover one.",
            async () =>
            {
                await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = new ConditionGroup
                        {
                            Connector = Connector.And,
                            Conditions =
                            [
                                new Condition
                                {
                                    Sort = 1, Field = "Department", DataType = DataType.Text,
                                    Operator = Operator.Equal, Values = ["Engineering"]
                                },
                                new Condition
                                {
                                    Sort = 2, Field = "Code", DataType = DataType.Text,
                                    Operator = Operator.Contains, Values = ["EMP"]
                                }
                            ]
                        }
                    });
            });
    }

    /// <summary>
    /// A masked field cannot be sorted on, because sorting ranks the real value.
    /// </summary>
    [HttpGet("gating/masked-field-is-unsortable")]
    public async Task<ActionResult<PerformanceResult>> TestMaskedFieldUnsortable()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Gating - order by a masked field",
            "Design 7.4. Ordering runs in SQL against the stored value, so paging a masked column "
            + "ranks the true order and, with range filters, converges on the values the mask hides. "
            + "Email carries [DwNoOrder], so the sort is dropped here and the rows come back in the "
            + "database's own order rather than ranked by the hidden value.",
            async () =>
            {
                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "Email"],
                        Orders = [new OrderBy { Sort = 1, Field = "Email", Direction = Direction.Ascending }],
                        Page = new PageBy { PageNumber = 1, PageSize = 5 }
                    });

                List<PolicyDecision> dropped = result.Policy?.Decisions
                    .Where(d => d.Action == PolicyAction.Dropped && d.Feature == PolicyFeature.Order)
                    .ToList() ?? [];

                if (dropped.Count == 0)
                {
                    throw new InvalidOperationException(
                        "FAILED OPEN. The sort on a masked field was not dropped.");
                }

                return new
                {
                    Rows = result.Data?.ConvertAll(e => new { e.Id, e.Email }),
                    DroppedSorts = dropped
                };
            });
    }

    #endregion

    #region Injection

    /// <summary>
    /// The forced predicate reaches the generated SQL whether the caller asked for it or not.
    /// </summary>
    [HttpGet("injection/forced-predicate")]
    public async Task<ActionResult<PerformanceResult>> TestForcedPredicate()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Injection - [DwForceWhere] reaches the SQL",
            "IsActive = true is ANDed into every guarded query. Forced predicates are collected and "
            + "ANDed rather than elected, so a lower-authority rule can narrow the scope further but "
            + "can never widen or discard it.",
            async () =>
            {
                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(
                        new Filter
                        {
                            ConditionGroup = InDepartment(),
                            Selects = ["Id", "FirstName", "IsActive"]
                        },
                        getQueryString: true);

                int inactive = await _context.Employees.CountAsync(e => !e.IsActive);

                return new
                {
                    result.TotalCount,
                    Returned = result.Data?.Count ?? 0,
                    InactiveEmployeesInTheDatabase = inactive,
                    EveryRowIsActive = result.Data?.TrueForAll(e => e.IsActive) ?? true,
                    result.QueryString,
                    Decisions = result.Policy?.Decisions
                };
            });
    }

    /// <summary>
    /// Every condition set of a segment is scoped before the sets are combined in the database.
    /// </summary>
    /// <remarks>
    /// The seed keeps one former engineer, a Senior Engineer with <c>IsActive = false</c>, who matches
    /// the sets of every operation below. Each result is compared with the same sets evaluated in
    /// plain LINQ over serving employees, so a set that reached the table unscoped fails the test by
    /// returning that row.
    /// </remarks>
    [HttpGet("injection/forced-predicate-segment")]
    public async Task<ActionResult<PerformanceResult>> TestForcedPredicateSegment()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Injection - [DwForceWhere] scopes every set of a Segment",
            "IsActive = true is ANDed into every condition set before Union, Intersect and Except "
            + "combine them in the database. The former engineer in the seed matches the sets of all "
            + "three operations, and none of the three results may contain them.",
            async () =>
            {
                var outcomes = new List<object>();

                foreach (Intersection operation in new[] { Intersection.Union, Intersection.Intersect, Intersection.Except })
                {
                    // The two sets, and the same two sets as LINQ predicates.
                    ConditionGroup first, second;
                    Func<Employee, bool> inFirst, inSecond;

                    switch (operation)
                    {
                        // The former engineer sits in the second set of the Union and the first set of
                        // the Except, so a scope missing from either position returns them.
                        case Intersection.Union:
                            first = InDepartment("Support");
                            second = InPosition("Engineering", "Senior Engineer");
                            inFirst = e => e.Department == "Support";
                            inSecond = e => e.Department == "Engineering" && e.Position == "Senior Engineer";
                            break;

                        case Intersection.Intersect:
                            first = InDepartment();
                            second = InPosition("Engineering", "Senior Engineer");
                            inFirst = e => e.Department == "Engineering";
                            inSecond = e => e.Department == "Engineering" && e.Position == "Senior Engineer";
                            break;

                        default:
                            first = InDepartment();
                            second = InPosition("Engineering", "Engineer");
                            inFirst = e => e.Department == "Engineering";
                            inSecond = e => e.Department == "Engineering" && e.Position == "Engineer";
                            break;
                    }

                    SegmentResult<Employee> result = await _context.Employees
                        .ApplyPolicy(caller)
                        .ToListAsync(new Segment
                        {
                            ConditionSets =
                            [
                                new ConditionSet { Sort = 1, ConditionGroup = first },
                                new ConditionSet { Sort = 2, Intersection = operation, ConditionGroup = second }
                            ],
                            Page = new PageBy { PageNumber = 1, PageSize = 50 }
                        });

                    List<Employee> everyone = await _context.Employees.AsNoTracking().ToListAsync();

                    bool Combined(Employee e) => operation switch
                    {
                        Intersection.Union => inFirst(e) || inSecond(e),
                        Intersection.Intersect => inFirst(e) && inSecond(e),
                        _ => inFirst(e) && !inSecond(e)
                    };

                    var expected = everyone.Where(e => e.IsActive && Combined(e)).Select(e => e.Id).ToHashSet();
                    int outOfScope = everyone.Count(e => !e.IsActive && Combined(e));
                    var returned = (result.Data ?? []).Select(e => e.Id).ToHashSet();

                    if (!returned.SetEquals(expected) || result.TotalCount != expected.Count)
                    {
                        throw new InvalidOperationException(
                            $"FAILED OPEN. {operation} returned {returned.Count} rows (TotalCount "
                            + $"{result.TotalCount}) where the scoped sets hold {expected.Count}. "
                            + $"{outOfScope} inactive employees match the unscoped sets.");
                    }

                    outcomes.Add(new
                    {
                        Operation = operation.ToString(),
                        result.TotalCount,
                        Returned = returned.Count,
                        InactiveEmployeesTheUnscopedSetsWouldAdd = outOfScope,
                        EveryRowIsActive = (result.Data ?? []).TrueForAll(e => e.IsActive)
                    });
                }

                return outcomes;
            });
    }

    /// <summary>A filter naming a department and a position within it.</summary>
    private static ConditionGroup InPosition(string department, string position)
    {
        ConditionGroup group = InDepartment(department);

        group.Conditions.Add(new Condition
        {
            Sort = 2,
            Field = "Position",
            DataType = DataType.Text,
            Operator = Operator.Equal,
            Values = [position]
        });

        return group;
    }

    /// <summary>
    /// A request that does not filter on a required field is refused.
    /// </summary>
    [HttpGet("injection/required-filter-missing")]
    public async Task<ActionResult<PerformanceResult>> TestRequiredFilterMissing()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Refuses(
            "Injection - [DwRequireWhere] with no filter supplied",
            PolicyErrorCode.RequiredFilterMissing,
            "Department carries [DwRequireWhere]. An unscoped read of every department is the query "
            + "worth refusing, and a requirement refuses it without also blocking the legitimate "
            + "scoped one.",
            async () =>
            {
                await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter { Selects = ["Id", "FirstName"] });
            });
    }

    /// <summary>
    /// A required field named only on one side of an OR does not satisfy the requirement.
    /// </summary>
    [HttpGet("injection/required-filter-in-or")]
    public async Task<ActionResult<PerformanceResult>> TestRequiredFilterInsideOr()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Refuses(
            "Injection - [DwRequireWhere] named only inside an OR",
            PolicyErrorCode.RequiredFilterMissing,
            "Department = X OR Position = Y reads every department through its second branch, so the "
            + "requirement is not met: it asks for a condition every row has to pass, one reachable "
            + "through AND alone.",
            async () =>
            {
                ConditionGroup either = InPosition("Engineering", "Senior Engineer");

                either.Connector = Connector.Or;

                await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter { ConditionGroup = either, Selects = ["Id", "FirstName"] });
            });
    }

    /// <summary>
    /// The forced predicate holds over the whole of the caller's filter, an OR inside it included.
    /// </summary>
    [HttpGet("injection/forced-predicate-with-or")]
    public async Task<ActionResult<PerformanceResult>> TestForcedPredicateWithOr()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Injection - [DwForceWhere] around a caller's OR",
            "Department = Engineering AND (Position = A OR Position = B) is scoped as "
            + "(caller's whole filter) AND IsActive = true. Were the forced predicate ANDed onto the "
            + "last branch alone, the other branch would return former employees.",
            async () =>
            {
                List<string> positions = await _context.Employees
                    .Where(e => e.Department == "Engineering")
                    .Select(e => e.Position).Distinct().OrderBy(p => p).ToListAsync();

                ConditionGroup group = InDepartment();

                group.SubConditionGroups.Add(new ConditionGroup
                {
                    Sort = 1,
                    Connector = Connector.Or,
                    Conditions = positions.Select((position, index) => new Condition
                    {
                        Sort = index + 1,
                        Field = "Position",
                        DataType = DataType.Text,
                        Operator = Operator.Equal,
                        Values = [position]
                    }).ToList()
                });

                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter { ConditionGroup = group, Selects = ["Id", "FirstName", "IsActive"] });

                int serving = await _context.Employees.CountAsync(e => e.Department == "Engineering" && e.IsActive);
                int former = await _context.Employees.CountAsync(e => e.Department == "Engineering" && !e.IsActive);
                List<Employee> rows = result.Data ?? [];

                if (former == 0)
                {
                    throw new InvalidOperationException("The seed holds no former engineer, so this proves nothing.");
                }

                if (result.TotalCount != serving || rows.Exists(e => !e.IsActive))
                {
                    throw new InvalidOperationException(
                        $"FAILED OPEN. The OR returned {result.TotalCount} rows where {serving} engineers serve; "
                        + $"{former} former engineers match the unscoped filter.");
                }

                return new
                {
                    result.TotalCount,
                    ServingEngineers = serving,
                    FormerEngineersTheUnscopedFilterWouldAdd = former,
                    EveryRowIsActive = rows.TrueForAll(e => e.IsActive)
                };
            });
    }

    /// <summary>
    /// A field addressed by its alias resolves, and comes back under the alias.
    /// </summary>
    [HttpGet("injection/alias-round-trip")]
    public async Task<ActionResult<PerformanceResult>> TestAliasRoundTrip()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Injection - [DwAlias] in and out",
            "EmployeeCode is addressed as \"Code\". The rename happens after materialization, in the "
            + "result transformer, so the caller never learns the internal name and the projection "
            + "itself is untouched.",
            async () =>
            {
                FilterResult<dynamic> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsyncDynamic(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "Code"],
                        Page = new PageBy { PageNumber = 1, PageSize = 5 }
                    });

                return result.Data;
            });
    }

    #endregion

    #region Transformation

    /// <summary>
    /// Email comes back masked, and the address it hides never leaves the database.
    /// </summary>
    [HttpGet("transform/mask-email")]
    public async Task<ActionResult<PerformanceResult>> TestMaskEmail()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Transform - MaskStrategy.Email",
            "Masking runs in memory after materialization, never in SQL. Filtering and sorting still "
            + "see the real value; what reaches the caller does not.",
            async () =>
            {
                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "FirstName", "Email"],
                        Page = new PageBy { PageNumber = 1, PageSize = 5 }
                    });

                return new
                {
                    Masked = result.Data?.ConvertAll(e => new { e.Id, e.FirstName, e.Email }),
                    Trace = result.Policy?.Decisions
                };
            });
    }

    /// <summary>
    /// A masked field one collection deep is masked too.
    /// </summary>
    [HttpGet("transform/nested-collection")]
    public async Task<ActionResult<PerformanceResult>> TestNestedCollectionMask()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Transform - masking through a collection",
            "EmergencyContacts is a list, so reaching PhoneNumber means descending into it and "
            + "transforming every element. A field one navigation deeper than the walk reaches is a "
            + "field that is quietly not protected.",
            async () =>
            {
                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "EmergencyContacts"],
                        Page = new PageBy { PageNumber = 1, PageSize = 5 }
                    });

                return result.Data?.ConvertAll(e => new { e.Id, e.EmergencyContacts });
            });
    }

    /// <summary>
    /// Salary comes back rounded, and the exact figure stays in the database.
    /// </summary>
    [HttpGet("transform/generalize-salary")]
    public async Task<ActionResult<PerformanceResult>> TestGeneralizeSalary()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Transform - GeneralizeMode.Round",
            "Generalization is the half of the type space masking cannot reach: arithmetic runs in "
            + "decimal and the result converts back to the member's own type, so a rounded decimal is "
            + "still a decimal and the property can still hold it.",
            async () =>
            {
                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "Salary"],
                        Page = new PageBy { PageNumber = 1, PageSize = 5 }
                    });

                List<Guid> ids = result.Data?.ConvertAll(e => e.Id) ?? [];

                var stored = await _context.Employees
                    .AsNoTracking()
                    .Where(e => ids.Contains(e.Id))
                    .Select(e => new { e.Id, e.Salary })
                    .ToListAsync();

                return new
                {
                    Rounded = result.Data?.ConvertAll(e => new { e.Id, e.Salary }),
                    StoredUnrounded = stored
                };
            });
    }

    #endregion

    #region k-anonymity

    /// <summary>
    /// A group smaller than the floor is refused rather than returned.
    /// </summary>
    [HttpGet("kanonymity/group-too-small")]
    public async Task<ActionResult<PerformanceResult>> TestGroupTooSmall()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "k-anonymity - aggregate over groups below MinGroupSize",
            "Design 7.2, the control a reader cannot guess from the API. SUM, MAX and MIN run in SQL "
            + "against the stored value before any transform applies, so MAX(Salary) over a "
            + "department of one returns that person's exact pay. Salary sets MinGroupSize = 5 and "
            + "grouping by employee code makes every group a singleton, so every group is SUPPRESSED "
            + "\u2014 the floor removes rows rather than refusing the query, and GroupTooSmall is "
            + "reserved for a summary that already uses the reserved size alias.",
            async () =>
            {
                SummaryResult result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Summary
                    {
                        // A summary is a queryable surface like any other, so the required filter
                        // applies here too.
                        ConditionGroup = InDepartment(),
                        GroupBy = new GroupBy
                        {
                            Fields = ["Code"],
                            AggregateBy =
                            [
                                new AggregateBy
                                {
                                    Field = "Salary", Alias = "MaxSalary", Aggregator = Aggregator.Maximum
                                }
                            ]
                        }
                    });

                int returned = result.Data?.Count ?? 0;

                int engineers = await _context.Employees
                    .CountAsync(e => e.Department == "Engineering" && e.IsActive);

                if (returned > 0)
                {
                    throw new InvalidOperationException(
                        $"FAILED OPEN. {engineers} singleton groups existed and {returned} came "
                        + "back. Each one is one person's exact salary.");
                }

                return new
                {
                    SingletonGroupsInTheData = engineers,
                    GroupsReturned = returned,
                    Trace = result.Policy?.Decisions
                };
            });
    }

    /// <summary>
    /// The same aggregate over a group at or above the floor is served.
    /// </summary>
    [HttpGet("kanonymity/group-large-enough")]
    public async Task<ActionResult<PerformanceResult>> TestGroupLargeEnough()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "k-anonymity - aggregate over a group at or above MinGroupSize",
            "The other half of the same control. AllowAggregate = true opts Salary in; MinGroupSize "
            + "= 5 bounds it. Either one alone is a hole with a lid on it.",
            async () =>
            {
                SummaryResult result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Summary
                    {
                        ConditionGroup = InDepartment(),
                        GroupBy = new GroupBy
                        {
                            Fields = ["Department"],
                            AggregateBy =
                            [
                                new AggregateBy { Alias = "Headcount", Aggregator = Aggregator.Count },
                                new AggregateBy
                                {
                                    Field = "Salary", Alias = "AvgSalary", Aggregator = Aggregator.Average
                                }
                            ]
                        }
                    });

                return new { Groups = result.Data, Trace = result.Policy?.Decisions };
            });
    }

    #endregion

    #region Cost, audit and trace

    /// <summary>
    /// A query naming more than its budget allows is refused before it runs.
    /// </summary>
    [HttpGet("cost/budget-exceeded")]
    public async Task<ActionResult<PerformanceResult>> TestCostExceeded()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Refuses(
            "Cost - a query over the budget",
            PolicyErrorCode.QueryCostExceeded,
            "Salary carries [DwCost(10)]. The budget is charged per named field, before execution, "
            + "so an expensive query is refused rather than run and then regretted.",
            async () =>
            {
                var conditions = new List<Condition>
                {
                    new()
                    {
                        Sort = 1, Field = "Department", DataType = DataType.Text,
                        Operator = Operator.Equal, Values = ["Engineering"]
                    }
                };

                // Forty-five, not two hundred: MaxConditions is 50, and exceeding it first would
                // refuse with CapExceeded and prove nothing about the cost budget. At [DwCost(10)]
                // each, forty-five Salary conditions come to 450 against the demo's MaxQueryCost of
                // 400.
                for (int i = 0; i < 45; i++)
                {
                    conditions.Add(new Condition
                    {
                        Sort = i + 2,
                        Field = "Salary",
                        DataType = DataType.Number,
                        Operator = Operator.GreaterThan,
                        Values = ["0"]
                    });
                }

                await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = new ConditionGroup
                        {
                            Connector = Connector.And,
                            Conditions = conditions
                        }
                    });
            });
    }

    /// <summary>
    /// Every use of an audited field is recorded, and drains to a sink.
    /// </summary>
    [HttpGet("audit/drain")]
    public async Task<ActionResult<PerformanceResult>> TestAudit()
    {
        DwPolicyContext caller = await CallerAsync(purpose: "support");

        return await Allows(
            "Audit - [DwAudit] records a use",
            "Salary is audited. The resolver records the event where the policy is elected, not at "
            + "each call site, which is why a new queryable surface cannot forget to audit: "
            + "Gate.PolicyFor takes the feature it resolves for and writes the entry itself.",
            async () =>
            {
                await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "Salary"],
                        Page = new PageBy { PageNumber = 1, PageSize = 3 }
                    });

                var sink = new CollectingSink();
                int drained = await DwPolicy.DrainAuditAsync(caller, sink);

                return new { Drained = drained, sink.Events };
            });
    }

    /// <summary>
    /// The trace reports what the policy did, which is the only way to see a dropped field.
    /// </summary>
    [HttpGet("trace/decisions")]
    public async Task<ActionResult<PerformanceResult>> TestTrace()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Trace - what the policy did to the query",
            "A dropped field leaves nothing behind in the data, so FilterResult.Policy is the only "
            + "way a caller can tell a policy drop from a null value.",
            async () =>
            {
                FilterResult<Employee> result = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Selects = ["Id", "FirstName", "Email", "Salary"],
                        Page = new PageBy { PageNumber = 1, PageSize = 3 }
                    });

                return new
                {
                    result.Policy?.Tier,
                    result.Policy?.DryRun,
                    Decisions = result.Policy?.Decisions
                };
            });
    }

    #endregion

    #region The blocking test

    /// <summary>
    /// A transformed read never writes the transformed value back to the database.
    /// </summary>
    /// <remarks>
    /// Design section 8.3 calls this the most important test in the suite, and it is the reason the
    /// transform pipeline detaches before it touches anything. The failure mode it guards against is
    /// silent, permanent data destruction: if a guarded read ever returned tracked entities, the
    /// masked value would be a pending modification, and the next unrelated <c>SaveChanges</c> on
    /// the same context would overwrite the real data with asterisks. No exception, no log line, and
    /// no way back without a restore.
    /// <para>
    /// Nothing else catches a regression here. The transform is correct, the read looks right, and
    /// the damage happens on a later write in a different method.
    /// </para>
    /// </remarks>
    [HttpGet("tracking/no-writeback")]
    public async Task<ActionResult<PerformanceResult>> TestNoWriteBack()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "Tracking - a transformed read cannot corrupt the database",
            "Reads transformed rows, proves every one is detached, then commits an unrelated change "
            + "on the same DbContext and re-reads the protected columns with raw SQL.",
            async () =>
            {
                // 1. A guarded read that masks Email and rounds Salary.
                FilterResult<Employee> guarded = await _context.Employees
                    .ApplyPolicy(caller)
                    .ToListAsync(new Filter
                    {
                        ConditionGroup = InDepartment(),
                        Page = new PageBy { PageNumber = 1, PageSize = 10 }
                    });

                List<Employee> rows = guarded.Data ?? [];

                if (rows.Count == 0)
                {
                    throw new InvalidOperationException(
                        "No employees in Engineering to test against; seed the database first.");
                }

                // 2. Every returned entity must be untracked. A tracked one holds the transformed
                //    value as a pending modification.
                var tracked = rows
                    .Where(e => _context.Entry(e).State != EntityState.Detached)
                    .Select(e => new { e.Id, State = _context.Entry(e).State.ToString() })
                    .ToList();

                Guid probe = rows[0].Id;

                var before = await ReadRawAsync(probe);

                // 3. An unrelated write on the SAME context. If step 2 ever regresses, this is the
                //    call that destroys the data.
                Product? product = await _context.Products.FirstOrDefaultAsync();

                if (product is not null)
                {
                    product.UpdatedAt = DateTime.UtcNow;
                    await _context.SaveChangesAsync();
                }

                // 4. Re-read the protected columns, bypassing EF entirely.
                var after = await ReadRawAsync(probe);

                bool intact = before.Email == after.Email && before.Salary == after.Salary;

                if (!intact || tracked.Count > 0)
                {
                    throw new InvalidOperationException(
                        "The no-write-back guarantee is broken. "
                        + $"Tracked entities: {tracked.Count}. "
                        + $"Email before/after: {before.Email} / {after.Email}. "
                        + $"Salary before/after: {before.Salary} / {after.Salary}.");
                }

                return new
                {
                    RowsRead = rows.Count,
                    TrackedEntities = tracked,
                    MaskedEmailReturned = rows[0].Email,
                    RoundedSalaryReturned = rows[0].Salary,
                    StoredEmailBefore = before.Email,
                    StoredEmailAfter = after.Email,
                    StoredSalaryBefore = before.Salary,
                    StoredSalaryAfter = after.Salary,
                    UnrelatedWriteCommitted = product is not null,
                    Intact = intact
                };
            });
    }

    /// <summary>Reads the protected columns straight out of the database, bypassing EF.</summary>
    private async Task<(string Email, decimal Salary)> ReadRawAsync(Guid id)
    {
        var connection = _context.Database.GetDbConnection();

        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        using var command = connection.CreateCommand();
        command.CommandText =
            """SELECT "Email", "Salary" FROM "Employees" WHERE "Id" = @id""";

        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = id;
        command.Parameters.Add(parameter);

        using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException($"Employee {id} vanished mid-test.");
        }

        return (reader.GetString(0), reader.GetDecimal(1));
    }

    #endregion

    #region 3.5.0: a row read whole, a summary with no grouping, and pages that are total

    /// <summary>The active employees as cards, projected before the guard as a read model is.</summary>
    private IQueryable<EmployeeCardRow> Cards() => _context.Employees
        .Where(e => e.IsActive)
        .Select(e => new EmployeeCardRow
        {
            Id = e.Id,
            FirstName = e.FirstName,
            LastName = e.LastName,
            Department = e.Department,
            Position = e.Position
        });

    /// <summary>The active employees as a work queue, projected the same way.</summary>
    private IQueryable<EmployeeQueueRow> Queue() => _context.Employees
        .Where(e => e.IsActive)
        .Select(e => new EmployeeQueueRow
        {
            Id = e.Id,
            FirstName = e.FirstName,
            LastName = e.LastName,
            Department = e.Department,
            Position = e.Position
        });

    /// <summary>All employees projected as directory rows (including inactive ones, so [DwForceWhere] scopes both root and joined manager sources).</summary>
    private IQueryable<EmployeeDirectoryRow> Directory() => _context.Employees
        .Select(e => new EmployeeDirectoryRow
        {
            Id = e.Id,
            FirstName = e.FirstName,
            LastName = e.LastName,
            Email = e.Email,
            Department = e.Department,
            IsActive = e.IsActive,
            Salary = e.Salary,
            ManagerId = e.ManagerId,
            RestrictedSyncKey = e.ManagerId,
            InternalNote = "confidential"
        });

    /// <summary>
    /// A caller who narrows a row type declared RefuseSelects is refused.
    /// </summary>
    [HttpGet("refuse-selects/selects-refused")]
    public async Task<ActionResult<PerformanceResult>> TestSelectsRefused()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Refuses(
            "RefuseSelects - a caller narrows a card",
            PolicyErrorCode.SelectsRefused,
            "EmployeeCardRow is [DwEntity(RefuseSelects = true)]: a card is read whole, and a narrowed one "
            + "would report an empty string for every member the caller did not name. The names are gated "
            + "first, so a denied one would still be FieldDeniedForSelect; both of these may be selected, so "
            + "the list itself is refused, in either tier.",
            async () => await Cards().ApplyPolicy(caller).ToListAsync(new Filter
            {
                Selects = ["FirstName", "Department"],
                Page = new PageBy { PageNumber = 1, PageSize = 3 }
            }));
    }

    /// <summary>
    /// The same row type read without Selects comes back whole.
    /// </summary>
    [HttpGet("refuse-selects/whole-cards")]
    public async Task<ActionResult<PerformanceResult>> TestWholeCards()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "RefuseSelects - a card read whole",
            "With no Selects the same query runs and every card comes back whole. A null or empty Selects is "
            + "never this refusal, and neither is a projection the policy synthesizes to withhold a denied member.",
            async () =>
            {
                FilterResult<EmployeeCardRow> result = await Cards().ApplyPolicy(caller).ToListAsync(new Filter
                {
                    Page = new PageBy { PageNumber = 1, PageSize = 3 }
                });

                if (result.Data.Count == 0
                    || result.Data.Exists(card => card.FirstName.Length == 0 || card.Department.Length == 0))
                {
                    throw new InvalidOperationException(
                        "Expected whole cards, and a card came back narrowed, or none came back.");
                }

                return result.Data;
            });
    }

    /// <summary>
    /// A dry run records the refusal and runs the projection as written.
    /// </summary>
    [HttpGet("refuse-selects/dry-run-traced")]
    public async Task<ActionResult<PerformanceResult>> TestSelectsRefusedInDryRun()
    {
        DwPolicyContext canary = new() { DryRun = true };

        canary
            .WithSubject(DwSubjectKind.User, "u-1001")
            .WithSubject(DwSubjectKind.Role, "Support")
            .WithSubject(DwSubjectKind.Tenant, "acme");

        DwPolicyContext caller = await DwPolicy.PrepareAsync(canary);

        return await Allows(
            "RefuseSelects - a canary caller in dry run",
            "A dry run refuses nothing and records everything: the narrowed query runs as written, and the "
            + "trace holds the Denied decision on \"*\" for Select whose reason names the attribute, which is "
            + "what an operator rolling the flag out reads before turning it on.",
            async () =>
            {
                PolicyQueryable<EmployeeCardRow> guarded = Cards().ApplyPolicy(caller);

                FilterResult<EmployeeCardRow> result = await guarded.ToListAsync(new Filter
                {
                    Selects = ["FirstName"],
                    Page = new PageBy { PageNumber = 1, PageSize = 3 }
                });

                PolicyDecision? recorded = guarded.LastTrace?.Decisions.FirstOrDefault(decision =>
                    decision.FieldPath == "*"
                    && decision.Feature == PolicyFeature.Select
                    && decision.Action == PolicyAction.Denied
                    && decision.Reason == "DwEntityAttribute(RefuseSelects = true)");

                if (recorded is null)
                {
                    throw new InvalidOperationException(
                        "The dry run ran, and its trace does not record what enforcement would have refused.");
                }

                return new { Rows = result.Data, Recorded = recorded };
            });
    }

    /// <summary>
    /// A summary with no grouping is a malformed request under a policy too.
    /// </summary>
    [HttpGet("summary/no-groupby-is-malformed")]
    public async Task<ActionResult<PerformanceResult>> TestSummaryWithoutGroupBy()
    {
        const string name = "Summary - no groupBy under a policy";
        const string why =
            "A request body that leaves out \"groupBy\" binds a Summary whose GroupBy is null. Since 3.5.0 it "
            + "is refused as a malformed request, LogicException GroupByMustHasAtLeastOneField, as an empty "
            + "grouping always was, and under a policy it is not a PolicyException. It used to leave as "
            + "ArgumentNullException, which a host answers with a five-hundred.";

        DwPolicyContext caller = await CallerAsync();
        var metrics = new PerformanceMetrics();

        try
        {
            await _context.Employees.ApplyPolicy(caller).ToListAsync(new Summary { ConditionGroup = InDepartment() });

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = why,
                Success = false,
                Message = "Expected a malformed-request refusal, and the summary ran."
            });
        }
        catch (PolicyException refusal)
        {
            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = why,
                Success = false,
                Message = $"Refused by the policy with {refusal.ErrorCode}, where a malformed request is a LogicException."
            });
        }
        catch (LogicException malformed)
        {
            bool right = malformed.Message == "GroupByMustHasAtLeastOneField";

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = why,
                Output = new { malformed.Message },
                Success = right,
                Message = right
                    ? "Refused as a malformed request, as it should be."
                    : $"Refused with '{malformed.Message}' rather than GroupByMustHasAtLeastOneField."
            });
        }
    }

    /// <summary>
    /// Paging by a field a whole team shares returns every row once, because the default breaks the ties.
    /// </summary>
    [HttpGet("tiebreak/pages-are-total")]
    public async Task<ActionResult<PerformanceResult>> TestTiebreakPagesAreTotal()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "DefaultOrderAsTiebreak - paging by a shared department",
            "EmployeeQueueRow is [DwEntity(DefaultOrder = \"LastName, Id\", DefaultOrderAsTiebreak = true)]. A "
            + "caller ordering by Department, which a whole team shares, reads ORDER BY Department, LastName, Id: "
            + "the default's fields follow the caller's, so every row comes back once across the pages.",
            async () =>
            {
                const int pageSize = 4;

                List<Guid> read = [];
                int total = 0;
                string orderBy = string.Empty;

                for (int page = 1; page == 1 || read.Count < total; page++)
                {
                    FilterResult<EmployeeQueueRow> result = await Queue().ApplyPolicy(caller).ToListAsync(
                        new Filter
                        {
                            Orders = [new OrderBy { Sort = 1, Field = "Department" }],
                            Page = new PageBy { PageNumber = page, PageSize = pageSize }
                        },
                        getQueryString: page == 1);

                    if (page == 1)
                    {
                        total = result.TotalCount;
                        orderBy = result.QueryString is { } sql
                            ? sql[sql.LastIndexOf("ORDER BY", StringComparison.Ordinal)..]
                            : string.Empty;
                    }

                    if (result.Data.Count == 0)
                    {
                        break;
                    }

                    read.AddRange(result.Data.Select(row => row.Id));
                }

                int twice = read.Count - read.Distinct().Count();
                int never = total - read.Distinct().Count();

                if (total == 0 || twice != 0 || never != 0
                    || !orderBy.Contains("\"LastName\"", StringComparison.Ordinal)
                    || !orderBy.Contains("\"Id\"", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Expected every one of {total} rows once, ordered by Department, LastName and Id. "
                        + $"{twice} came back twice and {never} never; {orderBy}");
                }

                return new { Total = total, PageSize = pageSize, Read = read.Count, OrderBy = orderBy };
            });
    }

    #endregion

    #region Dynamic Joins under Policy

    /// <summary>
    /// Guarded Left Self-Join on EmployeeDirectoryRow: scopes joined managers with [DwForceWhere],
    /// masks and renames mgr.staff_email, and withholds [DwNoSelect] InternalNote when Selects is null.
    /// </summary>
    [HttpGet("joins/self-join-masked-and-scoped")]
    public async Task<ActionResult<PerformanceResult>> TestGuardedJoinMaskedAndScoped()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Managers"] = Directory() };

        return await Allows(
            "Guarded Join - Left self-join with inner scope, masking, alias, and synthesized projection",
            "Joining EmployeeDirectoryRow with Managers applies [DwForceWhere] to the joined manager source "
            + "without turning Left Join into Inner Join, masks mgr.staff_email, and withholds InternalNote.",
            async () =>
            {
                FilterResult<dynamic> result = await Directory()
                    .ApplyPolicy(caller)
                    .ToListAsyncDynamic(
                        new Filter
                        {
                            Joins =
                            [
                                new JoinBy
                                {
                                    Sort = 1,
                                    Type = JoinType.Left,
                                    Target = "Managers",
                                    Alias = "mgr",
                                    On = [new JoinCondition { LeftField = "ManagerId", RightField = "Id" }]
                                }
                            ],
                            Orders = [new OrderBy { Sort = 1, Field = "LastName", Direction = Direction.Ascending }],
                            Page = new PageBy { PageNumber = 1, PageSize = 10 }
                        },
                        joinSources);

                return MaskedAndScoped(result);
            });
    }

    /// <summary>
    /// Checks the rows of the guarded self-join: active rows only, no [DwNoSelect] InternalNote on either side, and
    /// staff_email masked on the root and on every matched manager.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when a check fails, naming what failed open.</exception>
    private static object MaskedAndScoped(FilterResult<dynamic> result)
    {
        if (result.Data.Count == 0)
        {
            throw new InvalidOperationException("Expected active directory rows, and none came back.");
        }

        int matchedManagers = 0;
        int unmatchedManagers = 0;

        foreach (object rowObj in result.Data)
        {
            IDictionary<string, object?> row = (IDictionary<string, object?>)rowObj;

            if (row.ContainsKey("InternalNote"))
            {
                throw new InvalidOperationException("FAILED OPEN. InternalNote is [DwNoSelect] and appeared on root row.");
            }

            string rootEmail = (string)row["staff_email"]!;
            if (!rootEmail.Contains('*', StringComparison.Ordinal))
            {
                throw new InvalidOperationException("FAILED OPEN. Root staff_email was not masked.");
            }

            if (row["mgr"] is IDictionary<string, object?> mgr)
            {
                if (mgr.ContainsKey("InternalNote"))
                {
                    throw new InvalidOperationException("FAILED OPEN. Joined mgr.InternalNote is [DwNoSelect] and was projected.");
                }

                if (mgr["staff_email"] is string mgrEmail)
                {
                    matchedManagers++;
                    if (!mgrEmail.Contains('*', StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("FAILED OPEN. Joined mgr.staff_email was not masked.");
                    }
                }
                else
                {
                    unmatchedManagers++;
                }
            }
            else
            {
                unmatchedManagers++;
            }
        }

        if (matchedManagers == 0)
        {
            throw new InvalidOperationException("Expected at least one matched active manager row.");
        }

        return new { MatchedManagers = matchedManagers, UnmatchedManagers = unmatchedManagers, Sample = result.Data.Take(3) };
    }

    /// <summary>
    /// The guarded self-join written as a chain, <c>ApplyPolicy(caller).Join(...).Order(...).Page(...)</c>: the same
    /// scoping, masking and withheld fields, and the same rows as the request sent as a Filter.
    /// </summary>
    [HttpGet("joins/extension-masked-and-scoped")]
    public async Task<ActionResult<PerformanceResult>> TestGuardedJoinExtensionMaskedAndScoped()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Managers"] = Directory() };

        var managers = new JoinBy
        {
            Sort = 1,
            Type = JoinType.Left,
            Target = "Managers",
            Alias = "mgr",
            On = [new JoinCondition { LeftField = "ManagerId", RightField = "Id" }]
        };

        var byLastName = new OrderBy { Sort = 1, Field = "LastName", Direction = Direction.Ascending };
        var page = new PageBy { PageNumber = 1, PageSize = 10 };

        return await Allows(
            "Guarded Join Extension - the self-join as a chain, scoped, masked and narrowed",
            "Directory().ApplyPolicy(caller).Join(mgr).Order(LastName).Page(1, 10) reads what the same Filter reads: "
            + "the joined managers scoped by [DwForceWhere], staff_email masked on both sides, InternalNote withheld.",
            async () =>
            {
                FilterResult<dynamic> chained = await Directory()
                    .ApplyPolicy(caller)
                    .Join(managers, joinSources)
                    .Order(byLastName)
                    .Page(page)
                    .ToListAsyncDynamic(new Filter());

                FilterResult<dynamic> filtered = await Directory()
                    .ApplyPolicy(caller)
                    .ToListAsyncDynamic(
                        new Filter { Joins = [managers], Orders = [byLastName], Page = page }.Clone(),
                        joinSources);

                if (System.Text.Json.JsonSerializer.Serialize(chained.Data)
                    != System.Text.Json.JsonSerializer.Serialize(filtered.Data))
                {
                    throw new InvalidOperationException("The chain read other rows than the same request sent as a Filter.");
                }

                return MaskedAndScoped(chained);
            });
    }

    /// <summary>
    /// DwCaps.MaxJoins counts every join of a chain, however many <c>Join</c> calls it took to make them.
    /// </summary>
    [HttpGet("joins/extension-cap-counts-the-chain")]
    public async Task<ActionResult<PerformanceResult>> TestGuardedJoinExtensionCapCountsTheChain()
    {
        DwPolicyContext caller = await CallerAsync();

        // One dictionary, so every call hands over the same query for the target, as a chain requires.
        var joinSources = new Dictionary<string, IQueryable> { ["Managers"] = Directory() };

        PolicyJoinedQuery<EmployeeDirectoryRow> chain = Directory()
            .ApplyPolicy(caller)
            .Join(Manager(1), joinSources);

        for (int i = 2; i <= 6; i++)
        {
            chain = chain.Join(Manager(i), joinSources);
        }

        return await Refuses(
            "Guarded Join Extension - six Join calls past DwCaps.MaxJoins",
            PolicyErrorCode.CapExceeded,
            "Six joins made one Join call at a time exceed the default MaxJoins cap of 5, as six in one Filter do.",
            async () => await chain.ToListAsyncDynamic(new Filter { Selects = ["FirstName"] }));

        static JoinBy Manager(int i) => new()
        {
            Sort = 1,
            Type = JoinType.Left,
            Target = "Managers",
            Alias = $"m{i}",
            On = [new JoinCondition { LeftField = "ManagerId", RightField = "Id" }]
        };
    }

    /// <summary>
    /// Attempting to join using a [DwNoJoin] key is refused with FieldDeniedForJoin.
    /// </summary>
    [HttpGet("joins/restricted-join-key-refused")]
    public async Task<ActionResult<PerformanceResult>> TestRestrictedJoinKeyRefused()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Managers"] = Directory() };

        return await Refuses(
            "Guarded Join - [DwNoJoin] refuses joining on RestrictedSyncKey",
            PolicyErrorCode.FieldDeniedForJoin,
            "RestrictedSyncKey carries [DwNoJoin], so using it in On is refused with FieldDeniedForJoin.",
            async () => await Directory().ApplyPolicy(caller).ToListAsyncDynamic(
                new Filter
                {
                    Joins =
                    [
                        new JoinBy
                        {
                            Sort = 1,
                            Target = "Managers",
                            Alias = "mgr",
                            On = [new JoinCondition { LeftField = "RestrictedSyncKey", RightField = "Id" }]
                        }
                    ],
                    Selects = ["FirstName", "mgr.FirstName"]
                },
                joinSources));
    }

    /// <summary>
    /// Exceeding DwCaps.MaxJoins (default 5) is refused upfront with CapExceeded.
    /// </summary>
    [HttpGet("joins/max-joins-cap-exceeded")]
    public async Task<ActionResult<PerformanceResult>> TestMaxJoinsCapExceeded()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Managers"] = Directory() };

        List<JoinBy> sixJoins = Enumerable.Range(1, 6)
            .Select(i => new JoinBy
            {
                Sort = i,
                Type = JoinType.Left,
                Target = "Managers",
                Alias = $"m{i}",
                On = [new JoinCondition { LeftField = "ManagerId", RightField = "Id" }]
            })
            .ToList();

        return await Refuses(
            "Guarded Join - exceeding DwCaps.MaxJoins",
            PolicyErrorCode.CapExceeded,
            "Six joins exceed the default MaxJoins cap of 5 and are refused before any field path is resolved.",
            async () => await Directory().ApplyPolicy(caller).ToListAsyncDynamic(
                new Filter { Joins = sixJoins, Selects = ["FirstName"] },
                joinSources));
    }

    /// <summary>
    /// Joining on a field the caller may not read is refused, because the other side holds the same value.
    /// </summary>
    [HttpGet("joins/hidden-join-key-refused")]
    public async Task<ActionResult<PerformanceResult>> TestHiddenJoinKeyRefused()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Managers"] = Directory() };

        return await Refuses(
            "Guarded Join - a field hidden from the result is no join key",
            PolicyErrorCode.FieldDeniedForJoin,
            "InternalNote is [DwNoSelect]. A join on it would hand the same value back under the other side's column.",
            async () => await Directory().ApplyPolicy(caller).ToListAsyncDynamic(
                new Filter
                {
                    Joins =
                    [
                        new JoinBy
                        {
                            Sort = 1,
                            Target = "Managers",
                            Alias = "mgr",
                            On = [new JoinCondition { LeftField = "InternalNote", RightField = "LastName" }]
                        }
                    ],
                    Selects = ["FirstName", "mgr.LastName"]
                },
                joinSources));
    }

    /// <summary>
    /// A join whose key repeats on both sides multiplies the rows, and is refused with CapExceeded.
    /// </summary>
    [HttpGet("joins/many-to-many-refused")]
    public async Task<ActionResult<PerformanceResult>> TestManyToManyJoinRefused()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Colleagues"] = Directory() };

        return await Refuses(
            "Guarded Join - a key repeating on both sides",
            PolicyErrorCode.CapExceeded,
            "Joining the directory to itself by Department pairs everyone with everyone in it. Off unless "
            + "Caps.AllowManyToManyJoins is set.",
            async () => await Directory().ApplyPolicy(caller).ToListAsyncDynamic(
                new Filter
                {
                    Joins =
                    [
                        new JoinBy
                        {
                            Sort = 1,
                            Target = "Colleagues",
                            Alias = "peer",
                            On = [new JoinCondition { LeftField = "Department", RightField = "Department" }]
                        }
                    ],
                    Selects = ["FirstName", "peer.FirstName"]
                },
                joinSources));
    }

    /// <summary>
    /// A type declared with RefuseJoins is no join target, whatever its fields allow.
    /// </summary>
    [HttpGet("joins/closed-type-refused")]
    public async Task<ActionResult<PerformanceResult>> TestJoinToClosedTypeRefused()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Cards"] = Cards() };

        return await Refuses(
            "Guarded Join - a type closed to joins",
            PolicyErrorCode.JoinTargetDenied,
            "EmployeeCardRow is [DwEntity(RefuseJoins = true)]: a card is read on its own, and no caller may "
            + "combine one with another source.",
            async () => await Directory().ApplyPolicy(caller).ToListAsyncDynamic(
                new Filter
                {
                    Joins =
                    [
                        new JoinBy
                        {
                            Sort = 1,
                            Target = "Cards",
                            Alias = "card",
                            On = [new JoinCondition { LeftField = "Id", RightField = "Id" }]
                        }
                    ],
                    Selects = ["FirstName"]
                },
                joinSources));
    }

    /// <summary>
    /// A join repeating one person does not make a group of one large enough to report.
    /// </summary>
    [HttpGet("joins/group-floor-counts-people")]
    public async Task<ActionResult<PerformanceResult>> TestJoinedGroupFloorCountsPeople()
    {
        DwPolicyContext caller = await CallerAsync();
        var joinSources = new Dictionary<string, IQueryable> { ["Reports"] = Directory() };

        Summary Highest(string field) => new()
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Target = "Reports",
                    Alias = "report",
                    On = [new JoinCondition { LeftField = "Id", RightField = "ManagerId" }]
                }
            ],
            GroupBy = new GroupBy
            {
                Fields = [field],
                AggregateBy = [new AggregateBy { Field = "Salary", Aggregator = Aggregator.Maximum, Alias = "Highest" }]
            }
        };

        return await Allows(
            "Guarded Join - the group floor counts people, not the rows that repeat them",
            "Each manager is joined to every report, so grouping managers by Id makes groups of many rows and "
            + "one salary. None of them is reported.",
            async () =>
            {
                int repeated = await Directory()
                    .Join(Directory(), manager => (Guid?)manager.Id, report => report.ManagerId, (manager, _) => manager.Id)
                    .GroupBy(id => id)
                    .CountAsync(group => group.Count() > 1);

                if (repeated == 0)
                {
                    throw new InvalidOperationException("Expected a manager with several reports, and found none.");
                }

                SummaryResult result = await Directory().ApplyPolicy(caller).ToListAsync(Highest("Id"), joinSources);

                if (result.Data.Count != 0 || result.TotalCount != 0)
                {
                    throw new InvalidOperationException("FAILED OPEN. One manager's salary was reported as a group.");
                }

                return new { ManagersWithSeveralReports = repeated, GroupsReported = result.TotalCount };
            });
    }

    #endregion

    #region 3.8.0: a source the request names (From)

    /// <summary>All employees as manager lines, read through a join and never as a root.</summary>
    private IQueryable<EmployeeManagerRow> Managers() => _context.Employees
        .Select(e => new EmployeeManagerRow
        {
            Id = e.Id,
            FirstName = e.FirstName,
            LastName = e.LastName,
            Department = e.Department
        });

    /// <summary>The sources one endpoint offers by name, built for this request.</summary>
    private Dictionary<string, IQueryable> NamedSources() => new()
    {
        ["Directory"] = Directory(),
        ["Managers"] = Managers()
    };

    /// <summary>
    /// The posture of the From scenarios: strict, and with <paramref name="catalogue"/> one that exposes
    /// the directory alone.
    /// </summary>
    /// <remarks>
    /// Their own rather than the host's, because they demonstrate settings a host chooses:
    /// <c>RequireCatalogForFrom</c> and the tier that decides what a refusal says. Passed with the
    /// configured resolver, so the rules are the ones every other scenario here runs under.
    /// </remarks>
    private static DwPolicyOptions FromPosture(bool catalogue = false)
    {
        DwPolicyOptions options = new() { Tier = DwTier.Strict, RequireCatalogForFrom = catalogue };

        if (catalogue)
        {
            options.Entities.Expose<EmployeeDirectoryRow>("Directory");
        }

        return options;
    }

    /// <summary>The directory joined to each employee's manager line.</summary>
    private static Filter DirectoryWithManagers() => new()
    {
        From = "Directory",
        Joins =
        [
            new JoinBy
            {
                Sort = 1,
                Type = JoinType.Left,
                Target = "Managers",
                Alias = "mgr",
                On = [new JoinCondition { LeftField = "ManagerId", RightField = "Id" }]
            }
        ],
        Selects = ["FirstName", "LastName", "mgr.LastName"],
        Orders = [new OrderBy { Sort = 1, Field = "LastName", Direction = Direction.Ascending }],
        Page = new PageBy { PageNumber = 1, PageSize = 10 }
    };

    /// <summary>
    /// A source named by the request is read under its own policy, and taken as a typed handle it is the
    /// same guarded rows.
    /// </summary>
    [HttpGet("from/masked-scoped")]
    public async Task<ActionResult<PerformanceResult>> TestFromMaskedAndScoped()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "From - a named source, scoped and masked",
            "The request names \"directory\" and reads EmployeeDirectoryRow under its policy: active rows only, "
            + "staff_email masked, InternalNote withheld. From<EmployeeDirectoryRow>(\"Directory\") on the same "
            + "handle is a guarded handle over the same source, and returns the same rows.",
            async () =>
            {
                PolicySources sources = NamedSources().ApplyPolicy(caller, FromPosture(), DwPolicy.Resolver);

                Filter Page(string? from) => new()
                {
                    From = from,
                    Orders =
                    [
                        new OrderBy { Sort = 1, Field = "LastName", Direction = Direction.Ascending },
                        new OrderBy { Sort = 2, Field = "Id", Direction = Direction.Ascending }
                    ],
                    Page = new PageBy { PageNumber = 1, PageSize = 10 }
                };

                FilterResult<dynamic> named = await sources.ToListAsyncDynamic(Page("directory"));

                int active = await _context.Employees.CountAsync(e => e.IsActive);
                int all = await _context.Employees.CountAsync();

                if (active == all)
                {
                    throw new InvalidOperationException("The seed has to hold an inactive employee for the forced scope to show.");
                }

                if (named.TotalCount != active)
                {
                    throw new InvalidOperationException(
                        $"FAILED OPEN. Expected the {active} active rows of {all}, and {named.TotalCount} came back.");
                }

                foreach (object rowObj in named.Data)
                {
                    IDictionary<string, object?> row = (IDictionary<string, object?>)rowObj;

                    if (row.ContainsKey("InternalNote"))
                    {
                        throw new InvalidOperationException("FAILED OPEN. InternalNote is [DwNoSelect] and came back.");
                    }

                    if (!((string)row["staff_email"]!).Contains('*', StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("FAILED OPEN. staff_email was not masked.");
                    }
                }

                FilterResult<dynamic> typed = await sources
                    .From<EmployeeDirectoryRow>("Directory")
                    .ToListAsyncDynamic(Page(null));

                if (typed.TotalCount != named.TotalCount
                    || System.Text.Json.JsonSerializer.Serialize(typed.Data) != System.Text.Json.JsonSerializer.Serialize(named.Data))
                {
                    throw new InvalidOperationException("The typed handle returned other rows than the request by name.");
                }

                return new { Active = active, Of = all, Sample = named.Data.Take(3) };
            });
    }

    /// <summary>
    /// A type declared with RefuseFrom is no root, by any name the host lists it under.
    /// </summary>
    [HttpGet("from/refused")]
    public async Task<ActionResult<PerformanceResult>> TestFromRefused()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Refuses(
            "From - a source closed as a root",
            PolicyErrorCode.FromSourceDenied,
            "EmployeeManagerRow is [DwEntity(RefuseFrom = true)]: the directory joins to it, and no request may "
            + "read it on its own. Under the strict tier the refusal is the one a name the host never listed "
            + "gets, with \"*\" for the field and no origin, so a caller cannot tell a closed table from none.",
            async () => await NamedSources()
                .ApplyPolicy(caller, FromPosture(), DwPolicy.Resolver)
                .ToListAsyncDynamic(new Filter { From = "Managers", Page = new PageBy { PageNumber = 1, PageSize = 3 } }));
    }

    /// <summary>
    /// RequireCatalogForFrom limits the joins of a request by name to the sources the catalogue exposes.
    /// </summary>
    [HttpGet("from/catalogue-join")]
    public async Task<ActionResult<PerformanceResult>> TestFromCatalogueLimitsJoins()
    {
        DwPolicyContext caller = await CallerAsync();

        return await Allows(
            "From - the catalogue limits join targets too",
            "Managers is in the host's dictionary and not in the catalogue. Without RequireCatalogForFrom the "
            + "directory joins to it. With it the join does not find Managers and is refused with "
            + "JoinTargetDenied, exactly as a target the host never listed, while the directory still reads.",
            async () =>
            {
                FilterResult<dynamic> open = await NamedSources()
                    .ApplyPolicy(caller, FromPosture(), DwPolicy.Resolver)
                    .ToListAsyncDynamic(DirectoryWithManagers());

                if (open.TotalCount == 0)
                {
                    throw new InvalidOperationException("Expected directory rows joined to their managers, and none came back.");
                }

                PolicySources catalogued = NamedSources().ApplyPolicy(caller, FromPosture(catalogue: true), DwPolicy.Resolver);

                try
                {
                    await catalogued.ToListAsyncDynamic(DirectoryWithManagers());
                }
                catch (PolicyException refusal) when (refusal.ErrorCode == PolicyErrorCode.JoinTargetDenied)
                {
                    FilterResult<dynamic> root = await catalogued.ToListAsyncDynamic(
                        new Filter { From = "Directory", Page = new PageBy { PageNumber = 1, PageSize = 3 } });

                    if (root.TotalCount != open.TotalCount)
                    {
                        throw new InvalidOperationException("The exposed root read other rows under the catalogue.");
                    }

                    return new { JoinedWithoutTheCatalogue = open.TotalCount, RefusedWith = refusal.Code, RootStillReads = root.TotalCount };
                }

                throw new InvalidOperationException("FAILED OPEN. Managers is outside the catalogue, and the join read it.");
            });
    }

    #endregion

    /// <summary>Collects audit events in memory so an endpoint can show them.</summary>
    private sealed class CollectingSink : IDwAuditSink
    {
        public List<DwAuditEvent> Events { get; } = [];

        public ValueTask WriteAsync(DwAuditEvent auditEvent, CancellationToken ct)
        {
            Events.Add(auditEvent);
            return default;
        }
    }
}
