using System.Linq.Dynamic.Core;
using System.Text.Json;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// Columns whose names the expression parser has a use for: <c>Item</c>, which its row types give their
/// indexer, and the words it reads as operators. Each raised the parser's or reflection's own exception.
/// </summary>
public sealed class ColumnNameTests : IDisposable
{
    public class Product
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class OrderLine
    {
        public int Id { get; set; }
        public int OrderId { get; set; }
        public int? ItemId { get; set; }
        public Product? Item { get; set; }
        public int Quantity { get; set; }

        [DwDenied]
        public int Margin { get; set; }
    }

    public class Order
    {
        public int Id { get; set; }
        public List<OrderLine> Lines { get; set; } = new();
    }

    [DwEntity(DefaultOrder = "Mod, Id")]
    public class Reading
    {
        public int Id { get; set; }
        public int Item { get; set; }
        public int Mod { get; set; }
        public int Div { get; set; }
    }

    private sealed class Db : DbContext
    {
        public Db(DbContextOptions<Db> options) : base(options) { }

        public DbSet<Order> Orders => Set<Order>();
        public DbSet<OrderLine> Lines => Set<OrderLine>();
        public DbSet<Reading> Readings => Set<Reading>();
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Db _db;

    public ColumnNameTests()
    {
        _connection.Open();
        _db = new Db(new DbContextOptionsBuilder<Db>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _db.Orders.Add(new Order
        {
            Id = 1,
            Lines =
            {
                new OrderLine { Id = 1, Quantity = 2, Item = new Product { Id = 1, Name = "pen" } },
                new OrderLine { Id = 2, Quantity = 5 }
            }
        });

        _db.Readings.AddRange(
            new Reading { Id = 1, Item = 7, Mod = 3, Div = 6 },
            new Reading { Id = 2, Item = 9, Mod = 4, Div = 2 },
            new Reading { Id = 3, Item = 7, Mod = 4, Div = 2 });

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private IQueryable<T> Rows<T>(IQueryable<T> source, bool inMemory) => inMemory ? source.ToList().AsQueryable() : source;

    private static string Json(object? value) => JsonSerializer.Serialize(value);

    private static ConditionGroup Where(string field, int value) => new()
    {
        Conditions = new List<Condition>
        {
            new() { Field = field, DataType = DataType.Number, Operator = Operator.GreaterThan, Values = new List<object> { value } }
        }
    };

    private static Summary Grouped(string by, params AggregateBy[] aggregates) =>
        new() { GroupBy = new GroupBy { Fields = new List<string> { by }, AggregateBy = aggregates.ToList() } };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_navigation_called_Item_is_projected(bool inMemory)
    {
        IQueryable<OrderLine> lines = Rows(_db.Lines.Include(line => line.Item).Where(line => line.ItemId != null), inMemory);
        IQueryable<Order> orders = Rows(
            _db.Orders.Include(order => order.Lines.Where(line => line.ItemId != null)).ThenInclude(line => line.Item), inMemory);

        Assert.Equal(
            "[{\"Id\":1,\"Item\":{\"Name\":\"pen\"}}]",
            Json(lines.ToListDynamic(new Filter { Selects = new List<string> { "Id", "Item.Name" } }).Data));
        Assert.Contains(
            "\"Item\":{\"Id\":1,\"Name\":\"pen\"}",
            Json(lines.ToListDynamic(new Filter { Selects = new List<string> { "Id", "Item" } }).Data));
        Assert.Contains(
            "\"Lines\":[{\"Item\":{\"Name\":\"pen\"}}",
            Json(orders.ToListDynamic(new Filter { Selects = new List<string> { "Id", "Lines.Item.Name" } }).Data));
    }

    [Fact]
    public async Task Every_way_of_projecting_takes_a_column_called_Item()
    {
        Filter filter = new() { Selects = new List<string> { "Item" }, Orders = new List<OrderBy> { new() { Field = "Id" } } };
        const string expected = "[{\"Item\":7},{\"Item\":9},{\"Item\":7}]";

        Assert.Equal(expected, Json(_db.Readings.ToListDynamic(filter).Data));
        Assert.Equal(expected, Json((await _db.Readings.ToListAsyncDynamic(filter)).Data));
        Assert.Equal(expected, Json(_db.Readings.FilterDynamic(filter).ToDynamicList()));
        Assert.Equal(expected, Json(_db.Readings.OrderBy(row => row.Id).SelectDynamic(new List<string> { "Item" }).ToDynamicList()));

        DwPolicyOptions options = new();
        PolicyResolver resolver = new(new IDwPolicyProvider[] { new AttributePolicyProvider() });

        // A denied field makes the policy write the projection itself, which names every other member.
        Assert.Contains(
            "\"Item\":{\"Id\":1,\"Name\":\"pen\"}",
            Json(_db.Lines.ApplyPolicy(new DwPolicyContext(), options, resolver)
                .ToListDynamic(new Filter { Selects = new List<string> { "Id", "Item" } }).Data));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_summary_groups_names_orders_and_filters_by_Item(bool inMemory)
    {
        IQueryable<Reading> readings = Rows(_db.Readings, inMemory);

        Summary byItem = Grouped("Item", new AggregateBy { Alias = "Count", Aggregator = Aggregator.Count });

        byItem.Orders = new List<OrderBy> { new() { Field = "Item", Direction = Direction.Descending } };

        Assert.Equal("[{\"Item\":9,\"Count\":1},{\"Item\":7,\"Count\":2}]", Json(readings.ToList(byItem).Data));

        Summary named = Grouped("Div", new AggregateBy { Alias = "Item", Aggregator = Aggregator.Count });

        named.Orders = new List<OrderBy> { new() { Field = "Item" } };
        named.Having = Where("Item", 1);

        Assert.Equal("[{\"Div\":2,\"Item\":2}]", Json(readings.ToList(named).Data));
        Assert.Equal("[{\"Div\":2,\"Item\":2}]", Json(readings.Summary(named).ToDynamicList()));
    }

    public static TheoryData<string> Operators => new()
    {
        "and", "AndAlso", "or", "orelse", "NOT", "mod", "eq", "equal", "ne", "neq", "notequal",
        "lt", "lessthan", "le", "lessthanequal", "gt", "greaterthan", "ge", "greaterthanequal"
    };

    [Theory]
    [MemberData(nameof(Operators))]
    public async Task An_operator_word_is_refused_as_an_aggregates_name(string word)
    {
        Summary summary = Grouped("Div", new AggregateBy { Alias = word, Aggregator = Aggregator.Count });
        PolicyQueryable<Reading> guarded = _db.Readings.ApplyPolicy(
            new DwPolicyContext(), new DwPolicyOptions(), new PolicyResolver(new IDwPolicyProvider[] { new AttributePolicyProvider() }));

        Func<object>[] runs =
        {
            () => _db.Readings.ToList(summary),
            () => _db.Readings.ToList().ToList(summary),
            () => _db.Readings.Summary(summary),
            () => _db.Readings.Group(summary.GroupBy!),
            () => guarded.ToList(summary)
        };

        foreach (Func<object> run in runs)
        {
            Assert.Equal(ErrorCode.InvalidAlias, Assert.Throws<LogicException>(run).Message);
        }

        Assert.Equal(
            ErrorCode.InvalidAlias,
            (await Assert.ThrowsAsync<LogicException>(() => _db.Readings.ToListAsync(summary))).Message);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("null")]
    [InlineData("True")]
    [InlineData("iif")]
    public void A_word_that_begins_an_expression_names_an_aggregate_until_something_reads_it(string word)
    {
        Summary summary = Grouped("Div", new AggregateBy { Alias = word, Aggregator = Aggregator.Count });

        Assert.Contains($"\"{word}\":", Json(_db.Readings.ToList(summary).Data));

        summary.Orders = new List<OrderBy> { new() { Field = word } };

        Assert.Equal(ErrorCode.InvalidAlias, Assert.Throws<LogicException>(() => _db.Readings.ToList(summary)).Message);

        summary.Orders = null;
        summary.Having = new ConditionGroup { SubConditionGroups = new List<ConditionGroup> { Where(word, 0) } };

        Assert.Equal(ErrorCode.InvalidAlias, Assert.Throws<LogicException>(() => _db.Readings.ToList(summary)).Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_member_named_like_an_operator_is_refused_by_name_where_the_parser_would_read_it(bool inMemory)
    {
        IQueryable<Reading> readings = Rows(_db.Readings, inMemory);

        Func<object>[] runs =
        {
            () => readings.ToListDynamic(new Filter { Selects = new List<string> { "Id", "Mod" } }),
            () => readings.ToList(new Filter { ConditionGroup = Where("Mod", 0) }),
            () => readings.Where(Where("Mod", 0).Conditions[0]),
            () => readings.ToList(new Filter { Orders = new List<OrderBy> { new() { Field = "Mod" } } }),
            () => readings.Order(new OrderBy { Field = "Mod" }),
            () => readings.ToList(Grouped("Mod")),
            () => readings.ToList(Grouped("Id", new AggregateBy { Alias = "Sum", Field = "Mod", Aggregator = Aggregator.Sumation }))
        };

        foreach (Func<object> run in runs)
        {
            LogicException refused = Assert.Throws<LogicException>(run);

            Assert.Equal("FieldPath[Mod]StartsWithReservedName", refused.Message);
            Assert.Equal("Mod", refused.Subject);
        }

        // Built without the parser, so it reads the member as it always has.
        Assert.Equal(
            new[] { 3, 4, 4 },
            readings.ToList(new Filter { Selects = new List<string> { "Id", "Mod" } }).Data.Select(row => row.Mod).OrderBy(mod => mod));

        // Div is no operator of the parser's, whatever it looks like.
        Assert.Equal(1, readings.ToList(new Filter { ConditionGroup = Where("Div", 5) }).TotalCount);
    }

    [Fact]
    public void A_default_order_naming_such_a_member_skips_it()
    {
        IReadOnlyList<DefaultOrder.Entry> order = DefaultOrder.For(typeof(Reading));

        Assert.Equal("Id", Assert.Single(order).Field);
        Assert.Equal("Mod", Assert.Single(DefaultOrder.Problems(typeof(Reading)).Reserved));
    }

    [Fact]
    public void A_joined_row_leaves_out_the_member_and_a_clause_naming_it_is_refused()
    {
        Dictionary<string, IQueryable> sources = new() { ["Lines"] = _db.Lines };
        List<JoinBy> joins = new()
        {
            new()
            {
                Target = "Lines",
                Alias = "Item",
                On = new List<JoinCondition> { new() { LeftField = "Id", RightField = "Id" } }
            }
        };

        // Reading has an Item of its own, so the alias is refused for that and not for the word.
        Assert.Equal(
            "JoinAlias[Item]CollidesWithRootMember",
            Assert.Throws<LogicException>(() => _db.Readings.ToListDynamic(new Filter { Joins = joins }, sources)).Message);

        joins[0].Alias = "line";

        string rows = Json(_db.Readings.ToListDynamic(new Filter { Joins = joins }, sources).Data);

        Assert.Contains("\"Item\":7", rows);
        Assert.DoesNotContain("\"Mod\"", rows);
        Assert.Equal(
            "FieldPath[Mod]StartsWithReservedName",
            Assert.Throws<LogicException>(() => _db.Readings.ToListDynamic(
                new Filter { Joins = joins, Selects = new List<string> { "Mod" } }, sources)).Message);
    }
}
