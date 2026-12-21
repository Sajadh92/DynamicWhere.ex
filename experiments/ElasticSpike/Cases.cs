using System.Globalization;
using System.Linq.Expressions;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Source;
using Elastic.Clients.Elasticsearch;
using Dsl = Elastic.Clients.Elasticsearch.QueryDsl;

namespace ElasticSpike;

/// <summary>The matrix: every case is a DynamicWhere request, run unchanged against both stores.</summary>
public static class Cases
{
    /// <summary>Informational area: what LIKE on a text field cannot do, beside DSL match. Not counted.</summary>
    public const string FullText = "FullText";

    // ---------------------------------------------------------------- request helpers

    private static Condition C(string field, DataType type, Operator op, params object[] values) =>
        new() { Sort = 1, Field = field, DataType = type, Operator = op, Values = values.ToList() };

    private static ConditionGroup G(Connector connector, params Condition[] conditions)
    {
        for (int i = 0; i < conditions.Length; i++)
        {
            conditions[i].Sort = i + 1;
        }

        return new ConditionGroup { Connector = connector, Conditions = conditions.ToList() };
    }

    private static OrderBy O(int sort, string field, Direction direction = Direction.Ascending) =>
        new() { Sort = sort, Field = field, Direction = direction };

    private static PageBy P(int number, int size) => new() { PageNumber = number, PageSize = size };

    private static string Inv(double d) => d.ToString(CultureInfo.InvariantCulture);

