using System.Diagnostics;
using System.Text.Json;
using DynamicWhere.API.Data;
using DynamicWhere.API.Models;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Source;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.API.Controllers;

/// <summary>
/// Edge cases across every request shape, each checked against a plain LINQ query over the same database:
/// a scenario passes only when the rows the library answers with are the rows the hand-written query finds,
/// or when it refuses with the exact error it documents. A run that merely does not throw proves nothing here.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class EdgeCaseTestController : ControllerBase
{
    private readonly AppDbContext _context;

    public EdgeCaseTestController(AppDbContext context) => _context = context;

    // =========================================================================
    // Helpers
    // =========================================================================

    private sealed record Check(string Name, bool Ok, string Expected, string Actual);

    private static Condition C(string field, DataType type, Operator op, params object[] values) =>
        new() { Sort = 1, Field = field, DataType = type, Operator = op, Values = values.ToList() };

    private static ConditionGroup G(Connector connector, params Condition[] conditions)
    {
        for (int i = 0; i < conditions.Length; i++)
        {
            conditions[i].Sort = i + 1;
        }

        return new ConditionGroup { Sort = 1, Connector = connector, Conditions = conditions.ToList() };
    }

    private static ConditionGroup And(params Condition[] conditions) => G(Connector.And, conditions);

    private IReadOnlyDictionary<string, IQueryable> Sources() =>
        new Dictionary<string, IQueryable>
        {
            ["Customers"] = _context.Customers.AsNoTracking(),
            ["Orders"] = _context.Orders.AsNoTracking(),
            ["OrderItems"] = _context.OrderItems.AsNoTracking(),
            ["Products"] = _context.Products.AsNoTracking(),
            ["Categories"] = _context.Categories.AsNoTracking(),
            ["Reviews"] = _context.Reviews.AsNoTracking()
        };

    private static void Same(List<Check> checks, string name, object? expected, object? actual) =>
        checks.Add(new Check(name, Equals(expected, actual), $"{expected}", $"{actual}"));

    private static void SameSet<T>(List<Check> checks, string name, IEnumerable<T> expected, IEnumerable<T> actual)
    {
        var want = expected.OrderBy(x => x).ToList();
        var got = actual.OrderBy(x => x).ToList();

        checks.Add(new Check(name, want.SequenceEqual(got), $"{want.Count} rows", $"{got.Count} rows"));
    }

    /// <summary>The message a call is refused with, or a note that it ran or failed another way.</summary>
    private static async Task<string> RefusalAsync(Func<Task> call)
    {
        try
        {
            await call();

            return "(ran)";
        }
        catch (LogicException ex)
        {
            return ex.Message;
        }
        catch (Exception ex)
        {
            return $"({ex.GetType().Name}: {ex.Message})";
        }
    }

    private async Task<ActionResult<PerformanceResult>> ScenarioAsync(string name, Func<List<Check>, Task> body)
    {
        var sw = Stopwatch.StartNew();
        var checks = new List<Check>();

        // The demo seed is a handful of rows. Each scenario adds rows that make its question a real one
        // (NULL keys, ties, wildcard characters, every order status) inside a transaction it rolls back,
        // so the database is left as it was found.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            await SeedEdgeRowsAsync();
            await body(checks);
        }
        catch (Exception ex)
        {
            checks.Add(new Check("the scenario ran to its end", false, "no exception", $"{ex.GetType().Name}: {ex.Message}"));
        }
        finally
        {
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
        }

        bool ok = checks.Count > 0 && checks.All(check => check.Ok);

        return Ok(new PerformanceResult
        {
            TestName = name,
            Success = ok,
            Metrics = new PerformanceMetrics { TotalTimeMs = sw.Elapsed.TotalMilliseconds, RecordsReturned = checks.Count },
            Output = checks,
            Message = ok
                ? $"{checks.Count} checks agree with the LINQ baseline."
                : "Differs from the baseline: " + string.Join("; ", checks.Where(c => !c.Ok).Select(c => $"{c.Name} (expected {c.Expected}, got {c.Actual})"))
        });
    }

    private async Task SeedEdgeRowsAsync()
    {
        DateTime now = DateTime.UtcNow;
        var categories = Enumerable.Range(1, 3).Select(i => new Category
        {
            Id = Guid.NewGuid(),
            Name = $"Edge Category {i}",
            Description = i == 2 ? null : $"Edge description {i}",
            DisplayOrder = 100 + i,
            IsActive = i != 3
        }).ToList();

        string[] names =
        [
            "100% Cotton Shirt", "50% Off Bundle", "under_score case", "snake_case_kit", "back\\slash box",
            "He said \"hi\" mug", "O'Neil board", "UPPER lower Mixed", "upper LOWER mixed", "plain item"
        ];

        var products = new List<Product>();

        for (int i = 0; i < 30; i++)
        {
            products.Add(new Product
            {
                Id = Guid.NewGuid(),
                Name = $"{names[i % names.Length]} {i:00}",
                Description = i % 4 == 0 ? null : $"Edge product {i}",
                Price = 10m + (i % 7) * 12.5m,
                Rating = 1 + (i % 5),
                StockQuantity = (i % 9) * 3,
                IsActive = i % 3 != 0,
                CreatedAt = now.AddDays(-i),
                UpdatedAt = i % 5 == 0 ? null : now.AddDays(-i).AddHours(3),
                ManufactureDate = i % 6 == 0 ? null : new DateOnly(2023, 1 + (i % 12), 1 + (i % 20)),
                CategoryId = i % 5 == 1 ? null : categories[i % categories.Count].Id
            });
        }

        var customers = Enumerable.Range(1, 6).Select(i => new Customer
        {
            Id = Guid.NewGuid(),
            FirstName = $"Edge{i}",
            LastName = "Customer",
            Username = $"edge-customer-{i}-{Guid.NewGuid():N}",
            DateOfBirth = now.AddYears(-20 - i),
            RegisteredAt = now.AddDays(-30 * i),
            LastLoginAt = i % 2 == 0 ? null : now.AddDays(-i),
            IsActive = i % 2 == 1,
            ContactInfo = new ContactInfo { Email = $"edge{i}@example.com", PhoneNumber = $"+1000000000{i}" },
            Tier = (CustomerTier)(i % 3)
        }).ToList();

        var orders = new List<Order>();
        var items = new List<OrderItem>();
        OrderStatus[] statuses = Enum.GetValues<OrderStatus>();

        for (int i = 0; i < 24; i++)
        {
            // Customer 6 places no order, and the statuses are spread unevenly so that Having has groups to drop.
            var order = new Order
            {
                Id = Guid.NewGuid(),
                OrderNumber = $"EDGE-{i:000}-{Guid.NewGuid():N}"[..20],
                OrderDate = now.AddDays(-i),
                ShippedDate = i % 3 == 0 ? null : now.Date.AddDays(-(i % 4)).AddHours(1 + i % 20),
                Status = statuses[(i * i) % statuses.Length],
                SubTotal = 20m * (i + 1),
                TotalAmount = 22m * (i + 1),
                PaymentMethod = (PaymentMethod)(i % 6),
                IsPaid = i % 2 == 0,
                CustomerId = customers[i % 5].Id
            };

            orders.Add(order);

            // Every fourth order has no item, the rest one to three of rising quantity.
            for (int j = 0; j < i % 4; j++)
            {
                items.Add(new OrderItem
                {
                    Id = Guid.NewGuid(),
                    Quantity = 1 + (i + j) % 6,
                    UnitPrice = 5m + j,
                    TotalPrice = (5m + j) * (1 + (i + j) % 6),
                    OrderId = order.Id,
                    ProductId = products[(i + j) % products.Count].Id
                });
            }
        }

        var reviews = Enumerable.Range(0, 12).Select(i => new Review
        {
            Id = Guid.NewGuid(),
            Title = $"Edge review {i}",
            Content = "Edge",
            Rating = 1 + i % 5,
            CreatedAt = now.AddDays(-i),
            CustomerId = customers[i % customers.Count].Id,
            ProductId = products[i % 4].Id
        }).ToList();

        _context.Categories.AddRange(categories);
        _context.Products.AddRange(products);
        _context.Customers.AddRange(customers);
        _context.Orders.AddRange(orders);
        _context.OrderItems.AddRange(items);
        _context.Reviews.AddRange(reviews);

        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private static long Number(JsonElement row, string name)
    {
        foreach (JsonProperty property in row.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.GetInt64();
            }
        }

        throw new InvalidOperationException($"The row has no '{name}': {row.GetRawText()}");
    }

    private static List<JsonElement> Rows(IEnumerable<dynamic> data) =>
        data.Select(row => JsonSerializer.SerializeToElement((object)row)).ToList();

    // =========================================================================
    // Where
    // =========================================================================

    /// <summary>
    /// A negated comparison on a nullable column never answers the rows whose value is NULL: every operator
    /// but IsNull and IsNotNull asks for a value first. A client that wants those rows adds IsNull with Or.
    /// </summary>
    [HttpGet("where/negation-null")]
    public Task<ActionResult<PerformanceResult>> TestNegationNull() => ScenarioAsync("Where - Negation On A Nullable Column", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        Guid some = (await products.Where(p => p.CategoryId != null).Select(p => p.CategoryId).FirstAsync())!.Value;
        var nulls = await products.Where(p => p.CategoryId == null).Select(p => p.Id).ToListAsync();

        Same(checks, "the column has NULL rows to speak of", true, nulls.Count > 0);

        var notEqual = await products.Where(And(C("CategoryId", DataType.Guid, Operator.NotEqual, some.ToString()))).Select(p => p.Id).ToListAsync();

        SameSet(checks, "NotEqual answers the rows with another value",
            await products.Where(p => p.CategoryId != null && p.CategoryId != some).Select(p => p.Id).ToListAsync(), notEqual);
        Same(checks, "and none of the NULL rows", false, notEqual.Intersect(nulls).Any());

        var notIn = await products.Where(And(C("CategoryId", DataType.Guid, Operator.NotIn, some.ToString()))).Select(p => p.Id).ToListAsync();

        SameSet(checks, "NotIn answers the same rows", notEqual, notIn);

        ConditionGroup orNull = G(Connector.Or,
            C("CategoryId", DataType.Guid, Operator.NotEqual, some.ToString()),
            C("CategoryId", DataType.Guid, Operator.IsNull));

        SameSet(checks, "NotEqual Or IsNull is every row but the equal ones",
            await products.Where(p => p.CategoryId != some).Select(p => p.Id).ToListAsync(),
            await products.Where(orNull).Select(p => p.Id).ToListAsync());

        SameSet(checks, "IsNull and IsNotNull split the table",
            await products.Select(p => p.Id).ToListAsync(),
            (await products.Where(And(C("CategoryId", DataType.Guid, Operator.IsNull))).Select(p => p.Id).ToListAsync())
                .Concat(await products.Where(And(C("CategoryId", DataType.Guid, Operator.IsNotNull))).Select(p => p.Id).ToListAsync()));
    });

    /// <summary>A condition through two collections is "any order has any item", once per customer.</summary>
    [HttpGet("where/collection-any")]
    public Task<ActionResult<PerformanceResult>> TestCollectionAny() => ScenarioAsync("Where - Through Two Collections", async checks =>
    {
        var customers = _context.Customers.AsNoTracking();

        foreach (int quantity in new[] { 0, 2, 4, 1000 })
        {
            SameSet(checks, $"Orders.OrderItems.Quantity > {quantity}",
                await customers.Where(c => c.Orders.Any(o => o.OrderItems.Any(i => i.Quantity > quantity))).Select(c => c.Id).ToListAsync(),
                await customers.Where(And(C("Orders.OrderItems.Quantity", DataType.Number, Operator.GreaterThan, quantity.ToString()))).Select(c => c.Id).ToListAsync());
        }
    });

    /// <summary>The LIKE wildcards and a quote in a text value are plain characters, never a pattern or code.</summary>
    [HttpGet("where/text-literal")]
    public Task<ActionResult<PerformanceResult>> TestTextLiteral() => ScenarioAsync("Where - Wildcards And Quotes Are Literal", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var names = await products.Select(p => new { p.Id, p.Name }).ToListAsync();

        foreach (string text in new[] { "%", "_", "\\", "x\" || true || \"", "' OR '1'='1" })
        {
            foreach (Operator op in new[] { Operator.Contains, Operator.IContains, Operator.StartsWith, Operator.IEndsWith })
            {
                Func<string, bool> match = op switch
                {
                    Operator.Contains => name => name.Contains(text, StringComparison.Ordinal),
                    Operator.IContains => name => name.Contains(text, StringComparison.OrdinalIgnoreCase),
                    Operator.StartsWith => name => name.StartsWith(text, StringComparison.Ordinal),
                    _ => name => name.EndsWith(text, StringComparison.OrdinalIgnoreCase)
                };

                SameSet(checks, $"Name {op} [{text}]",
                    names.Where(n => match(n.Name)).Select(n => n.Id),
                    await products.Where(And(C("Name", DataType.Text, op, text))).Select(p => p.Id).ToListAsync());
            }
        }
    });

    /// <summary>Between is inclusive at both ends, and a range written backwards holds nothing.</summary>
    [HttpGet("where/between-bounds")]
    public Task<ActionResult<PerformanceResult>> TestBetweenBounds() => ScenarioAsync("Where - Between Bounds", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var prices = await products.Select(p => p.Price).OrderBy(p => p).ToListAsync();
        decimal low = prices[prices.Count / 4];
        decimal high = prices[prices.Count * 3 / 4];
        string Text(decimal value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        SameSet(checks, "Between [low, high] keeps both ends",
            await products.Where(p => p.Price >= low && p.Price <= high).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("Price", DataType.Number, Operator.Between, Text(low), Text(high)))).Select(p => p.Id).ToListAsync());

        SameSet(checks, "Between [p, p] is the rows at p",
            await products.Where(p => p.Price == low).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("Price", DataType.Number, Operator.Between, Text(low), Text(low)))).Select(p => p.Id).ToListAsync());

        SameSet(checks, "NotBetween [low, high] is the rest",
            await products.Where(p => p.Price < low || p.Price > high).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("Price", DataType.Number, Operator.NotBetween, Text(low), Text(high)))).Select(p => p.Id).ToListAsync());

        if (low < high)
        {
            SameSet(checks, "Between [high, low] holds nothing",
                await products.Where(p => p.Price >= high && p.Price <= low).Select(p => p.Id).ToListAsync(),
                await products.Where(And(C("Price", DataType.Number, Operator.Between, Text(high), Text(low)))).Select(p => p.Id).ToListAsync());
        }
    });

    /// <summary>A Date condition on a DateOnly column finds that day's rows, and IsNull the rows with none.</summary>
    [HttpGet("where/date-columns")]
    public Task<ActionResult<PerformanceResult>> TestDateColumns() => ScenarioAsync("Where - Date On A DateOnly Column", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        DateOnly made = (await products.Where(p => p.ManufactureDate != null).Select(p => p.ManufactureDate).FirstAsync())!.Value;
        string madeText = made.ToString("yyyy-MM-dd");

        SameSet(checks, "ManufactureDate Equal",
            await products.Where(p => p.ManufactureDate == made).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("ManufactureDate", DataType.Date, Operator.Equal, madeText))).Select(p => p.Id).ToListAsync());

        SameSet(checks, "ManufactureDate GreaterThan",
            await products.Where(p => p.ManufactureDate > made).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("ManufactureDate", DataType.Date, Operator.GreaterThan, madeText))).Select(p => p.Id).ToListAsync());

        SameSet(checks, "ManufactureDate IsNull",
            await products.Where(p => p.ManufactureDate == null).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("ManufactureDate", DataType.Date, Operator.IsNull))).Select(p => p.Id).ToListAsync());

        var orders = _context.Orders.AsNoTracking();

        SameSet(checks, "ShippedDate IsNull",
            await orders.Where(o => o.ShippedDate == null).Select(o => o.Id).ToListAsync(),
            await orders.Where(And(C("ShippedDate", DataType.DateTime, Operator.IsNull))).Select(o => o.Id).ToListAsync());
    });

    /// <summary>
    /// Date and DateTime conditions on a <see cref="DateTime"/> member: that whole day's rows, and never the NULL ones.
    /// </summary>
    /// <remarks>
    /// This demo sets <c>Npgsql.EnableLegacyTimestampBehavior</c>, under which a <see cref="DateTime"/> is a
    /// <c>timestamp without time zone</c> and a condition compares wall-clock time. Without that switch Npgsql
    /// maps a <see cref="DateTime"/> to <c>timestamp with time zone</c> and takes only a UTC value: such a
    /// deployment declares <c>DwDates.Configure(o => o.UtcDateTime = true)</c>, or the query fails in the
    /// provider. That setting is process-wide, so the continuous-integration run, whose host sets neither,
    /// leaves this one scenario out; <c>UtcDateTimeTests</c> covers the declared case on a real PostgreSQL.
    /// </remarks>
    [HttpGet("where/datetime-member")]
    public Task<ActionResult<PerformanceResult>> TestDateTimeMember() => ScenarioAsync("Where - Date And DateTime On A DateTime Member", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var orders = _context.Orders.AsNoTracking();
        DateTime shipped = (await orders.Where(o => o.ShippedDate != null).Select(o => o.ShippedDate).FirstAsync())!.Value;
        DateTime day = shipped.Date;
        DateTime next = day.AddDays(1);

        SameSet(checks, "ShippedDate (nullable) Date Equal is that whole day",
            await orders.Where(o => o.ShippedDate >= day && o.ShippedDate < next).Select(o => o.Id).ToListAsync(),
            await orders.Where(And(C("ShippedDate", DataType.Date, Operator.Equal, day.ToString("yyyy-MM-dd")))).Select(o => o.Id).ToListAsync());


        var updated = await products.Where(And(C("UpdatedAt", DataType.DateTime, Operator.LessThan, "2999-01-01"))).Select(p => p.Id).ToListAsync();

        SameSet(checks, "a comparison on a nullable timestamp skips its NULL rows",
            await products.Where(p => p.UpdatedAt != null && p.UpdatedAt < new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc)).Select(p => p.Id).ToListAsync(), updated);
    });

    /// <summary>IsNull on a column that cannot be NULL finds nothing, and IsNotNull finds every row.</summary>
    [HttpGet("where/isnull-non-nullable")]
    public Task<ActionResult<PerformanceResult>> TestIsNullNonNullable() => ScenarioAsync("Where - IsNull On A Required Column", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        int all = await products.CountAsync();

        Same(checks, "CreatedAt IsNull", 0, await products.Where(And(C("CreatedAt", DataType.DateTime, Operator.IsNull))).CountAsync());
        Same(checks, "CreatedAt IsNotNull", all, await products.Where(And(C("CreatedAt", DataType.DateTime, Operator.IsNotNull))).CountAsync());
        Same(checks, "Price IsNull", 0, await products.Where(And(C("Price", DataType.Number, Operator.IsNull))).CountAsync());
        Same(checks, "IsActive IsNotNull", all, await products.Where(And(C("IsActive", DataType.Boolean, Operator.IsNotNull))).CountAsync());
    });

    /// <summary>A Guid is the same value in every spelling, and In takes a list of them.</summary>
    [HttpGet("where/guid-spellings")]
    public Task<ActionResult<PerformanceResult>> TestGuidSpellings() => ScenarioAsync("Where - Guid Spellings And In", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var ids = await products.Where(p => p.CategoryId != null).Select(p => p.CategoryId!.Value).Distinct().Take(2).ToListAsync();
        Guid first = ids[0];
        var expected = await products.Where(p => p.CategoryId == first).Select(p => p.Id).ToListAsync();

        foreach (string spelling in new[] { first.ToString("D"), first.ToString("N"), first.ToString("D").ToUpperInvariant(), first.ToString("B") })
        {
            SameSet(checks, $"CategoryId Equal {spelling.Length} chars {(spelling == spelling.ToUpperInvariant() ? "upper" : "lower")}",
                expected,
                await products.Where(And(C("CategoryId", DataType.Guid, Operator.Equal, spelling))).Select(p => p.Id).ToListAsync());
        }

        SameSet(checks, "CategoryId In two ids",
            await products.Where(p => p.CategoryId != null && ids.Contains(p.CategoryId.Value)).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("CategoryId", DataType.Guid, Operator.In, ids.Select(id => (object)id.ToString()).ToArray()))).Select(p => p.Id).ToListAsync());

        SameSet(checks, "CategoryId NotEqual (never the NULL rows)",
            await products.Where(p => p.CategoryId != null && p.CategoryId != first).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("CategoryId", DataType.Guid, Operator.NotEqual, first.ToString()))).Select(p => p.Id).ToListAsync());
    });

    /// <summary>An enum value is found by its name in any case and by its number.</summary>
    [HttpGet("where/enum-spellings")]
    public Task<ActionResult<PerformanceResult>> TestEnumSpellings() => ScenarioAsync("Where - Enum Spellings", async checks =>
    {
        var orders = _context.Orders.AsNoTracking();
        OrderStatus status = await orders.Select(o => o.Status).FirstAsync();
        var expected = await orders.Where(o => o.Status == status).Select(o => o.Id).ToListAsync();

        foreach (string spelling in new[] { status.ToString(), status.ToString().ToLowerInvariant(), status.ToString().ToUpperInvariant(), ((int)status).ToString() })
        {
            SameSet(checks, $"Status Equal [{spelling}]",
                expected,
                await orders.Where(And(C("Status", DataType.Enum, Operator.Equal, spelling))).Select(o => o.Id).ToListAsync());
        }

        var two = await orders.Select(o => o.Status).Distinct().Take(2).ToListAsync();

        SameSet(checks, "Status NotIn two names",
            await orders.Where(o => !two.Contains(o.Status)).Select(o => o.Id).ToListAsync(),
            await orders.Where(And(C("Status", DataType.Enum, Operator.NotIn, two.Select(s => (object)s.ToString()).ToArray()))).Select(o => o.Id).ToListAsync());
    });

    /// <summary>In with one value is Equal, and In with a long list is every listed value.</summary>
    [HttpGet("where/in-lists")]
    public Task<ActionResult<PerformanceResult>> TestInLists() => ScenarioAsync("Where - In With One And With Many Values", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var stock = await products.Select(p => p.StockQuantity).Distinct().OrderBy(s => s).ToListAsync();
        var many = stock.Take(50).Concat(Enumerable.Range(1_000_000, 50)).ToList();
        int one = stock[0];

        SameSet(checks, "In [one value] is Equal",
            await products.Where(And(C("StockQuantity", DataType.Number, Operator.Equal, one.ToString()))).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("StockQuantity", DataType.Number, Operator.In, one.ToString()))).Select(p => p.Id).ToListAsync());

        SameSet(checks, $"In [{many.Count} values]",
            await products.Where(p => many.Contains(p.StockQuantity)).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("StockQuantity", DataType.Number, Operator.In, many.Select(v => (object)v.ToString()).ToArray()))).Select(p => p.Id).ToListAsync());

        SameSet(checks, $"NotIn [{many.Count} values]",
            await products.Where(p => !many.Contains(p.StockQuantity)).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("StockQuantity", DataType.Number, Operator.NotIn, many.Select(v => (object)v.ToString()).ToArray()))).Select(p => p.Id).ToListAsync());

        var names = await products.Select(p => p.Name).Take(3).ToListAsync();
        var shouted = names.Select(n => n.ToUpperInvariant()).ToList();

        SameSet(checks, "IIn ignores case",
            await products.Where(p => names.Contains(p.Name)).Select(p => p.Id).ToListAsync(),
            await products.Where(And(C("Name", DataType.Text, Operator.IIn, shouted.Select(n => (object)n).ToArray()))).Select(p => p.Id).ToListAsync());
    });

    /// <summary>AND binds inside its own group: A AND (B OR C) is not (A AND B) OR C.</summary>
    [HttpGet("where/nested-groups")]
    public Task<ActionResult<PerformanceResult>> TestNestedGroups() => ScenarioAsync("Where - Mixed AND And OR Groups", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var prices = await products.Select(p => p.Price).OrderBy(p => p).ToListAsync();
        decimal cheap = prices[prices.Count / 3];
        decimal dear = prices[prices.Count * 2 / 3];
        string Text(decimal value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        ConditionGroup either = G(Connector.Or,
            C("Price", DataType.Number, Operator.LessThan, Text(cheap)),
            C("Price", DataType.Number, Operator.GreaterThan, Text(dear)));
        either.Sort = 1;

        ConditionGroup activeAndEither = And(C("IsActive", DataType.Boolean, Operator.Equal, "true"));
        activeAndEither.SubConditionGroups.Add(either);

        SameSet(checks, "IsActive AND (cheap OR dear)",
            await products.Where(p => p.IsActive && (p.Price < cheap || p.Price > dear)).Select(p => p.Id).ToListAsync(),
            await products.Where(activeAndEither).Select(p => p.Id).ToListAsync());

        ConditionGroup both = And(
            C("IsActive", DataType.Boolean, Operator.Equal, "true"),
            C("Price", DataType.Number, Operator.LessThan, Text(cheap)));
        both.Sort = 1;

        ConditionGroup dearOrBoth = G(Connector.Or, C("Price", DataType.Number, Operator.GreaterThan, Text(dear)));
        dearOrBoth.SubConditionGroups.Add(both);

        SameSet(checks, "dear OR (IsActive AND cheap)",
            await products.Where(p => p.Price > dear || (p.IsActive && p.Price < cheap)).Select(p => p.Id).ToListAsync(),
            await products.Where(dearOrBoth).Select(p => p.Id).ToListAsync());
    });

    // =========================================================================
    // Order, Page, Filter
    // =========================================================================

    /// <summary>Ordering by a navigation that may be missing keeps every row, in the order the database gives.</summary>
    [HttpGet("order/null-navigation")]
    public Task<ActionResult<PerformanceResult>> TestOrderNullNavigation() => ScenarioAsync("Order - By A Navigation That May Be Missing", async checks =>
    {
        var products = _context.Products.AsNoTracking();

        var ascending = await products
            .Order(new List<OrderBy> { new() { Sort = 1, Field = "Category.Name", Direction = Direction.Ascending }, new() { Sort = 2, Field = "Id", Direction = Direction.Ascending } })
            .Select(p => p.Id).ToListAsync();

        Same(checks, "ascending is the LINQ order, no row lost", true,
            (await products.OrderBy(p => p.Category!.Name).ThenBy(p => p.Id).Select(p => p.Id).ToListAsync()).SequenceEqual(ascending));

        var descending = await products
            .Order(new List<OrderBy> { new() { Sort = 1, Field = "Category.Name", Direction = Direction.Descending }, new() { Sort = 2, Field = "Id", Direction = Direction.Descending } })
            .Select(p => p.Id).ToListAsync();

        Same(checks, "descending is the LINQ order, no row lost", true,
            (await products.OrderByDescending(p => p.Category!.Name).ThenByDescending(p => p.Id).Select(p => p.Id).ToListAsync()).SequenceEqual(descending));

        Same(checks, "the two orders mirror each other", true, ascending.AsEnumerable().Reverse().SequenceEqual(descending));
    });

    /// <summary>A page past the last one is empty and still counts the whole filtered set; page 0 and size 0 are refused.</summary>
    [HttpGet("page/bounds")]
    public Task<ActionResult<PerformanceResult>> TestPageBounds() => ScenarioAsync("Page - Past The End, Zero And Negative", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        ConditionGroup Active() => And(C("IsActive", DataType.Boolean, Operator.Equal, "true"));
        int active = await products.CountAsync(p => p.IsActive);

        Filter Paged(int number, int size) => new()
        {
            ConditionGroup = Active(),
            Orders = [new OrderBy { Sort = 1, Field = "Id" }],
            Page = new PageBy { PageNumber = number, PageSize = size }
        };

        var past = await products.ToListAsync(Paged(9999, 10));

        Same(checks, "a page past the end is empty", 0, past.Data.Count);
        Same(checks, "and still counts the filtered rows", active, past.TotalCount);
        Same(checks, "with the page count of the real set", (int)Math.Ceiling(active / 10d), past.PageCount);

        var farthest = await products.ToListAsync(Paged(int.MaxValue, 1000));

        Same(checks, "the largest page number is empty, not an error", 0, farthest.Data.Count);
        Same(checks, "and counts the same", active, farthest.TotalCount);

        var last = await products.ToListAsync(Paged((int)Math.Ceiling(active / 7d), 7));

        Same(checks, "the last page holds the remainder", active % 7 == 0 ? 7 : active % 7, last.Data.Count);

        Same(checks, "page 0 is refused", "PageNumberMustBeGreaterThanZero", await RefusalAsync(() => products.ToListAsync(Paged(0, 10))));
        Same(checks, "a negative page is refused", "PageNumberMustBeGreaterThanZero", await RefusalAsync(() => products.ToListAsync(Paged(-1, 10))));
        Same(checks, "size 0 is refused", "PageSizeMustBeGreaterThanZero", await RefusalAsync(() => products.ToListAsync(Paged(1, 0))));
        Same(checks, "a negative size is refused", "PageSizeMustBeGreaterThanZero", await RefusalAsync(() => products.ToListAsync(Paged(1, -5))));
    });

    /// <summary>Pages by a field many rows share, with a unique tiebreak, cover every row once.</summary>
    [HttpGet("page/no-row-twice")]
    public Task<ActionResult<PerformanceResult>> TestPagesCoverEveryRowOnce() => ScenarioAsync("Page - Every Row Once Across Pages", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        int all = await products.CountAsync();
        var seen = new List<Guid>();

        for (int number = 1; number <= (int)Math.Ceiling(all / 7d); number++)
        {
            var page = await products.ToListAsync(new Filter
            {
                Orders = [new OrderBy { Sort = 1, Field = "IsActive" }, new OrderBy { Sort = 2, Field = "Id" }],
                Page = new PageBy { PageNumber = number, PageSize = 7 }
            });

            seen.AddRange(page.Data.Select(p => p.Id));
        }

        Same(checks, "every row is on some page", all, seen.Count);
        Same(checks, "and on one page only", all, seen.Distinct().Count());
    });

    // =========================================================================
    // Group, Summary
    // =========================================================================

    /// <summary>Grouping by a navigation that may be missing keeps the rows without one: the counts add up to the table.</summary>
    [HttpGet("summary/null-key")]
    public Task<ActionResult<PerformanceResult>> TestSummaryNullKey() => ScenarioAsync("Summary - A Group Key That May Be NULL", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        int all = await products.CountAsync();
        int groups = await products.Select(p => p.CategoryId).Distinct().CountAsync();

        var byCategory = await products.ToListAsync(new Summary
        {
            GroupBy = new GroupBy
            {
                Fields = ["CategoryId"],
                AggregateBy = [new AggregateBy { Field = "Id", Alias = "Rows", Aggregator = Aggregator.Count }]
            }
        });

        var rows = Rows(byCategory.Data);

        Same(checks, "one group per key, the NULL key included", groups, rows.Count);
        Same(checks, "the counts add up to every row", (long)all, rows.Sum(row => Number(row, "Rows")));
        Same(checks, "TotalCount is the number of groups", groups, byCategory.TotalCount);
    });

    /// <summary>Having keeps groups by their aggregate, and a page past the end is empty and still counts them.</summary>
    [HttpGet("summary/having-and-page")]
    public Task<ActionResult<PerformanceResult>> TestSummaryHavingAndPage() => ScenarioAsync("Summary - Having, Then A Page Past The End", async checks =>
    {
        var orders = _context.Orders.AsNoTracking();
        var perStatus = await orders.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count(), Total = g.Sum(o => o.TotalAmount) }).ToListAsync();
        int threshold = perStatus.Select(s => s.Count).OrderBy(c => c).ElementAt(perStatus.Count / 2);
        int kept = perStatus.Count(s => s.Count > threshold);

        Summary Request(PageBy? page) => new()
        {
            GroupBy = new GroupBy
            {
                Fields = ["Status"],
                AggregateBy =
                [
                    new AggregateBy { Field = "Id", Alias = "OrderCount", Aggregator = Aggregator.Count },
                    new AggregateBy { Field = "TotalAmount", Alias = "Revenue", Aggregator = Aggregator.Sumation }
                ]
            },
            Having = And(C("OrderCount", DataType.Number, Operator.GreaterThan, threshold.ToString())),
            Orders = [new OrderBy { Sort = 1, Field = "OrderCount", Direction = Direction.Descending }],
            Page = page
        };

        var unpaged = await orders.ToListAsync(Request(null));
        var rows = Rows(unpaged.Data);

        Same(checks, "Having keeps the groups above the threshold", kept, rows.Count);
        Same(checks, "their counts are the LINQ counts", true,
            rows.Select(row => Number(row, "OrderCount")).OrderBy(c => c)
                .SequenceEqual(perStatus.Where(s => s.Count > threshold).Select(s => (long)s.Count).OrderBy(c => c)));
        Same(checks, "ordered by the aggregate, descending", true,
            rows.Select(row => Number(row, "OrderCount")).SequenceEqual(rows.Select(row => Number(row, "OrderCount")).OrderByDescending(c => c)));

        var past = await orders.ToListAsync(Request(new PageBy { PageNumber = 99, PageSize = 1 }));

        Same(checks, "a page past the end is empty", 0, past.Data.Count);
        Same(checks, "and counts the groups Having kept", kept, past.TotalCount);

        var none = await orders.ToListAsync(new Summary
        {
            ConditionGroup = And(C("TotalAmount", DataType.Number, Operator.LessThan, "-1")),
            GroupBy = new GroupBy { Fields = ["Status"], AggregateBy = [new AggregateBy { Field = "Id", Alias = "OrderCount", Aggregator = Aggregator.Count }] }
        });

        Same(checks, "a summary over no rows has no groups", 0, none.Data.Count);
        Same(checks, "and counts none", 0, none.TotalCount);
    });

    // =========================================================================
    // Segment
    // =========================================================================

    /// <summary>The set operations obey their arithmetic: |A or B| = |A| + |B| - |A and B|, and A minus A is empty.</summary>
    [HttpGet("segment/set-identities")]
    public Task<ActionResult<PerformanceResult>> TestSegmentIdentities() => ScenarioAsync("Segment - Set Arithmetic", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        var prices = await products.Select(p => p.Price).OrderBy(p => p).ToListAsync();
        string cheap = prices[prices.Count / 2].ToString(System.Globalization.CultureInfo.InvariantCulture);
        decimal cheapValue = prices[prices.Count / 2];

        ConditionGroup A() => And(C("Price", DataType.Number, Operator.LessThan, cheap));
        ConditionGroup B() => And(C("IsActive", DataType.Boolean, Operator.Equal, "true"));

        Segment Of(ConditionGroup first, Intersection? op, ConditionGroup? second, PageBy? page = null)
        {
            var sets = new List<ConditionSet> { new() { Sort = 1, ConditionGroup = first } };

            if (second is not null)
            {
                sets.Add(new ConditionSet { Sort = 2, Intersection = op, ConditionGroup = second });
            }

            return new Segment { ConditionSets = sets, Orders = [new OrderBy { Sort = 1, Field = "Id" }], Page = page };
        }

        var a = await products.Where(p => p.Price < cheapValue).Select(p => p.Id).ToListAsync();
        var b = await products.Where(p => p.IsActive).Select(p => p.Id).ToListAsync();

        var union = await products.ToListAsync(Of(A(), Intersection.Union, B()));
        var intersect = await products.ToListAsync(Of(A(), Intersection.Intersect, B()));
        var except = await products.ToListAsync(Of(A(), Intersection.Except, B()));
        var reversed = await products.ToListAsync(Of(B(), Intersection.Except, A()));

        SameSet(checks, "A Union B", a.Union(b), union.Data.Select(p => p.Id));
        SameSet(checks, "A Intersect B", a.Intersect(b), intersect.Data.Select(p => p.Id));
        SameSet(checks, "A Except B", a.Except(b), except.Data.Select(p => p.Id));
        SameSet(checks, "B Except A is the other difference", b.Except(a), reversed.Data.Select(p => p.Id));
        Same(checks, "|A or B| = |A| + |B| - |A and B|", a.Count + b.Count - intersect.TotalCount, union.TotalCount);
        Same(checks, "a union holds no row twice", union.Data.Count, union.Data.Select(p => p.Id).Distinct().Count());

        var self = await products.ToListAsync(Of(A(), Intersection.Except, A()));

        Same(checks, "A Except A is empty", 0, self.Data.Count);
        Same(checks, "and counts none", 0, self.TotalCount);

        var paged = await products.ToListAsync(Of(A(), Intersection.Union, B(), new PageBy { PageNumber = 1, PageSize = 3 }));

        Same(checks, "a paged union counts the whole union", union.TotalCount, paged.TotalCount);
        Same(checks, "and returns one page of it", Math.Min(3, union.TotalCount), paged.Data.Count);

        var alone = await products.ToListAsync(Of(A(), null, null));

        SameSet(checks, "one set alone is that set", a, alone.Data.Select(p => p.Id));
    });

    // =========================================================================
    // Join
    // =========================================================================

    /// <summary>A join to many rows returns a row per match and counts them; a join on a key that may be NULL drops or keeps the unmatched root by its type.</summary>
    [HttpGet("join/row-counts")]
    public Task<ActionResult<PerformanceResult>> TestJoinRowCounts() => ScenarioAsync("Join - One To Many And A NULL Key", async checks =>
    {
        Filter Joined(string target, string left, string right, JoinType type, List<string> selects) => new()
        {
            Joins = [new JoinBy { Sort = 1, Type = type, Target = target, Alias = "j", On = [new JoinCondition { LeftField = left, RightField = right }] }],
            Selects = selects,
            Page = new PageBy { PageNumber = 1, PageSize = 5 }
        };

        int items = await _context.OrderItems.CountAsync();
        var oneToMany = await _context.Orders.AsNoTracking().ToListAsyncDynamic(Joined("OrderItems", "Id", "OrderId", JoinType.Inner, ["OrderNumber", "j.Quantity"]), Sources());

        Same(checks, "Orders Inner OrderItems counts a row per item", items, oneToMany.TotalCount);
        Same(checks, "and returns one page", Math.Min(5, items), oneToMany.Data.Count);

        int products = await _context.Products.CountAsync();
        int withCategory = await _context.Products.CountAsync(p => p.CategoryId != null);

        var inner = await _context.Products.AsNoTracking().ToListAsyncDynamic(Joined("Categories", "CategoryId", "Id", JoinType.Inner, ["Name", "j.Name"]), Sources());
        var left = await _context.Products.AsNoTracking().ToListAsyncDynamic(Joined("Categories", "CategoryId", "Id", JoinType.Left, ["Name", "j.Name"]), Sources());

        Same(checks, "Products Inner Categories drops the rows with no category", withCategory, inner.TotalCount);
        Same(checks, "Products Left Categories keeps every product", products, left.TotalCount);

        int reviewPairs = await (from item in _context.OrderItems
                                 join review in _context.Reviews on item.ProductId equals review.ProductId
                                 select item.Id).CountAsync();
        var toReviews = await _context.OrderItems.AsNoTracking().ToListAsyncDynamic(Joined("Reviews", "ProductId", "ProductId", JoinType.Inner, ["Quantity", "j.Rating"]), Sources());

        Same(checks, "a many-to-many key counts every pair", reviewPairs, toReviews.TotalCount);

        var noMatch = await _context.Orders.AsNoTracking().ToListAsyncDynamic(new Filter
        {
            Joins = [new JoinBy { Sort = 1, Type = JoinType.Inner, Target = "Customers", Alias = "j", On = [new JoinCondition { LeftField = "CustomerId", RightField = "Id" }] }],
            ConditionGroup = And(C("j.Username", DataType.Text, Operator.Equal, "no-such-user-" + Guid.NewGuid().ToString("N"))),
            Selects = ["OrderNumber", "j.Username"]
        }, Sources());

        Same(checks, "a condition on the joined side that matches nothing answers no rows", 0, noMatch.TotalCount);
    });

    /// <summary>A join on two keys matches a pair only when both agree: fewer rows than either key alone.</summary>
    [HttpGet("join/composite-key")]
    public Task<ActionResult<PerformanceResult>> TestJoinCompositeKey() => ScenarioAsync("Join - Two Keys In One On", async checks =>
    {
        Filter SelfJoin(params (string Left, string Right)[] on) => new()
        {
            Joins =
            [
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "Reviews",
                    Alias = "other",
                    On = on.Select(pair => new JoinCondition { LeftField = pair.Left, RightField = pair.Right }).ToList()
                }
            ],
            Selects = ["Title", "other.Title"],
            Page = new PageBy { PageNumber = 1, PageSize = 5 }
        };

        var reviews = _context.Reviews.AsNoTracking();

        int byProduct = await (from a in _context.Reviews join b in _context.Reviews on a.ProductId equals b.ProductId select a.Id).CountAsync();
        int byCustomer = await (from a in _context.Reviews join b in _context.Reviews on a.CustomerId equals b.CustomerId select a.Id).CountAsync();
        int byBoth = await (from a in _context.Reviews
                            join b in _context.Reviews on new { a.ProductId, a.CustomerId } equals new { b.ProductId, b.CustomerId }
                            select a.Id).CountAsync();

        var product = await reviews.ToListAsyncDynamic(SelfJoin(("ProductId", "ProductId")), Sources());
        var customer = await reviews.ToListAsyncDynamic(SelfJoin(("CustomerId", "CustomerId")), Sources());
        var both = await reviews.ToListAsyncDynamic(SelfJoin(("ProductId", "ProductId"), ("CustomerId", "CustomerId")), Sources());
        var swapped = await reviews.ToListAsyncDynamic(SelfJoin(("CustomerId", "CustomerId"), ("ProductId", "ProductId")), Sources());

        Same(checks, "one key: the product", byProduct, product.TotalCount);
        Same(checks, "one key: the customer", byCustomer, customer.TotalCount);
        Same(checks, "both keys", byBoth, both.TotalCount);
        Same(checks, "the order of the keys does not matter", byBoth, swapped.TotalCount);
        Same(checks, "both keys match fewer pairs than either alone", true, byBoth < byProduct && byBoth < byCustomer);

        var items = _context.OrderItems.AsNoTracking();
        int itemPairs = await (from item in _context.OrderItems
                               join review in _context.Reviews on item.ProductId equals review.ProductId
                               where review.Rating >= 3
                               select item.Id).CountAsync();

        var filtered = await items.ToListAsyncDynamic(new Filter
        {
            Joins = [new JoinBy { Sort = 1, Type = JoinType.Inner, Target = "Reviews", Alias = "r", On = [new JoinCondition { LeftField = "ProductId", RightField = "ProductId" }] }],
            ConditionGroup = And(C("r.Rating", DataType.Number, Operator.GreaterThanOrEqual, "3")),
            Selects = ["Quantity", "r.Rating"]
        }, Sources());

        Same(checks, "a condition on the joined side narrows the pairs", itemPairs, filtered.TotalCount);
    });

    /// <summary>Grouping by two fields makes a group per pair that occurs, a missing navigation included.</summary>
    [HttpGet("summary/two-fields")]
    public Task<ActionResult<PerformanceResult>> TestSummaryTwoFields() => ScenarioAsync("Summary - Group By Two Fields", async checks =>
    {
        var products = _context.Products.AsNoTracking();
        int all = await products.CountAsync();

        Summary By(params string[] fields) => new()
        {
            GroupBy = new GroupBy
            {
                Fields = fields.ToList(),
                AggregateBy =
                [
                    new AggregateBy { Field = "Id", Alias = "Rows", Aggregator = Aggregator.Count },
                    new AggregateBy { Field = "Price", Alias = "Dearest", Aggregator = Aggregator.Maximum }
                ]
            }
        };

        int pairs = (await products.Select(p => new { p.IsActive, p.CategoryId }).Distinct().ToListAsync()).Count;
        var byColumns = await products.ToListAsync(By("IsActive", "CategoryId"));
        var rows = Rows(byColumns.Data);

        Same(checks, "a group per pair of values", pairs, rows.Count);
        Same(checks, "TotalCount is the number of groups", pairs, byColumns.TotalCount);
        Same(checks, "the counts add up to every row", (long)all, rows.Sum(row => Number(row, "Rows")));
        Same(checks, "the order of the fields makes the same groups", pairs, (await products.ToListAsync(By("CategoryId", "IsActive"))).TotalCount);

        int named = (await products.Select(p => new { p.IsActive, Name = p.Category != null ? p.Category.Name : null }).Distinct().ToListAsync()).Count;
        var byNavigation = await products.ToListAsync(By("IsActive", "Category.Name"));
        var navigationRows = Rows(byNavigation.Data);

        Same(checks, "through a navigation: a group per pair, the missing category included", named, navigationRows.Count);
        Same(checks, "and no row is lost to the missing navigation", (long)all, navigationRows.Sum(row => Number(row, "Rows")));

        decimal dearest = await products.MaxAsync(p => p.Price);

        Same(checks, "the dearest of the groups is the dearest row", dearest,
            rows.Max(row => row.EnumerateObject().First(property => string.Equals(property.Name, "Dearest", StringComparison.OrdinalIgnoreCase)).Value.GetDecimal()));
    });

    // =========================================================================
    // From
    // =========================================================================

    /// <summary>A source name is matched exactly, then trimmed and without case; a name that matches nothing is named escaped.</summary>
    [HttpGet("from/name-edges")]
    public Task<ActionResult<PerformanceResult>> TestFromNameEdges() => ScenarioAsync("From - Name Matching Edges", async checks =>
    {
        int orders = await _context.Orders.CountAsync();
        var sources = Sources();

        foreach (string name in new[] { "Orders", " Orders ", "orders", "ORDERS" })
        {
            var result = await sources.ToListAsyncDynamic(new Filter { From = name, Selects = ["OrderNumber"], Page = new PageBy { PageNumber = 1, PageSize = 2 } });

            Same(checks, $"[{name}] reads Orders", orders, result.TotalCount);
        }

        string broken = "a" + (char)10 + "b";
        string answer = await RefusalAsync(() => sources.ToListAsyncDynamic(new Filter { From = broken }));

        Same(checks, "a line break in an unknown name is escaped", true,
            answer.StartsWith("FromSource[a", StringComparison.Ordinal) && answer.EndsWith("b]NotFound", StringComparison.Ordinal) && !answer.Contains((char)10));

        Same(checks, "no name is refused", "FromMustHasValidSource", await RefusalAsync(() => sources.ToListAsyncDynamic(new Filter())));
        Same(checks, "a blank name is refused", "FromMustHasValidSource", await RefusalAsync(() => sources.ToListAsyncDynamic(new Filter { From = "   " })));
        Same(checks, "an unknown name is refused by name", "FromSource[Nowhere]NotFound", await RefusalAsync(() => sources.ToListAsyncDynamic(new Filter { From = "Nowhere" })));
    });

    // =========================================================================
    // Run all
    // =========================================================================

    /// <summary>Runs every edge case and reports how many agree with their baseline.</summary>
    [HttpGet("run-all")]
    public async Task<ActionResult<AllTestsResult>> RunAll()
    {
        var sw = Stopwatch.StartNew();
        var results = new List<PerformanceResult>();

        foreach (Func<Task<ActionResult<PerformanceResult>>> test in new Func<Task<ActionResult<PerformanceResult>>>[]
        {
            TestNegationNull,
            TestCollectionAny,
            TestTextLiteral,
            TestBetweenBounds,
            TestDateColumns,
            TestDateTimeMember,
            TestIsNullNonNullable,
            TestGuidSpellings,
            TestEnumSpellings,
            TestInLists,
            TestNestedGroups,
            TestOrderNullNavigation,
            TestPageBounds,
            TestPagesCoverEveryRowOnce,
            TestSummaryNullKey,
            TestSummaryHavingAndPage,
            TestSegmentIdentities,
            TestJoinRowCounts,
            TestJoinCompositeKey,
            TestSummaryTwoFields,
            TestFromNameEdges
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
            AverageTotalTimeMs = results.Count > 0 ? results.Average(r => r.Metrics.TotalTimeMs) : 0,
            TotalRecordsReturned = results.Sum(r => r.Metrics.RecordsReturned),
            Results = results
        });
    }
}
