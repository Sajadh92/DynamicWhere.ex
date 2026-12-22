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
using System.Linq.Dynamic.Core;
using System.Text.Json;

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

    // =========================================================================
    // Join as an Extension of its Own (query.Join(...).Where(...)...)
    // =========================================================================

    /// <summary>
    /// Scenario 8: <c>Join(...).Where(...).Order(...).Page(...).SelectDynamic(...)</c> runs as the same request sent as a
    /// <see cref="Filter"/>: the same SQL and the same rows.
    /// </summary>
    [HttpGet("extension/chain")]
    public async Task<ActionResult<PerformanceResult>> TestExtensionChain()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var customers = new JoinBy
        {
            Sort = 1,
            Type = JoinType.Inner,
            Target = "Customers",
            Alias = "cust",
            On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
        };

        var active = new Condition { Sort = 1, Field = "cust.IsActive", DataType = DataType.Boolean, Operator = Operator.Equal, Values = [true] };
        var byTotal = new OrderBy { Sort = 1, Field = "TotalAmount", Direction = Direction.Descending };
        var page = new PageBy { PageNumber = 1, PageSize = 5 };
        List<string> fields = ["OrderNumber", "TotalAmount", "cust.FirstName", "cust.LastName"];

        var filter = new Filter
        {
            Joins = [customers],
            ConditionGroup = new ConditionGroup { Connector = Connector.And, Conditions = [active] },
            Orders = [byTotal],
            Page = page,
            Selects = fields
        };

        try
        {
            IReadOnlyDictionary<string, IQueryable> sources = JoinSources();

            IQueryable chained = _context.Orders
                .AsNoTracking()
                .Join(customers, sources)
                .Where(active)
                .Order(byTotal)
                .Page(page)
                .SelectDynamic(fields);

            // A copy, because running a request writes the names it resolved back into it.
            IQueryable filtered = _context.Orders.AsNoTracking().FilterDynamic(filter.Clone(), sources);

            string chainedSql = chained.ToQueryString();
            string filteredSql = filtered.ToQueryString();
            List<dynamic> chainedRows = await chained.ToDynamicListAsync();
            List<dynamic> filteredRows = await filtered.ToDynamicListAsync();

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = chainedRows.Count;
            metrics.QueryGenerated = chainedSql;

            bool sameSql = chainedSql == filteredSql;
            bool sameRows = JsonSerializer.Serialize(chainedRows) == JsonSerializer.Serialize(filteredRows);
            bool ok = chainedRows.Count > 0 && sameSql && sameRows;

            return Ok(new PerformanceResult
            {
                TestName = "Join Extension - Chain over Orders -> Customers",
                Metrics = metrics,
                Input = filter,
                Output = chainedRows,
                Success = ok,
                Message = ok
                    ? $"The chain returned the {chainedRows.Count} rows the Filter returns, with the same SQL."
                    : $"The chain and the Filter differ: same SQL {sameSql}, same rows {sameRows}, {chainedRows.Count} rows."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestExtensionChain");
            return Ok(new PerformanceResult { TestName = "Join Extension - Chain", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 9: two <c>Join</c> calls, a condition on an alias, and <c>SelectRoot()</c> back to a plain
    /// <see cref="IQueryable{T}"/> of <see cref="Review"/>, ended with EF Core's own <c>ToListAsync</c>.
    /// </summary>
    [HttpGet("extension/root-rows")]
    public async Task<ActionResult<PerformanceResult>> TestExtensionRootRows()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var customers = new JoinBy
        {
            Sort = 1,
            Type = JoinType.Inner,
            Target = "Customers",
            Alias = "cust",
            On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
        };

        var products = new JoinBy
        {
            Sort = 1,
            Type = JoinType.Inner,
            Target = "Products",
            Alias = "prod",
            On = [new JoinCondition { LeftField = "ProductId", RightField = "Id" }]
        };

        var active = new Condition { Sort = 1, Field = "cust.IsActive", DataType = DataType.Boolean, Operator = Operator.Equal, Values = [true] };
        var priced = new Condition { Sort = 1, Field = "prod.Price", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = [0] };
        var byId = new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending };

        try
        {
            IReadOnlyDictionary<string, IQueryable> sources = JoinSources();

            List<Review> reviews = await _context.Reviews
                .AsNoTracking()
                .Join(customers, sources)
                .Join(products, sources)
                .Where(active)
                .Where(priced)
                .Order(byId)
                .SelectRoot()
                .ToListAsync();

            // The same request as one Filter: the second join's Sort says 1, and the chain puts it after the first.
            var filter = new Filter
            {
                Joins = [customers, new JoinBy { Sort = 2, Type = products.Type, Target = products.Target, Alias = products.Alias, On = products.On }],
                ConditionGroup = new ConditionGroup { Connector = Connector.And, Conditions = [active, new Condition { Sort = 2, Field = priced.Field, DataType = priced.DataType, Operator = priced.Operator, Values = priced.Values }] },
                Orders = [byId]
            };

            FilterResult<Review> expected = await _context.Reviews.AsNoTracking().ToListAsync(filter, JoinSources());

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = reviews.Count;

            bool ok = reviews.Count > 0
                && reviews.Select(review => review.Id).SequenceEqual(expected.Data.Select(review => review.Id));

            return Ok(new PerformanceResult
            {
                TestName = "Join Extension - Two Joins and SelectRoot over Reviews",
                Metrics = metrics,
                Input = filter,
                Output = reviews.Select(review => new { review.Id, review.Title, review.Rating }).ToList(),
                Success = ok,
                Message = ok
                    ? $"SelectRoot returned the {reviews.Count} reviews of active customers on priced products, as the Filter does."
                    : $"Expected the Filter's {expected.Data.Count} reviews, and the chain returned {reviews.Count}."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestExtensionRootRows");
            return Ok(new PerformanceResult { TestName = "Join Extension - Root Rows", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 10: one joined query ended twice, as a list and as a summary, whose rows and totals agree.
    /// </summary>
    [HttpGet("extension/list-and-summary")]
    public async Task<ActionResult<PerformanceResult>> TestExtensionListAndSummary()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var customers = new JoinBy
        {
            Sort = 1,
            Type = JoinType.Inner,
            Target = "Customers",
            Alias = "cust",
            On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
        };

        try
        {
            JoinedQuery<Order> paid = _context.Orders
                .AsNoTracking()
                .Join(customers, JoinSources())
                .Where(new Condition { Sort = 1, Field = "IsPaid", DataType = DataType.Boolean, Operator = Operator.Equal, Values = [true] });

            FilterResult<dynamic> rows = await paid.ToListAsyncDynamic(new Filter { Selects = ["OrderNumber", "cust.Tier"] });

            SummaryResult totals = await paid.ToListAsync(new Summary
            {
                GroupBy = new GroupBy
                {
                    Fields = ["cust.Tier"],
                    AggregateBy = [new AggregateBy { Alias = "OrdersCount", Aggregator = Aggregator.Count }]
                }
            });

            metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;
            metrics.RecordsReturned = rows.Data.Count;

            Dictionary<string, int> counted = rows.Data
                .GroupBy(row => ((object)row.cust.Tier).ToString()!)
                .ToDictionary(group => group.Key, group => group.Count());

            Dictionary<string, int> summed = totals.Data
                .ToDictionary(group => ((object)group.custTier).ToString()!, group => (int)group.OrdersCount);

            bool ok = rows.TotalCount > 0
                && counted.Count == summed.Count
                && counted.All(pair => summed.TryGetValue(pair.Key, out int total) && total == pair.Value);

            return Ok(new PerformanceResult
            {
                TestName = "Join Extension - One Joined Query, a List and a Summary",
                Metrics = metrics,
                Input = "Paid orders joined to their customers, listed and counted per customer tier.",
                Output = new { Listed = counted, Summarized = summed },
                Success = ok,
                Message = ok
                    ? $"The list's {rows.TotalCount} rows fall into the summary's {summed.Count} tiers, count for count."
                    : "The list and the summary of the same joined query disagree."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in TestExtensionListAndSummary");
            return Ok(new PerformanceResult { TestName = "Join Extension - List and Summary", Success = false, Message = ex.Message, Metrics = metrics });
        }
    }

    /// <summary>
    /// Scenario 11: a clause after <c>Page</c>, and joins inside the request ending the chain, each refused with its code.
    /// </summary>
    [HttpGet("extension/refusals")]
    public ActionResult<PerformanceResult> TestExtensionRefusals()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();

        var customers = new JoinBy
        {
            Sort = 1,
            Type = JoinType.Inner,
            Target = "Customers",
            Alias = "cust",
            On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
        };

        JoinedQuery<Order> joined = _context.Orders.AsNoTracking().Join(customers, JoinSources());

        string? Refusal(Action run)
        {
            try
            {
                run();

                return null;
            }
            catch (LogicException ex)
            {
                return ex.Message;
            }
        }

        // On a plain query Page(...).Where(...) filters the page; a recorded chain would filter before it.
        string? afterPage = Refusal(() => joined
            .Page(new PageBy { PageNumber = 1, PageSize = 5 })
            .Where(new Condition { Sort = 1, Field = "IsPaid", DataType = DataType.Boolean, Operator = Operator.Equal, Values = [true] }));

        // The host chose the joins and their sources; a request body may not add more.
        string? joinsInFilter = Refusal(() => joined.ToListDynamic(new Filter
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 2,
                    Target = "OrderItems",
                    Alias = "item",
                    On = [new JoinCondition { LeftField = "Id", RightField = "OrderId" }]
                }
            ]
        }));

        metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;

        bool ok = afterPage == "JoinedQueryTakesNoClauseAfterPage" && joinsInFilter == "JoinedQueryTakesJoinsThroughJoin";

        return Ok(new PerformanceResult
        {
            TestName = "Join Extension - Refusals",
            Metrics = metrics,
            Input = "Where after Page; a Filter carrying Joins at the end of a joined query.",
            Output = new { AfterPage = afterPage, JoinsInFilter = joinsInFilter },
            Success = ok,
            Message = ok
                ? "Refused a clause after Page and joins brought by the request, each with its code."
                : $"Unexpected outcome: after Page {afterPage ?? "ran"}, joins in the filter {joinsInFilter ?? "ran"}."
        });
    }

    /// <summary>A query that states no row type, as a hand-written wrapper may.</summary>
    private sealed class TypelessSource : IQueryable
    {
        private readonly IQueryable _inner;

        public TypelessSource(IQueryable inner) => _inner = inner;

        public Type ElementType => null!;

        public System.Linq.Expressions.Expression Expression => _inner.Expression;

        public IQueryProvider Provider => _inner.Provider;

        public System.Collections.IEnumerator GetEnumerator() => _inner.GetEnumerator();
    }

    /// <summary>
    /// Scenario 12: what a join target the query cannot use is answered with. An unknown name is named whole up to
    /// 256 characters, cut and marked past that, with every control character escaped, and a source that states
    /// no row type is refused with the library's own error. No query reaches the database in any of them.
    /// </summary>
    [HttpGet("target-answers")]
    public async Task<ActionResult<PerformanceResult>> TestTargetAnswers()
    {
        var metrics = new PerformanceMetrics();
        var sw = Stopwatch.StartNew();
        var checks = new List<object>();
        bool allOk = true;

        Filter JoinedTo(string target) => new()
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Target = target,
                    Alias = "x",
                    On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }]
                }
            ]
        };

        async Task<string> AnswerAsync(string target, IReadOnlyDictionary<string, IQueryable> sources)
        {
            try
            {
                await _context.Orders.AsNoTracking().ToListAsyncDynamic(JoinedTo(target), sources);
                return "(the query ran)";
            }
            catch (LogicException ex)
            {
                return ex.Message;
            }
            catch (Exception ex)
            {
                return $"({ex.GetType().Name})";
            }
        }

        void Check(string name, string expected, string actual)
        {
            bool ok = expected == actual;
            allOk &= ok;
            checks.Add(new { name, ok, expectedLength = expected.Length, actualLength = actual.Length, actual = actual.Length > 120 ? actual[..120] : actual });
        }

        string atBound = new('a', 256);
        string cutMark = ((char)0x2026).ToString();
        string lineBreak = "x" + (char)13 + (char)10 + "JoinTarget[Orders]NotFound";

        Check("a name of 256 characters is named whole",
            $"JoinTarget[{atBound}]NotFound", await AnswerAsync(atBound, JoinSources()));

        Check("a longer name is cut to 256 characters and marked",
            $"JoinTarget[{atBound}{cutMark}]NotFound", await AnswerAsync(atBound + new string('Z', 50_000), JoinSources()));

        string escaped = await AnswerAsync(lineBreak, JoinSources());
        bool noBreak = !escaped.Contains((char)13) && !escaped.Contains((char)10)
            && escaped.StartsWith("JoinTarget[x", StringComparison.Ordinal) && escaped.EndsWith("]NotFound", StringComparison.Ordinal);
        allOk &= noBreak;
        checks.Add(new { name = "a line break in the name is escaped", ok = noBreak, expectedLength = 0, actualLength = escaped.Length, actual = escaped });

        var withTypeless = new Dictionary<string, IQueryable>(JoinSources())
        {
            ["Typeless"] = new TypelessSource(_context.Customers.AsNoTracking())
        };

        Check("a source that states no row type is refused with the library's error",
            "JoinSource[Typeless]ElementTypeMustBeReferenceType", await AnswerAsync("Typeless", withTypeless));

        metrics.TotalTimeMs = sw.Elapsed.TotalMilliseconds;

        return Ok(new PerformanceResult
        {
            TestName = "Dynamic Join - Answers For An Unusable Target",
            Metrics = metrics,
            Output = checks,
            Success = allOk,
            Message = allOk
                ? "Unknown targets are named bounded and escaped, and a typeless source is refused with JoinSource[..]ElementTypeMustBeReferenceType."
                : "A join target was answered differently than expected: see Output."
        });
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
            TestDefaultProjection,
            TestExtensionChain,
            TestExtensionRootRows,
            TestExtensionListAndSummary,
            () => Task.FromResult(TestExtensionRefusals()),
            TestTargetAnswers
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
