using System.Diagnostics;
using DynamicWhere.API.Data;
using DynamicWhere.API.Models;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.API.Controllers;

/// <summary>
/// Demonstrates single-endpoint dynamic querying using <c>From</c> across unguarded and
/// policy-guarded <see cref="Filter"/>, <see cref="Summary"/>, and <see cref="Segment"/> requests.
/// </summary>
/// <remarks>
/// The <c>POST</c> endpoints take a request as a front end would send it. The <c>GET</c> scenarios each run
/// one request by name, compare the answer with a query written directly against the same database, and
/// report the outcome as <c>success</c>.
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class FromTestController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<FromTestController> _logger;

    public FromTestController(AppDbContext context, ILogger<FromTestController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>The sources a request may name, built for this request from its own context.</summary>
    private IReadOnlyDictionary<string, IQueryable> Sources() =>
        new Dictionary<string, IQueryable>(StringComparer.OrdinalIgnoreCase)
        {
            ["Customers"] = _context.Customers.AsNoTracking(),
            ["Orders"] = _context.Orders.AsNoTracking(),
            ["OrderItems"] = _context.OrderItems.AsNoTracking(),
            ["Products"] = _context.Products.AsNoTracking(),
            ["Categories"] = _context.Categories.AsNoTracking(),
            ["Reviews"] = _context.Reviews.AsNoTracking()
        };

    private IReadOnlyDictionary<string, IQueryable> PolicySources() =>
        new Dictionary<string, IQueryable>(StringComparer.OrdinalIgnoreCase)
        {
            ["Employee"] = _context.Employees.AsNoTracking(),
            ["Customers"] = _context.Customers.AsNoTracking(),
            ["Orders"] = _context.Orders.AsNoTracking()
        };

    /// <summary>
    /// Builds the caller of the guarded endpoint.
    /// </summary>
    /// <remarks>
    /// In code, as a host builds it from the signed-in user's claims. Nothing of it comes from the request:
    /// a tenant or a role read from the query string is one the caller chose, and a policy scoped by it
    /// scopes nothing.
    /// </remarks>
    private static async Task<DwPolicyContext> CallerAsync(CancellationToken ct) =>
        await DwPolicy.PrepareAsync(
            new DwPolicyContext()
                .WithSubject(DwSubjectKind.User, "u-1001")
                .WithSubject(DwSubjectKind.Role, "Support")
                .WithSubject(DwSubjectKind.Tenant, "acme"),
            ct);

    // =========================================================================
    // Live POST JSON Endpoints (Front-end / Swagger / Integration Payloads)
    // =========================================================================

    /// <summary>Single endpoint to filter any allowed table by setting <c>filter.from</c>.</summary>
    [HttpPost("filter")]
    public async Task<IActionResult> Filter([FromBody] Filter filter, [FromQuery] bool getQueryString = false, CancellationToken ct = default)
    {
        try
        {
            var result = await Sources().ToListAsyncDynamic(filter, getQueryString, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Single endpoint to summarize any allowed table by setting <c>summary.from</c>.</summary>
    [HttpPost("summary")]
    public async Task<IActionResult> Summary([FromBody] Summary summary, [FromQuery] bool getQueryString = false, CancellationToken ct = default)
    {
        try
        {
            var result = await Sources().ToListAsync(summary, getQueryString, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Single endpoint to segment any allowed table by setting <c>segment.from</c>.</summary>
    [HttpPost("segment")]
    public async Task<IActionResult> Segment([FromBody] Segment segment, CancellationToken ct = default)
    {
        try
        {
            var result = await Sources().ToListAsync(segment, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Single policy-guarded endpoint driven by <c>filter.from</c>, enforcing each entity's rules and posture.</summary>
    [HttpPost("policy/filter")]
    public async Task<IActionResult> PolicyFilter(
        [FromBody] Filter filter,
        [FromQuery] bool getQueryString = false,
        CancellationToken ct = default)
    {
        try
        {
            DwPolicyContext caller = await CallerAsync(ct);

            var handle = PolicySources().ApplyPolicy(caller);
            var result = await handle.ToListAsyncDynamic(filter, getQueryString, ct);
            return Ok(result);
        }
        catch (PolicyException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Code, field = ex.FieldPath });
        }
        catch (LogicException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    // =========================================================================
    // Self-Verifying Scenario Endpoints
    // =========================================================================

    /// <summary>Runs one scenario and reports what it returned, or why it failed.</summary>
    private async Task<ActionResult<PerformanceResult>> Scenario(
        string name, object? input, Func<PerformanceMetrics, Task<(bool Ok, string Message, object? Output)>> run)
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        try
        {
            (bool ok, string message, object? output) = await run(metrics);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;

            return Ok(new PerformanceResult
            {
                TestName = name,
                Metrics = metrics,
                Input = input,
                Output = output,
                Success = ok,
                Message = message
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in {Name}", name);
            return Ok(new PerformanceResult { TestName = name, Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 1: a <see cref="Filter"/> reads the table its <c>From</c> names, whatever the casing.
    /// </summary>
    [HttpGet("scenario/filter")]
    public Task<ActionResult<PerformanceResult>> TestFilterByName()
    {
        var filter = new Filter
        {
            From = "customers",
            Selects = ["Id", "FirstName"],
            Orders = [new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending }],
            Page = new PageBy { PageNumber = 1, PageSize = 5 }
        };

        return Scenario("Dynamic From - Filter by name", filter, async metrics =>
        {
            FilterResult<dynamic> result = await Sources().ToListAsyncDynamic(filter, getQueryString: true);

            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            int total = await _context.Customers.CountAsync();
            List<Guid> expected = await _context.Customers.OrderBy(c => c.Id).Take(5).Select(c => c.Id).ToListAsync();

            bool ok = total > 0
                && result.TotalCount == total
                && result.Data.Select(row => (Guid)row.Id).SequenceEqual(expected)
                && result.QueryString!.Contains("FROM \"Customers\"", StringComparison.Ordinal);

            return (ok,
                ok
                    ? $"From \"customers\" read the first {result.Data.Count} of {total} customers, the rows a direct query returns."
                    : "Expected the customers a direct query returns, in the same order.",
                result);
        });
    }

    /// <summary>
    /// Scenario 2: a <see cref="Summary"/> groups the table its <c>From</c> names.
    /// </summary>
    [HttpGet("scenario/summary")]
    public Task<ActionResult<PerformanceResult>> TestSummaryByName()
    {
        var summary = new Summary
        {
            From = "ORDERS",
            GroupBy = new GroupBy
            {
                Fields = ["Status"],
                AggregateBy = [new AggregateBy { Aggregator = Aggregator.Count, Alias = "Orders" }]
            }
        };

        return Scenario("Dynamic From - Summary by name", summary, async metrics =>
        {
            SummaryResult result = await Sources().ToListAsync(summary, getQueryString: true);

            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            int statuses = await _context.Orders.Select(o => o.Status).Distinct().CountAsync();
            int orders = await _context.Orders.CountAsync();
            int counted = result.Data.Sum(row => Convert.ToInt32((object)row.Orders));

            bool ok = statuses > 0 && result.TotalCount == statuses && counted == orders;

            return (ok,
                ok
                    ? $"From \"ORDERS\" grouped {orders} orders into {statuses} statuses."
                    : $"Expected {statuses} groups counting {orders} orders, and got {result.TotalCount} counting {counted}.",
                result);
        });
    }

    /// <summary>
    /// Scenario 3: a <see cref="Segment"/> reads the table its <c>From</c> names, as whole rows of its type.
    /// </summary>
    [HttpGet("scenario/segment")]
    public Task<ActionResult<PerformanceResult>> TestSegmentByName()
    {
        var segment = new Segment
        {
            From = "Products",
            ConditionSets =
            [
                new ConditionSet
                {
                    Sort = 1,
                    ConditionGroup = new ConditionGroup
                    {
                        Connector = Connector.And,
                        Conditions =
                        [
                            new Condition { Sort = 1, Field = "Price", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = [1000] }
                        ]
                    }
                }
            ],
            Orders = [new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending }]
        };

        return Scenario("Dynamic From - Segment by name", segment, async metrics =>
        {
            SegmentResult<dynamic> result = await Sources().ToListAsync(segment);

            metrics.RecordsReturned = result.Data.Count;

            int all = await _context.Products.CountAsync();
            List<Guid> expected = await _context.Products
                .Where(p => p.Price > 1000m)
                .OrderBy(p => p.Id)
                .Select(p => p.Id)
                .ToListAsync();

            // The condition has to leave some products out, or it proves nothing about the segment.
            bool ok = expected.Count > 0
                && expected.Count < all
                && result.TotalCount == expected.Count
                && result.Data.All(row => (object)row is Product)
                && result.Data.Select(row => ((Product)row).Id).SequenceEqual(expected);

            return (ok,
                ok
                    ? $"From \"Products\" read the {expected.Count} of {all} products priced above 1000, as Product rows."
                    : "Expected the products a direct query returns for Price > 1000.",
                result.Data.Select(row => new { ((Product)row).Id, ((Product)row).Name, ((Product)row).Price }));
        });
    }

    /// <summary>
    /// Scenario 4: the joins of a request by name resolve their targets from the same dictionary.
    /// </summary>
    [HttpGet("scenario/join")]
    public Task<ActionResult<PerformanceResult>> TestJoinByName()
    {
        var filter = new Filter
        {
            From = "Orders",
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "customers",
                    Alias = "c",
                    On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
                }
            ],
            Selects = ["OrderNumber", "c.FirstName"],
            Orders = [new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending }]
        };

        return Scenario("Dynamic From - Join by name", filter, async metrics =>
        {
            FilterResult<dynamic> result = await Sources().ToListAsyncDynamic(filter, getQueryString: true);

            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            List<string> expected = await _context.Orders
                .OrderBy(o => o.Id)
                .Select(o => o.OrderNumber + "|" + o.Customer.FirstName)
                .ToListAsync();

            bool ok = expected.Count > 0
                && result.TotalCount == expected.Count
                && result.Data.Select(row => (string)row.OrderNumber + "|" + (string)row.c.FirstName).SequenceEqual(expected)
                && result.QueryString!.Contains("LEFT JOIN \"Customers\"", StringComparison.Ordinal);

            return (ok,
                ok
                    ? $"From \"Orders\" joined to \"customers\" returned {expected.Count} orders with their customer's name."
                    : "Expected every order with the first name of its customer, as a direct query returns them.",
                result);
        });
    }

    /// <summary>
    /// Scenario 5: <c>From&lt;T&gt;</c> hands a named source back as a typed query, to compose on.
    /// </summary>
    [HttpGet("scenario/typed-source")]
    public Task<ActionResult<PerformanceResult>> TestTypedSource()
    {
        const string input = "Sources().From<Product>(\"products\").Where(IsActive = true).Order(Price desc, Id).Page(1, 2)";

        return Scenario("Dynamic From - From<T> as the start of a chain", input, async metrics =>
        {
            List<Product> page = await Sources().From<Product>("products")
                .Where(new Condition { Sort = 1, Field = "IsActive", DataType = DataType.Boolean, Operator = Operator.Equal, Values = [true] })
                .Order(
                [
                    new OrderBy { Sort = 1, Field = "Price", Direction = Direction.Descending },
                    new OrderBy { Sort = 2, Field = "Id", Direction = Direction.Ascending }
                ])
                .Page(new PageBy { PageNumber = 1, PageSize = 2 })
                .ToListAsync();

            metrics.RecordsReturned = page.Count;

            List<Guid> expected = await _context.Products
                .Where(p => p.IsActive)
                .OrderByDescending(p => p.Price)
                .ThenBy(p => p.Id)
                .Take(2)
                .Select(p => p.Id)
                .ToListAsync();

            // A name that holds rows of another type is not the source that was asked for.
            string? anotherType = null;

            try
            {
                Sources().From<Customer>("products");
            }
            catch (LogicException ex)
            {
                anotherType = ex.Message;
            }

            bool ok = expected.Count > 0
                && page.Select(p => p.Id).SequenceEqual(expected)
                && anotherType == "FromSource[products]NotFound";

            return (ok,
                ok
                    ? $"The chain returned the {page.Count} dearest active products, and the name asked for as customers was not found."
                    : $"Expected the products a direct query returns, and FromSource[products]NotFound for another type; got {anotherType ?? "a query"}.",
                page.Select(p => new { p.Id, p.Name, p.Price }));
        });
    }

    /// <summary>
    /// Scenario 6: a name the dictionary does not hold, no name at all and a name too long are each refused.
    /// </summary>
    [HttpGet("scenario/unknown-name")]
    public Task<ActionResult<PerformanceResult>> TestUnknownName()
    {
        return Scenario("Dynamic From - Refusals by name", "From = \"Employee\", no From, and a From of 257 characters", async _ =>
        {
            async Task<string> Refusal(Filter filter)
            {
                try
                {
                    await Sources().ToListAsyncDynamic(filter);
                    return "ran";
                }
                catch (LogicException ex)
                {
                    return ex.Message;
                }
            }

            // Employee is a source of the guarded endpoint and not of this one.
            string unknown = await Refusal(new Filter { From = "Employee" });
            string missing = await Refusal(new Filter());
            string tooLong = await Refusal(new Filter { From = new string('x', 257) });

            bool ok = unknown == "FromSource[Employee]NotFound"
                && missing == "FromMustHasValidSource"
                && tooLong == "FromMustHasValidSource";

            return (ok,
                ok
                    ? "An unlisted name is not found, and a request with no name, or one past 256 characters, has no valid source."
                    : $"Unexpected outcome: unknown {unknown}, missing {missing}, too long {tooLong}.",
                new { unknown, missing, tooLong });
        });
    }

    /// <summary>
    /// Runs all dynamic From demonstration scenarios and aggregates their results.
    /// </summary>
    [HttpGet("run-all")]
    public async Task<ActionResult<AllTestsResult>> RunAll()
    {
        var sw = Stopwatch.StartNew();
        var results = new List<PerformanceResult>();

        foreach (Func<Task<ActionResult<PerformanceResult>>> test in new Func<Task<ActionResult<PerformanceResult>>>[]
        {
            TestFilterByName,
            TestSummaryByName,
            TestSegmentByName,
            TestJoinByName,
            TestTypedSource,
            TestUnknownName
        })
        {
            ActionResult<PerformanceResult> action = await test();
            if (action.Result is OkObjectResult { Value: PerformanceResult perf })
            {
                results.Add(perf);
            }
        }

        return Ok(new AllTestsResult
        {
            TotalTests = results.Count,
            SuccessfulTests = results.Count(r => r.Success),
            FailedTests = results.Count(r => !r.Success),
            TotalExecutionTimeMs = sw.Elapsed.TotalMilliseconds,
            AverageTranslationTimeMs = results.Count > 0 ? results.Average(r => r.Metrics.TranslationTimeMs) : 0,
            AverageExecutionTimeMs = results.Count > 0 ? results.Average(r => r.Metrics.ExecutionTimeMs) : 0,
            AverageTotalTimeMs = results.Count > 0 ? results.Average(r => r.Metrics.TotalTimeMs) : 0,
            TotalRecordsReturned = results.Sum(r => r.Metrics.RecordsReturned),
            Results = results
        });
    }
}