    public static List<Case> Build(SeedData seed)
    {
        var list = new List<Case>();

        void Where<T>(string name, string area, Func<ISource, IQueryable<T>> root, Condition condition) where T : class =>
            list.Add(new Case(name, area, false, s => root(s).Where(condition)));

        // Values taken from the seed, so equality cases hit real rows.
        Product p7 = seed.Products[6], p42 = seed.Products[41], p99 = seed.Products[98];
        string day = seed.Products[3].CreatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string instant = seed.Products[3].CreatedAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

        // ============================================================ conditions: text (keyword Name)
        const string text = "Condition: Text";
        Func<ISource, IQueryable<Product>> products = s => s.Products;
        Where("Text Equal", text, products, C("Name", DataType.Text, Operator.Equal, p7.Name));
        Where("Text IEqual", text, products, C("Name", DataType.Text, Operator.IEqual, p7.Name.ToUpperInvariant()));
        Where("Text NotEqual", text, products, C("Name", DataType.Text, Operator.NotEqual, p7.Name));
        Where("Text INotEqual", text, products, C("Name", DataType.Text, Operator.INotEqual, p7.Name.ToLowerInvariant()));
        Where("Text Contains", text, products, C("Name", DataType.Text, Operator.Contains, "Lamp"));
        Where("Text IContains", text, products, C("Name", DataType.Text, Operator.IContains, "lamp"));
        Where("Text NotContains", text, products, C("Name", DataType.Text, Operator.NotContains, "Lamp"));
        Where("Text INotContains", text, products, C("Name", DataType.Text, Operator.INotContains, "LAMP"));
        Where("Text StartsWith", text, products, C("Name", DataType.Text, Operator.StartsWith, "Smart"));
        Where("Text IStartsWith", text, products, C("Name", DataType.Text, Operator.IStartsWith, "smart"));
        Where("Text NotStartsWith", text, products, C("Name", DataType.Text, Operator.NotStartsWith, "Smart"));
        Where("Text INotStartsWith", text, products, C("Name", DataType.Text, Operator.INotStartsWith, "SMART"));
        Where("Text EndsWith", text, products, C("Name", DataType.Text, Operator.EndsWith, "Chair"));
        Where("Text IEndsWith", text, products, C("Name", DataType.Text, Operator.IEndsWith, "chair"));
        Where("Text NotEndsWith", text, products, C("Name", DataType.Text, Operator.NotEndsWith, "Chair"));
        Where("Text INotEndsWith", text, products, C("Name", DataType.Text, Operator.INotEndsWith, "CHAIR"));
        Where("Text In", text, products, C("Name", DataType.Text, Operator.In, p7.Name, p42.Name, p99.Name));
        Where("Text IIn", text, products, C("Name", DataType.Text, Operator.IIn, p7.Name.ToUpperInvariant(), p42.Name.ToLowerInvariant()));
        Where("Text NotIn", text, products, C("Name", DataType.Text, Operator.NotIn, p7.Name, p42.Name));
        Where("Text INotIn", text, products, C("Name", DataType.Text, Operator.INotIn, p7.Name.ToLowerInvariant(), p42.Name.ToUpperInvariant()));
        Where("Text Equal on text field (Description)", text, products, C("Description", DataType.Text, Operator.Equal, seed.Products[9].Description));
        Where("Text Contains on text field (Description)", text, products, C("Description", DataType.Text, Operator.Contains, "wireless"));
        Where("Text IContains on text field (Description)", text, products, C("Description", DataType.Text, Operator.IContains, "WIRELESS"));

        // ============================================================ full text (informational)
        // LIKE on a text field reads the raw string: no tokens, no analyzer. Each case puts the row count
        // beside what DSL match returns on the same field, so the gap is visible. Not counted in any area.
        void FullTextCase(string name, string value, params (string Label, Func<string, Dsl.MatchQuery> Match)[] natives) =>
            list.Add(new Case(name, FullText, false,
                s => s.Products.Where(C("Description", DataType.Text, Operator.Contains, value)),
                Info: async es =>
                {
                    int like = Rows(es.Products.Where(C("Description", DataType.Text, Operator.Contains, value))).Count;
                    var parts = new List<string> { $"LIKE {like} rows" };
                    foreach ((string label, Func<string, Dsl.MatchQuery> match) in natives)
                    {
                        CountResponse count = await es.Client.CountAsync(new CountRequest("products") { Query = new Dsl.Query { Match = match(value) } });
                        parts.Add($"DSL {label} {count.Count} rows");
                    }

                    return string.Join(" vs ", parts);
                }));

        FullTextCase("FullText: words in another order (Contains \"wireless premium\")", "wireless premium",
            ("match (operator and)", v => new Dsl.MatchQuery { Field = "description", Query = v, Operator = Dsl.Operator.And }));
        FullTextCase("FullText: inflected form (Contains \"items\", text holds \"item\")", "items",
            ("match (mapping's standard analyzer, no stemmer)", v => new Dsl.MatchQuery { Field = "description", Query = v }),
            ("match (english analyzer at query time)", v => new Dsl.MatchQuery { Field = "description", Query = v, Analyzer = "english" }));
        FullTextCase("FullText: other case (Contains \"WIRELESS\")", "WIRELESS",
            ("match", v => new Dsl.MatchQuery { Field = "description", Query = v }));

        // ============================================================ conditions: number
        const string number = "Condition: Number";
        Where("Number Equal (int)", number, products, C("Stock", DataType.Number, Operator.Equal, "50"));
        Where("Number Equal (double)", number, products, C("Price", DataType.Number, Operator.Equal, Inv(p42.Price)));
        Where("Number NotEqual", number, products, C("Stock", DataType.Number, Operator.NotEqual, "50"));
        Where("Number GreaterThan", number, products, C("Price", DataType.Number, Operator.GreaterThan, "500"));
        Where("Number GreaterThanOrEqual", number, products, C("Stock", DataType.Number, Operator.GreaterThanOrEqual, "150"));
        Where("Number LessThan", number, products, C("Price", DataType.Number, Operator.LessThan, "25.5"));
        Where("Number LessThanOrEqual", number, products, C("Stock", DataType.Number, Operator.LessThanOrEqual, "10"));
        Where("Number Between", number, products, C("Price", DataType.Number, Operator.Between, "100", "200"));
        Where("Number NotBetween", number, products, C("Price", DataType.Number, Operator.NotBetween, "100", "900"));
        Where("Number In", number, products, C("Stock", DataType.Number, Operator.In, "10", "20", "30"));
        Where("Number NotIn", number, products, C("Stock", DataType.Number, Operator.NotIn, "10", "20", "30"));
        Where("Number GreaterThan on nullable (DiscountPrice)", number, products, C("DiscountPrice", DataType.Number, Operator.GreaterThan, "300"));

        // ============================================================ conditions: boolean
        const string boolean = "Condition: Boolean";
        Where("Boolean Equal true", boolean, products, C("IsActive", DataType.Boolean, Operator.Equal, true));
        Where("Boolean Equal false", boolean, products, C("IsActive", DataType.Boolean, Operator.Equal, false));
        Where("Boolean NotEqual", boolean, s => s.Orders, C("IsPaid", DataType.Boolean, Operator.NotEqual, true));

        // ============================================================ conditions: date
        const string date = "Condition: Date";
        Where("DateTime Equal (instant)", date, products, C("CreatedAt", DataType.DateTime, Operator.Equal, instant));
        Where("DateTime NotEqual", date, products, C("CreatedAt", DataType.DateTime, Operator.NotEqual, instant));
        Where("DateTime GreaterThan", date, products, C("CreatedAt", DataType.DateTime, Operator.GreaterThan, "2025-06-01T00:00:00"));
        Where("DateTime GreaterThanOrEqual", date, products, C("CreatedAt", DataType.DateTime, Operator.GreaterThanOrEqual, "2025-06-01T12:00:00"));
        Where("DateTime LessThan", date, products, C("CreatedAt", DataType.DateTime, Operator.LessThan, "2023-03-01"));
        Where("DateTime LessThanOrEqual", date, products, C("CreatedAt", DataType.DateTime, Operator.LessThanOrEqual, "2023-03-01T06:30:00"));
        Where("DateTime Between", date, products, C("CreatedAt", DataType.DateTime, Operator.Between, "2024-01-01", "2024-03-31"));
        Where("DateTime NotBetween", date, products, C("CreatedAt", DataType.DateTime, Operator.NotBetween, "2023-06-01", "2025-06-01"));
        Where("Date Equal (by day)", date, products, C("CreatedAt", DataType.Date, Operator.Equal, day));
        Where("Date GreaterThan (by day)", date, products, C("CreatedAt", DataType.Date, Operator.GreaterThan, "2025-10-01"));
        Where("Date Between (by day)", date, products, C("CreatedAt", DataType.Date, Operator.Between, "2024-02-01", "2024-02-29"));
        Where("DateTime GreaterThan on nullable (ShippedAt)", date, s => s.Orders, C("ShippedAt", DataType.DateTime, Operator.GreaterThan, "2025-01-01"));
        Where("Date Equal on nullable (ShippedAt)", date, s => s.Orders,
            C("ShippedAt", DataType.Date, Operator.Equal, seed.Orders.First(o => o.ShippedAt is not null).ShippedAt!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

        // ============================================================ conditions: enum
        const string enumeration = "Condition: Enum";
        Where("Enum Equal", enumeration, products, C("Status", DataType.Enum, Operator.Equal, "Active"));
        Where("Enum NotEqual", enumeration, products, C("Status", DataType.Enum, Operator.NotEqual, "Active"));
        Where("Enum In", enumeration, s => s.Orders, C("Status", DataType.Enum, Operator.In, "Shipped", "Delivered"));
        Where("Enum NotIn", enumeration, s => s.Orders, C("Status", DataType.Enum, Operator.NotIn, "Shipped", "Delivered"));
        Where("Enum Contains", enumeration, s => s.Customers, C("Tier", DataType.Enum, Operator.Contains, "il"));
        Where("Enum StartsWith", enumeration, s => s.Employees, C("Role", DataType.Enum, Operator.StartsWith, "Man"));

        // ============================================================ conditions: null
        const string nulls = "Condition: Null";
        Where("IsNull Text (Phone)", nulls, s => s.Customers, C("Phone", DataType.Text, Operator.IsNull));
        Where("IsNotNull Text (Phone)", nulls, s => s.Customers, C("Phone", DataType.Text, Operator.IsNotNull));
        Where("IsNull Number (DiscountPrice)", nulls, products, C("DiscountPrice", DataType.Number, Operator.IsNull));
        Where("IsNotNull Number (DiscountPrice)", nulls, products, C("DiscountPrice", DataType.Number, Operator.IsNotNull));
        Where("IsNull DateTime (ShippedAt)", nulls, s => s.Orders, C("ShippedAt", DataType.DateTime, Operator.IsNull));
        Where("IsNotNull DateTime (ShippedAt)", nulls, s => s.Orders, C("ShippedAt", DataType.DateTime, Operator.IsNotNull));
        Where("IsNull int (ManagerId)", nulls, s => s.Employees, C("ManagerId", DataType.Number, Operator.IsNull));
        Where("Equal on nullable int (ManagerId)", nulls, s => s.Employees, C("ManagerId", DataType.Number, Operator.Equal, "3"));
        Where("NotEqual Text skips nulls (Phone)", nulls, s => s.Customers, C("Phone", DataType.Text, Operator.NotEqual, "+9647000000"));

        // ============================================================ condition groups
        const string groups = "ConditionGroup";
        list.Add(new Case("Group AND of two", groups, false, s => s.Products.Where(G(Connector.And,
            C("Category", DataType.Text, Operator.Equal, "Home"),
            C("Price", DataType.Number, Operator.GreaterThan, "300")))));
        list.Add(new Case("Group OR of two", groups, false, s => s.Products.Where(G(Connector.Or,
            C("Category", DataType.Text, Operator.Equal, "Toys"),
            C("Stock", DataType.Number, Operator.LessThan, "5")))));
        list.Add(new Case("Group AND with nested OR", groups, false, s =>
        {
            ConditionGroup g = G(Connector.And, C("IsActive", DataType.Boolean, Operator.Equal, true));
            g.SubConditionGroups.Add(G(Connector.Or,
                C("Status", DataType.Enum, Operator.Equal, "Draft"),
                C("Price", DataType.Number, Operator.LessThan, "50")));
            return s.Products.Where(g);
        }));
        list.Add(new Case("Group three levels (OR > AND > OR) mixed types", groups, false, s =>
        {
            ConditionGroup inner = G(Connector.Or,
                C("Name", DataType.Text, Operator.IContains, "phone"),
                C("CreatedAt", DataType.DateTime, Operator.GreaterThan, "2025-01-01"));
            ConditionGroup middle = G(Connector.And, C("Category", DataType.Text, Operator.In, "Electronics", "Office"));
            middle.SubConditionGroups.Add(inner);
            ConditionGroup outer = G(Connector.Or, C("DiscountPrice", DataType.Number, Operator.IsNull));
            outer.SubConditionGroups.Add(middle);
            return s.Products.Where(outer);
        }));

        // ============================================================ order
        const string order = "Order";
        list.Add(new Case("Order single asc (unique Id)", order, true, s => s.Products.Order(O(1, "Id"))));
        list.Add(new Case("Order single desc (Price, then Id)", order, true, s => s.Products.Order(new List<OrderBy> { O(1, "Price", Direction.Descending), O(2, "Id") })));
        list.Add(new Case("Order multi (Category asc, Price desc, Id asc)", order, true, s => s.Products.Order(new List<OrderBy>
            { O(1, "Category"), O(2, "Price", Direction.Descending), O(3, "Id") })));
        list.Add(new Case("Order by date desc, Id", order, true, s => s.Orders.Order(new List<OrderBy> { O(1, "OrderDate", Direction.Descending), O(2, "Id") })));
        list.Add(new Case("Order by enum, Id", order, true, s => s.Orders.Order(new List<OrderBy> { O(1, "Status"), O(2, "Id") })));
        list.Add(new Case("Order by nullable desc, Id", order, true, s => s.Products.Order(new List<OrderBy> { O(1, "DiscountPrice", Direction.Descending), O(2, "Id") })));

        // ============================================================ page
        const string page = "Page";
        List<OrderBy> byPrice = new() { O(1, "Price"), O(2, "Id") };
        list.Add(new Case("Page 1 of 10 (ordered)", page, true, s => s.Products.Order(byPrice).Page(P(1, 10))));
        list.Add(new Case("Page 3 of 10 (ordered)", page, true, s => s.Products.Order(byPrice).Page(P(3, 10))));
        list.Add(new Case("Page 1 of 10 (ordered) [workaround]", page, true,
            s => s.Products.Order(byPrice).Take(10),
            Terminal: s => Task.FromResult<object?>(PageByTake(s.Products.Order(byPrice), P(1, 10))),
            Oracle: s => Task.FromResult<object?>(s.Products.Order(byPrice).Page(P(1, 10)).ToList())));
        list.Add(new Case("Page 3 of 10 (ordered) [workaround]", page, true,
            s => s.Products.Order(byPrice).Take(30),
            Terminal: s => Task.FromResult<object?>(PageByTake(s.Products.Order(byPrice), P(3, 10))),
            Oracle: s => Task.FromResult<object?>(s.Products.Order(byPrice).Page(P(3, 10)).ToList())));

        // ============================================================ select
        const string select = "Select";
        list.Add(new Case("Select typed (Id, Name, Price)", select, false, s => s.Products.Select(new List<string> { "Id", "Name", "Price" })));
        list.Add(new Case("SelectDynamic (Id, Category, CreatedAt)", select, false, s => s.Products.SelectDynamic(new List<string> { "Id", "Category", "CreatedAt" })));
        list.Add(new Case("Select after Where+Order", select, true, s => s.Products
            .Where(C("Category", DataType.Text, Operator.Equal, "Office"))
            .Order(new List<OrderBy> { O(1, "Price", Direction.Descending), O(2, "Id") })
            .Select(new List<string> { "Id", "Name", "Price" })));

        // ============================================================ filter end to end
        const string filter = "Filter";
        Filter Unpaged() => new()
        {
            ConditionGroup = G(Connector.And,
                C("IsActive", DataType.Boolean, Operator.Equal, true),
                C("Price", DataType.Number, Operator.Between, "50", "400")),
            Orders = new List<OrderBy> { O(1, "Price", Direction.Descending), O(2, "Id") },
        };
        Filter Paged(int n)
        {
            Filter f = Unpaged();
            f.Page = P(n, 10);
            return f;
        }
        Filter WithSelects()
        {
            Filter f = Unpaged();
            f.Selects = new List<string> { "Id", "Name", "Price", "Status" };
            return f;
        }

        list.Add(new Case("Filter composable (no page)", filter, true, s => s.Products.Filter(Unpaged())));
        list.Add(new Case("Filter composable (page 3)", filter, true, s => s.Products.Filter(Paged(3))));
        list.Add(new Case("ToList(Filter) no page", filter, true, s => s.Products.Filter(Unpaged()),
            Terminal: s => Task.FromResult<object?>(s.Products.ToList(Unpaged()))));
        list.Add(new Case("ToList(Filter) page 1", filter, true, s => s.Products.Filter(Paged(1)),
            Terminal: s => Task.FromResult<object?>(s.Products.ToList(Paged(1)))));
        list.Add(new Case("ToList(Filter) page 3", filter, true, s => s.Products.Filter(Paged(3)),
            Terminal: s => Task.FromResult<object?>(s.Products.ToList(Paged(3)))));
        list.Add(new Case("ToListAsync(Filter) no page", filter, true, s => s.Products.Filter(Unpaged()),
            Terminal: async s => await s.Products.ToListAsync(Unpaged())));
        list.Add(new Case("ToListAsync(Filter) page 3", filter, true, s => s.Products.Filter(Paged(3)),
            Terminal: async s => await s.Products.ToListAsync(Paged(3))));
        list.Add(new Case("ToList(Filter) with Selects", filter, true, s => s.Products.Filter(WithSelects()),
            Terminal: s => Task.FromResult<object?>(s.Products.ToList(WithSelects()))));
        list.Add(new Case("ToListDynamic(Filter) with Selects", filter, true, s => s.Products.FilterDynamic(WithSelects()),
            Terminal: s => Task.FromResult<object?>(s.Products.ToListDynamic(WithSelects()))));
        list.Add(new Case("ToList(Filter) page 3 [workaround]", filter, true, s => s.Products.Filter(Unpaged()).Take(30),
            Terminal: s => Task.FromResult<object?>(FilterByTake(s.Products, Paged(3))),
            Oracle: s => Task.FromResult<object?>(s.Products.ToList(Paged(3)))));

        // ============================================================ group
        const string group = "Group";
        GroupBy ByCategory() => new()
        {
            Fields = new List<string> { "Category" },
            AggregateBy = new List<AggregateBy>
            {
                new() { Alias = "Cnt", Aggregator = Aggregator.Count },
                new() { Field = "Price", Alias = "Total", Aggregator = Aggregator.Sumation },
                new() { Field = "Price", Alias = "Avg", Aggregator = Aggregator.Average },
                new() { Field = "Price", Alias = "Low", Aggregator = Aggregator.Minimum },
                new() { Field = "Stock", Alias = "High", Aggregator = Aggregator.Maximum },
            }
        };
        list.Add(new Case("Group by one field, five aggregates", group, false, s => s.Products.Group(ByCategory())));
        list.Add(new Case("Group by two fields (Category, IsActive)", group, false, s => s.Products.Group(new GroupBy
        {
            Fields = new List<string> { "Category", "IsActive" },
            AggregateBy = new List<AggregateBy> { new() { Alias = "Cnt", Aggregator = Aggregator.Count } }
        })));
        list.Add(new Case("Group by enum with CountDistinct", group, false, s => s.Orders.Group(new GroupBy
        {
            Fields = new List<string> { "Status" },
            AggregateBy = new List<AggregateBy> { new() { Field = "CustomerId", Alias = "Buyers", Aggregator = Aggregator.CountDistinct } }
        })));
        list.Add(new Case("Group with FirstOrDefault", group, false, s => s.Employees.Group(new GroupBy
        {
            Fields = new List<string> { "Department" },
            AggregateBy = new List<AggregateBy> { new() { Field = "Level", Alias = "AnyLevel", Aggregator = Aggregator.FirstOrDefault } }
        })));

        // ============================================================ summary
        const string summary = "Summary";
        Summary Sum(PageBy? p) => new()
        {
            ConditionGroup = G(Connector.And, C("Price", DataType.Number, Operator.GreaterThan, "10")),
            GroupBy = ByCategory(),
            Having = G(Connector.And, C("Cnt", DataType.Number, Operator.GreaterThan, "50")),
            Orders = new List<OrderBy> { O(1, "Total", Direction.Descending) },
            Page = p
        };
        list.Add(new Case("Summary composable (Where, Having, Order)", summary, true, s => s.Products.Summary(Sum(null))));
        list.Add(new Case("ToList(Summary) no page", summary, true, s => s.Products.Summary(Sum(null)),
            Terminal: s => Task.FromResult<object?>(s.Products.ToList(Sum(null)))));
        list.Add(new Case("ToList(Summary) page 1 of 2", summary, true, s => s.Products.Summary(Sum(P(1, 2))),
            Terminal: s => Task.FromResult<object?>(s.Products.ToList(Sum(P(1, 2))))));
        list.Add(new Case("ToListAsync(Summary) page 2 of 2", summary, true, s => s.Products.Summary(Sum(P(2, 2))),
            Terminal: async s => await s.Products.ToListAsync(Sum(P(2, 2)))));
        list.Add(new Case("ToList(Summary) group by date year", summary, false, null,
            Terminal: s => Task.FromResult<object?>(s.Orders.ToList(new Summary
            {
                GroupBy = new GroupBy
                {
                    Fields = new List<string> { "OrderDate.Year" },
                    AggregateBy = new List<AggregateBy> { new() { Field = "TotalAmount", Alias = "Revenue", Aggregator = Aggregator.Sumation } }
                }
            }))));

        // ============================================================ segment
        const string segment = "Segment";
        Segment Seg(Intersection how) => new()
        {
            ConditionSets = new List<ConditionSet>
            {
                new() { Sort = 1, ConditionGroup = G(Connector.And, C("Category", DataType.Text, Operator.Equal, "Home")) },
                new() { Sort = 2, Intersection = how, ConditionGroup = G(Connector.And, C("Price", DataType.Number, Operator.GreaterThan, "500")) },
            },
            Orders = new List<OrderBy> { O(1, "Id") },
        };
        foreach (Intersection how in new[] { Intersection.Union, Intersection.Intersect, Intersection.Except })
        {
            Intersection h = how;
            list.Add(new Case($"Segment {h}", segment, true, s => ComposeSegment(s.Products, Seg(h)),
                Terminal: async s => await s.Products.ToListAsync(Seg(h))));
            list.Add(new Case($"Segment {h} [workaround]", segment, true, s => SegmentAsOnePredicate(s.Products, Seg(h)),
                Terminal: s => Task.FromResult<object?>(SegmentAsOnePredicate(s.Products, Seg(h)).ToList()),
                Oracle: async s => (await s.Products.ToListAsync(Seg(h))).Data));
        }

        // ============================================================ join
        const string join = "Join";
        Filter JoinFilter() => new()
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Type = JoinType.Inner, Target = "Customers", Alias = "cust",
                    On = new List<JoinCondition> { new() { LeftField = "CustomerId", RightField = "Id" } } }
            },
            ConditionGroup = G(Connector.And, C("cust.IsActive", DataType.Boolean, Operator.Equal, true)),
            Selects = new List<string> { "Id", "OrderNumber", "TotalAmount", "cust.FirstName", "cust.City" },
            Orders = new List<OrderBy> { O(1, "Id") },
        };
        list.Add(new Case("Join Orders -> Customers (ToListDynamic)", join, true,
            s => s.Orders.FilterDynamic(JoinFilter(), new Dictionary<string, IQueryable> { ["Customers"] = s.Customers }),
            Terminal: s => Task.FromResult<object?>(s.Orders.ToListDynamic(JoinFilter(), new Dictionary<string, IQueryable> { ["Customers"] = s.Customers }))));

