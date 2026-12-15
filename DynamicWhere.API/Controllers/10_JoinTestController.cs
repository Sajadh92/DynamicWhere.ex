using System.Diagnostics;
using DynamicWhere.API.Data;
using DynamicWhere.API.Models;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Source;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.API.Controllers;

/// <summary>
/// Controller for testing JSON-driven dynamic <c>JOIN</c> operations (<c>Inner</c> and <c>Left</c>)
/// across <see cref="Filter"/> (dynamic and strongly-typed) and <see cref="Summary"/>.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class JoinTestController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<JoinTestController> _logger;

    public JoinTestController(AppDbContext context, ILogger<JoinTestController> logger)
    {
        _context = context;
        _logger = logger;
    }

    private IReadOnlyDictionary<string, IQueryable> JoinSources() =>
        new Dictionary<string, IQueryable>
        {
            ["Customers"] = _context.Customers.AsNoTracking(),
            ["Orders"] = _context.Orders.AsNoTracking(),
            ["OrderItems"] = _context.OrderItems.AsNoTracking(),
            ["Products"] = _context.Products.AsNoTracking(),
            ["Categories"] = _context.Categories.AsNoTracking(),
            ["Reviews"] = _context.Reviews.AsNoTracking()
        };

    // =========================================================================
    // Live POST JSON Endpoints (Front-end / Swagger / Integration Payloads)
    // =========================================================================

    /// <summary>
    /// Executes a dynamic <see cref="Filter"/> carrying <c>joins</c> over <c>Orders</c> and returns
    /// nested dynamic objects across <c>Orders</c> and any joined sources.
    /// </summary>
    [HttpPost("orders/filter-dynamic")]
    public async Task<ActionResult<FilterResult<dynamic>>> FilterOrdersDynamic(
        [FromBody] Filter filter,
        [FromQuery] bool getQueryString = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            FilterResult<dynamic> result = await _context.Orders
                .AsNoTracking()
                .ToListAsyncDynamic(filter, JoinSources(), getQueryString, cancellationToken);
            return Ok(result);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { code = ex.Message, subject = ex.Subject });
        }
    }

    /// <summary>
    /// Executes a strongly-typed <see cref="Filter"/> carrying <c>joins</c> over <c>Orders</c> (filtering
    /// and sorting across joined sources while returning <see cref="Order"/> entities).
    /// </summary>
    [HttpPost("orders/filter-typed")]
    public async Task<ActionResult<FilterResult<Order>>> FilterOrdersTyped(
        [FromBody] Filter filter,
        [FromQuery] bool getQueryString = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            FilterResult<Order> result = await _context.Orders
                .AsNoTracking()
                .ToListAsync(filter, JoinSources(), getQueryString, cancellationToken);
            return Ok(result);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { code = ex.Message, subject = ex.Subject });
        }
    }

    /// <summary>
    /// Executes a <see cref="Summary"/> carrying <c>joins</c> over <c>Orders</c> and returns grouped
    /// aggregations across root and joined tables.
    /// </summary>
    [HttpPost("orders/summary")]
    public async Task<ActionResult<SummaryResult>> SummarizeOrders(
        [FromBody] Summary summary,
        [FromQuery] bool getQueryString = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            SummaryResult result = await _context.Orders
                .AsNoTracking()
                .ToListAsync(summary, JoinSources(), getQueryString, cancellationToken);
            return Ok(result);
        }
        catch (LogicException ex)
        {
            return BadRequest(new { code = ex.Message, subject = ex.Subject });
        }
    }

    // =========================================================================
    // Self-Verifying Scenario Endpoints
    // =========================================================================

    /// <summary>
    /// Scenario 1: Inner Join Orders -> Customers with cross-table Where, Order, Page, and dynamic Selects.
    /// </summary>
    [HttpGet("inner-join")]
    public async Task<ActionResult<PerformanceResult>> TestInnerJoin()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var filter = new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "Customers",
                    Alias = "cust",
                    On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
                }
            ],
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions =
                [
                    new Condition { Sort = 1, Field = "cust.IsActive", DataType = DataType.Boolean, Operator = Operator.Equal, Values = [true] }
                ]
            },
            Selects = ["OrderNumber", "TotalAmount", "cust.FirstName", "cust.LastName"],
            Orders = [new OrderBy { Sort = 1, Field = "TotalAmount", Direction = Direction.Descending }],
            Page = new PageBy { PageNumber = 1, PageSize = 5 }
        };

        try
        {
            FilterResult<dynamic> result = await _context.Orders
                .AsNoTracking()
                .ToListAsyncDynamic(filter, JoinSources(), getQueryString: true);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            bool ok = result.TotalCount > 0 && result.Data.Count > 0;
            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Inner Join Orders -> Customers",
                Metrics = metrics,
                Input = filter,
                Output = result,
                Success = ok,
                Message = ok
                    ? $"Inner Join returned {result.Data.Count} of {result.TotalCount} active-customer orders."
                    : "Expected matching orders from active customers."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestInnerJoin");
            return Ok(new PerformanceResult { TestName = "Dynamic Join - Inner Join", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 2: Multi-hop Left Join Products -> Categories -> Parent Categories handling unmatched nulls.
    /// </summary>
    [HttpGet("left-join-multi-hop")]
    public async Task<ActionResult<PerformanceResult>> TestMultiHopLeftJoin()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var filter = new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Categories",
                    Alias = "cat",
                    On = [new JoinCondition { LeftField = "CategoryId", RightField = "Id" }]
                },
                new JoinBy
                {
                    Sort = 2,
                    Type = JoinType.Left,
                    Target = "Categories",
                    Alias = "parentCat",
                    On = [new JoinCondition { LeftField = "cat.ParentCategoryId", RightField = "Id" }]
                }
            ],
            Selects = ["Name", "Price", "cat.Name", "parentCat.Name"],
            Orders = [new OrderBy { Sort = 1, Field = "Price", Direction = Direction.Descending }],
            Page = new PageBy { PageNumber = 1, PageSize = 10 }
        };

        try
        {
            FilterResult<dynamic> result = await _context.Products
                .AsNoTracking()
                .ToListAsyncDynamic(filter, JoinSources(), getQueryString: true);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            bool ok = result.TotalCount > 0
                && result.QueryString is not null
                && result.QueryString.Contains("LEFT JOIN", StringComparison.OrdinalIgnoreCase);

            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Multi-hop Left Join Products -> Categories -> ParentCategory",
                Metrics = metrics,
                Input = filter,
                Output = result,
                Success = ok,
                Message = ok
                    ? $"Multi-hop Left Join returned {result.Data.Count} products with SQL LEFT JOIN."
                    : "Multi-hop Left Join did not produce expected SQL or rows."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestMultiHopLeftJoin");
            return Ok(new PerformanceResult { TestName = "Dynamic Join - Multi-hop Left Join", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 3: Self-Join Reviews -> Parent Reviews via ParentReviewId == Id.
    /// </summary>
    [HttpGet("self-join")]
    public async Task<ActionResult<PerformanceResult>> TestSelfJoin()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var filter = new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Reviews",
                    Alias = "parentRev",
                    On = [new JoinCondition { LeftField = "ParentReviewId", RightField = "Id" }]
                }
            ],
            Selects = ["Title", "Rating", "parentRev.Title"],
            Page = new PageBy { PageNumber = 1, PageSize = 10 }
        };

        try
        {
            FilterResult<dynamic> result = await _context.Reviews
                .AsNoTracking()
                .ToListAsyncDynamic(filter, JoinSources(), getQueryString: true);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Self-Join Reviews -> ParentReview",
                Metrics = metrics,
                Input = filter,
                Output = result,
                Success = result.TotalCount > 0,
                Message = $"Self-Join returned {result.Data.Count} reviews."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestSelfJoin");
            return Ok(new PerformanceResult { TestName = "Dynamic Join - Self-Join", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 4: Strongly-typed ToListAsync&lt;Order&gt; filtering by joined Customer.IsActive while returning Order entities.
    /// </summary>
    [HttpGet("typed-root-filter")]
    public async Task<ActionResult<PerformanceResult>> TestTypedRootFilter()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var filter = new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "Customers",
                    Alias = "cust",
                    On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
                }
            ],
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions =
                [
                    new Condition { Sort = 1, Field = "cust.TotalSpent", DataType = DataType.Number, Operator = Operator.GreaterThanOrEqual, Values = [0] }
                ]
            },
            Selects = ["Id", "OrderNumber", "TotalAmount"],
            Orders = [new OrderBy { Sort = 1, Field = "cust.TotalSpent", Direction = Direction.Descending }],
            Page = new PageBy { PageNumber = 1, PageSize = 5 }
        };

        try
        {
            FilterResult<Order> result = await _context.Orders
                .AsNoTracking()
                .ToListAsync(filter, JoinSources(), getQueryString: true);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Strongly-Typed Order Filter across Joined Customer",
                Metrics = metrics,
                Input = filter,
                Output = result.Data.Select(o => new { o.Id, o.OrderNumber, o.TotalAmount }).ToList(),
                Success = result.TotalCount > 0,
                Message = $"Typed join filter returned {result.Data.Count} strongly-typed Order instances."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestTypedRootFilter");
            return Ok(new PerformanceResult { TestName = "Dynamic Join - Typed Root Filter", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 5: Summary grouping by joined Category.Name and aggregating Product count and price sum.
    /// </summary>
    [HttpGet("summary-across-join")]
    public async Task<ActionResult<PerformanceResult>> TestSummaryAcrossJoin()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var summary = new Summary
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Categories",
                    Alias = "cat",
                    On = [new JoinCondition { LeftField = "CategoryId", RightField = "Id" }]
                }
            ],
            GroupBy = new GroupBy
            {
                Fields = ["cat.Name"],
                AggregateBy =
                [
                    new AggregateBy { Alias = "ProductsCount", Aggregator = Aggregator.Count },
                    new AggregateBy { Field = "Price", Alias = "TotalCatalogPrice", Aggregator = Aggregator.Sumation }
                ]
            },
            Having = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions =
                [
                    new Condition { Sort = 1, Field = "ProductsCount", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = [0] }
                ]
            },
            Orders = [new OrderBy { Sort = 1, Field = "ProductsCount", Direction = Direction.Descending }]
        };

        try
        {
            SummaryResult result = await _context.Products
                .AsNoTracking()
                .ToListAsync(summary, JoinSources(), getQueryString: true);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Summary GroupBy & AggregateBy across Joined Categories",
                Metrics = metrics,
                Input = summary,
                Output = result,
                Success = result.TotalCount > 0,
                Message = $"Summary across join returned {result.TotalCount} category groups."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestSummaryAcrossJoin");
            return Ok(new PerformanceResult { TestName = "Dynamic Join - Summary Across Join", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 6: Deterministic LogicException validation refusal when an unexposed join target is requested.
    /// </summary>
    [HttpGet("validation-refusal")]
    public async Task<ActionResult<PerformanceResult>> TestValidationRefusal()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var badFilter = new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Target = "ArbitraryUnexposedTable",
                    Alias = "x",
                    On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
                }
            ]
        };

        try
        {
            await _context.Orders.AsNoTracking().ToListAsyncDynamic(badFilter, JoinSources());
            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Unexposed Target Refusal",
                Metrics = metrics,
                Input = badFilter,
                Success = false,
                Message = "Expected JoinTargetNotFound LogicException, and the query ran."
            });
        }
        catch (LogicException ex)
        {
            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            bool ok = ex.Message == "JoinTarget[ArbitraryUnexposedTable]NotFound";
            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - Unexposed Target Refusal",
                Metrics = metrics,
                Input = badFilter,
                Output = new { ex.Message },
                Success = ok,
                Message = ok
                    ? "Refused unexposed join target with JoinTarget[ArbitraryUnexposedTable]NotFound."
                    : $"Unexpected error message: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// Scenario 7: a join naming no Selects returns each root row as the same query without the join would: its own columns,
    /// and no navigation the query did not include.
    /// </summary>
    [HttpGet("default-projection")]
    public async Task<ActionResult<PerformanceResult>> TestDefaultProjection()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var filter = new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Customers",
                    Alias = "cust",
                    On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
                }
            ],
            Page = new PageBy { PageNumber = 1, PageSize = 5 }
        };

        try
        {
            FilterResult<dynamic> result = await _context.Orders
                .AsNoTracking()
                .ToListAsyncDynamic(filter, JoinSources(), getQueryString: true);

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = result.Data.Count;
            metrics.QueryGenerated = result.QueryString;

            bool loadsItems = result.QueryString!.Contains("\"OrderItems\"", StringComparison.Ordinal);

            return Ok(new PerformanceResult
            {
                TestName = "Dynamic Join - No Selects",
                Metrics = metrics,
                Input = filter,
                Output = result.Data,
                Success = result.TotalCount > 0 && !loadsItems,
                Message = loadsItems
                    ? "The join loaded OrderItems, which the query never included."
                    : $"Returned {result.Data.Count} orders with their customer and no navigation the query did not include."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestDefaultProjection");
            return Ok(new PerformanceResult { TestName = "Dynamic Join - No Selects", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Runs all dynamic join demonstration scenarios and aggregates their results.
    /// </summary>
    [HttpGet("run-all")]
    public async Task<ActionResult<AllTestsResult>> RunAll()
    {
        var sw = Stopwatch.StartNew();
        var results = new List<PerformanceResult>();

        foreach (Func<Task<ActionResult<PerformanceResult>>> test in new Func<Task<ActionResult<PerformanceResult>>>[]
        {
            TestInnerJoin,
            TestMultiHopLeftJoin,
            TestSelfJoin,
            TestTypedRootFilter,
            TestSummaryAcrossJoin,
            TestValidationRefusal,
            TestDefaultProjection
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