        // Date literals reach the provider as DateTime.Parse calls it cannot translate. Each date case runs
        // a second time with those calls folded to constants first, beside the plain one.
        foreach (Case c in list.Where(x => x.Area == date || x.Name.StartsWith("Group three", StringComparison.Ordinal)).ToList())
        {
            Func<ISource, IQueryable> compose = c.Compose!;
            list.Insert(list.IndexOf(c) + 1, new Case(c.Name + " [workaround]", c.Area, c.Ordered,
                s => PartialEvaluator.Apply(compose(s)),
                Oracle: s => Task.FromResult<object?>(Rows(compose(s)))));
        }

        return list;
    }

    private static List<object?> Rows(IQueryable q)
    {
        var rows = new List<object?>();
        foreach (object? row in q)
        {
            rows.Add(row);
        }

        return rows;
    }

    // ---------------------------------------------------------------- spike-side workarounds (not the library)

    /// <summary>Paging without Skip: take the first pageNumber * pageSize rows, drop the earlier pages in memory.</summary>
    private static List<T> PageByTake<T>(IQueryable<T> ordered, PageBy page) =>
        ordered.Take(page.PageNumber * page.PageSize).ToList().Skip((page.PageNumber - 1) * page.PageSize).ToList();

    /// <summary>ToList(Filter) with the page applied by <see cref="PageByTake"/>; the count is the library's.</summary>
    private static FilterResult<T> FilterByTake<T>(IQueryable<T> query, Filter filter) where T : class
    {
        PageBy page = filter.Page!;
        Filter unpaged = filter.Clone();
        unpaged.Page = null;
        int total = query.Where(filter.ConditionGroup!).Count();
        return new FilterResult<T>
        {
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            PageCount = (int)Math.Ceiling((double)total / page.PageSize),
            TotalCount = total,
            Data = PageByTake(query.Filter(unpaged), page)
        };
    }

    /// <summary>What ToListAsync(Segment) composes, through the library's own composer (sets in Sort order).</summary>
    private static IQueryable<T> ComposeSegment<T>(IQueryable<T> query, Segment segment) where T : class
    {
        List<ConditionSet> sets = segment.ConditionSets.OrderBy(x => x.Sort).ToList();
        var compose = typeof(Extension).Assembly.GetType("DynamicWhere.ex.Source.SegmentComposer")!
            .GetMethod("Compose", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(typeof(T));
        IQueryable<T> combined;
        try
        {
            combined = (IQueryable<T>)compose.Invoke(null, new object[] { query, sets })!;
        }
        catch (System.Reflection.TargetInvocationException tie) when (tie.InnerException is not null)
        {
            throw tie.InnerException;
        }

        return combined.Filter(new Filter { Orders = segment.Orders, Page = segment.Page, Selects = segment.Selects });
    }

    /// <summary>
    /// Segment as one predicate: each set's condition read back from query.Where(group), combined with
    /// OR (Union), AND (Intersect) and AND NOT (Except) over a single row. No set operator reaches the provider.
    /// </summary>
    private static IQueryable<T> SegmentAsOnePredicate<T>(IQueryable<T> query, Segment segment) where T : class
    {
        List<ConditionSet> sets = segment.ConditionSets.OrderBy(x => x.Sort).ToList();
        ParameterExpression row = Expression.Parameter(typeof(T), "row");
        Expression? body = null;

        foreach (ConditionSet set in sets)
        {
            Expression predicate = PredicateOf(query.Where(set.ConditionGroup), row);
            body = body is null ? predicate : set.Intersection switch
            {
                Intersection.Union => Expression.OrElse(body, predicate),
                Intersection.Intersect => Expression.AndAlso(body, predicate),
                Intersection.Except => Expression.AndAlso(body, Expression.Not(predicate)),
                _ => body
            };
        }

        IQueryable<T> combined = query.Where(Expression.Lambda<Func<T, bool>>(body!, row));
        return combined.Filter(new Filter { Orders = segment.Orders, Page = segment.Page, Selects = segment.Selects });
    }

    private static Expression PredicateOf<T>(IQueryable<T> filtered, ParameterExpression row)
    {
        var call = (MethodCallExpression)filtered.Expression;
        var lambda = (LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand;
        return new Rebind(lambda.Parameters[0], row).Visit(lambda.Body);
    }

    private sealed class Rebind(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
