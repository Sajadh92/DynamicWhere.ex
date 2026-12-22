using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Dynamic.Core;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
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
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static DynamicWhere.Tests.Policies.DynamicJoinPolicyTests;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// <c>Join</c> as an extension of its own: a chain of clauses over joined rows, recorded and run as the
/// <see cref="Filter"/> or <see cref="Summary"/> carrying the same joins, with and without a policy.
/// </summary>
/// <remarks>
/// Most tests compare a chain with the request it stands for, on the same sources: the SQL, the rows, and under a
/// policy the refusal, the trace and the audit. A chain that agrees with its request inherits every test the request
/// already has.
/// </remarks>
public sealed class JoinedQueryTests : JoinHardeningModel
{
    public static TheoryData<DwTier> Tiers => new() { DwTier.Strict, DwTier.Convenience };

    private PolicyQueryable<T> Guard<T>(IQueryable<T> source, DwPolicyOptions options) where T : class =>
        source.ApplyPolicy(Caller(), options, Attributes());

    private static Condition Is(string field, Operator op, object value, DataType type = DataType.Number) => new()
    {
        Field = field,
        DataType = type,
        Operator = op,
        Values = new List<object> { value }
    };

    private static ConditionGroup AllOf(params Condition[] conditions) => Numbered(Connector.And, conditions);

    private static ConditionGroup AnyOf(params Condition[] conditions) => Numbered(Connector.Or, conditions);

    private static ConditionGroup Numbered(Connector connector, Condition[] conditions)
    {
        for (int i = 0; i < conditions.Length; i++)
        {
            conditions[i].Sort = i + 1;
        }

        return new ConditionGroup { Connector = connector, Conditions = conditions.ToList() };
    }

    private static List<OrderBy> By(params (string Field, Direction Direction)[] orders) =>
        orders.Select((order, index) => new OrderBy { Sort = index + 1, Field = order.Field, Direction = order.Direction })
            .ToList();

    private static PageBy Page(int number, int size) => new() { PageNumber = number, PageSize = size };

    private static List<string> Fields(params string[] fields) => fields.ToList();

    private static string Rows(IQueryable query) => Json(query.ToDynamicList());

    private static string Message(Action run) => Assert.Throws<LogicException>(run).Message;

    private Dictionary<string, IQueryable> Untracked() => new()
    {
        ["People"] = Data.People.AsNoTracking(),
        ["Departments"] = Data.Departments.AsNoTracking(),
        ["Badges"] = Data.Badges.AsNoTracking(),
        ["Staff"] = Data.Staff.AsNoTracking(),
        ["Shifts"] = Data.Shifts.AsNoTracking(),
        ["Parts"] = Data.Parts.AsNoTracking(),
        ["Lockers"] = Data.Lockers.AsNoTracking()
    };

    private Dictionary<string, IQueryable> InMemory() => new()
    {
        ["People"] = Data.People.AsNoTracking().ToList().AsQueryable(),
        ["Departments"] = Data.Departments.AsNoTracking().ToList().AsQueryable(),
        ["Badges"] = Data.Badges.AsNoTracking().ToList().AsQueryable(),
        ["Staff"] = Data.Staff.AsNoTracking().ToList().AsQueryable(),
        ["Shifts"] = Data.Shifts.AsNoTracking().ToList().AsQueryable(),
        ["Parts"] = Data.Parts.AsNoTracking().ToList().AsQueryable(),
        ["Lockers"] = Data.Lockers.AsNoTracking().ToList().AsQueryable()
    };

    // ------------------------------------------------------------- A. Same as the Filter form

    public static TheoryData<string> Shapes => new()
    {
        "inner", "left", "multi-hop", "self", "composite key", "and-or", "no page"
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_chain_reads_what_its_filter_reads_with_the_same_sql(string shape) => Shape(shape, inMemory: false);

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_chain_over_rows_in_memory_reads_what_its_filter_reads(string shape) => Shape(shape, inMemory: true);

    private void Shape(string shape, bool inMemory)
    {
        Dictionary<string, IQueryable> sources = inMemory ? InMemory() : Untracked();

        IQueryable<TRow> Root<TRow>(IQueryable<TRow> set) where TRow : class =>
            inMemory ? set.AsNoTracking().ToList().AsQueryable() : set.AsNoTracking();

        switch (shape)
        {
            case "inner":
                SameAsFilter(
                    Root(Data.Staff), sources,
                    new List<JoinBy> { Join("Departments", "department", "DepartmentId", "Id") },
                    AllOf(Is("department.Name", Operator.Equal, "HR", DataType.Text)),
                    By(("department.Name", Direction.Ascending), ("Id", Direction.Descending)),
                    Page(1, 4),
                    Fields("Name", "department.Name"), Fields("Id", "Name"), !inMemory);
                break;

            case "left":
                SameAsFilter(
                    Root(Data.People), sources,
                    new List<JoinBy> { Join("Badges", "badge", "BadgeId", "Id", JoinType.Left) },
                    AnyOf(Is("badge.Level", Operator.GreaterThan, 5), Is("Name", Operator.Equal, "P3", DataType.Text)),
                    By(("Id", Direction.Ascending)),
                    page: null,
                    Fields("Name", "badge.Code"), Fields("Name"), !inMemory);
                break;

            case "multi-hop":
                SameAsFilter(
                    Root(Data.Shifts), sources,
                    new List<JoinBy>
                    {
                        Join("Staff", "staff", "StaffId", "Id"),
                        Join("Departments", "department", "staff.DepartmentId", "Id", sort: 2)
                    },
                    AllOf(Is("department.Name", Operator.Equal, "IT", DataType.Text)),
                    By(("staff.Name", Direction.Descending), ("Id", Direction.Ascending)),
                    Page(2, 5),
                    Fields("Id", "staff.Name", "department.Name"), Fields("Id", "Hours"), !inMemory);
                break;

            case "self":
                SameAsFilter(
                    Root(Data.Staff), sources,
                    new List<JoinBy> { Join("Staff", "manager", "ManagerId", "Id", JoinType.Left) },
                    AllOf(Is("Bonus", Operator.LessThan, 6)),
                    By(("manager.Name", Direction.Ascending), ("Id", Direction.Ascending)),
                    Page(1, 10),
                    Fields("Name", "manager.Name"), Fields("Name"), !inMemory);
                break;

            case "composite key":
                JoinBy whole = Join("Parts", "other", "ShiftId", "ShiftId");

                whole.On.Add(new JoinCondition { LeftField = "Line", RightField = "Line" });

                SameAsFilter(
                    Root(Data.Parts), sources,
                    new List<JoinBy> { whole },
                    AllOf(Is("other.Minutes", Operator.Equal, 20)),
                    By(("ShiftId", Direction.Ascending), ("Line", Direction.Ascending)),
                    Page(1, 10),
                    Fields("ShiftId", "Line", "other.Minutes"), Fields("ShiftId", "Line"), !inMemory);
                break;

            case "and-or":
                ConditionGroup mixed = AllOf(Is("Bonus", Operator.GreaterThan, 2));

                mixed.SubConditionGroups.Add(AnyOf(
                    Is("department.Name", Operator.Equal, "HR", DataType.Text),
                    Is("Bonus", Operator.GreaterThan, 10)));

                SameAsFilter(
                    Root(Data.Staff), sources,
                    new List<JoinBy> { Join("Departments", "department", "DepartmentId", "Id", JoinType.Left) },
                    mixed,
                    By(("department.Name", Direction.Descending), ("Bonus", Direction.Ascending)),
                    Page(1, 20),
                    Fields("Bonus", "department"), Fields("Bonus"), !inMemory);
                break;

            default:
                SameAsFilter(
                    Root(Data.Lockers), sources,
                    new List<JoinBy> { Join("Shifts", "shift", "Id", "StaffId") },
                    where: null,
                    orders: null,
                    page: null,
                    Fields("Tag", "shift.Hours"), Fields("Tag", "Wing"), !inMemory);
                break;
        }
    }

    private static void SameAsFilter<T>(
        IQueryable<T> root,
        Dictionary<string, IQueryable> sources,
        List<JoinBy> joins,
        ConditionGroup? where,
        List<OrderBy>? orders,
        PageBy? page,
        List<string> fields,
        List<string> rootFields,
        bool sql)
        where T : class
    {
        Filter Request(List<string>? selects) =>
            new Filter { Joins = joins, ConditionGroup = where, Orders = orders, Page = page, Selects = selects }.Clone();

        JoinedQuery<T> Chain()
        {
            JoinedQuery<T> chain = root.Join(joins, sources);

            if (where is not null)
            {
                chain = chain.Where(where);
            }

            if (orders is not null)
            {
                chain = chain.Order(orders);
            }

            return page is null ? chain : chain.Page(page);
        }

        (IQueryable Expected, IQueryable Actual)[] queries =
        {
            (root.FilterDynamic(Request(fields), sources), Chain().SelectDynamic(fields)),
            (root.FilterDynamic(Request(fields), sources), Chain().FilterDynamic(new Filter { Selects = fields })),
            (root.Filter(Request(null), sources), Chain().SelectRoot()),
            (root.Filter(Request(rootFields), sources), Chain().Select(rootFields)),
            (root.Filter(Request(rootFields), sources), Chain().Filter(new Filter { Selects = rootFields }))
        };

        foreach ((IQueryable expected, IQueryable actual) in queries)
        {
            if (sql)
            {
                Assert.Equal(expected.ToQueryString(), actual.ToQueryString());
            }

            string rows = Rows(expected);

            Assert.NotEqual("[]", rows);
            Assert.Equal(rows, Rows(actual));
        }

        Assert.Equal(
            Json(root.ToListDynamic(Request(fields), sources, sql)),
            Json(Chain().ToListDynamic(new Filter { Selects = fields }, sql)));

        Assert.Equal(
            Json(root.ToList(Request(rootFields), sources, sql)),
            Json(Chain().ToList(new Filter { Selects = rootFields }, sql)));
    }

    private static Summary Headcount() => new()
    {
        GroupBy = new GroupBy
        {
            Fields = new List<string> { "department.Name" },
            AggregateBy = new List<AggregateBy>
            {
                new() { Aggregator = Aggregator.Count, Alias = "People" },
                new() { Field = "Bonus", Aggregator = Aggregator.Sumation, Alias = "Bonuses" }
            }
        },
        Having = AllOf(Is("People", Operator.GreaterThan, 1)),
        Orders = By(("Bonuses", Direction.Descending)),
        Page = Page(1, 5)
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_summary_with_having_reads_what_its_summary_reads(bool inMemory)
    {
        Dictionary<string, IQueryable> sources = inMemory ? InMemory() : Untracked();
        IQueryable<Staff> root = inMemory ? Data.Staff.AsNoTracking().ToList().AsQueryable() : Data.Staff.AsNoTracking();
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id", JoinType.Left);
        ConditionGroup where = AllOf(Is("Bonus", Operator.GreaterThan, 1));

        Summary Request(Summary summary)
        {
            Summary request = summary.Clone();

            request.Joins = new List<JoinBy> { join.Clone() };
            request.ConditionGroup = AllOf(Is("Bonus", Operator.GreaterThan, 1));

            return request;
        }

        JoinedQuery<Staff> chain = root.Join(join, sources).Where(where);
        Summary grouping = new() { GroupBy = Headcount().GroupBy };

        (IQueryable Expected, IQueryable Actual)[] queries =
        {
            (root.Summary(Request(Headcount()), sources), chain.Summary(Headcount())),
            (root.Summary(Request(grouping), sources), chain.Group(Headcount().GroupBy!))
        };

        foreach ((IQueryable expected, IQueryable actual) in queries)
        {
            if (!inMemory)
            {
                Assert.Equal(expected.ToQueryString(), actual.ToQueryString());
            }

            Assert.Equal(2, expected.ToDynamicList().Count);
            Assert.Equal(Rows(expected), Rows(actual));
        }

        Assert.Equal(
            Json(root.ToList(Request(Headcount()), sources, !inMemory)),
            Json(chain.ToList(Headcount(), !inMemory)));
    }

    [Fact]
    public async Task Every_asynchronous_ending_returns_what_its_request_returns()
    {
        Dictionary<string, IQueryable> sources = Untracked();
        IQueryable<Staff> root = Data.Staff.AsNoTracking();
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        CancellationToken none = CancellationToken.None;

        Filter Request() => new()
        {
            Joins = new List<JoinBy> { join.Clone() },
            ConditionGroup = AllOf(Is("department.Name", Operator.Equal, "IT", DataType.Text)),
            Orders = By(("Id", Direction.Descending)),
            Page = Page(1, 3),
            Selects = Fields("Name", "Bonus")
        };

        Summary Grouped()
        {
            Summary summary = Headcount();

            summary.Joins = new List<JoinBy> { join.Clone() };
            summary.ConditionGroup = AllOf(Is("department.Name", Operator.Equal, "IT", DataType.Text));

            return summary;
        }

        JoinedQuery<Staff> chain = root
            .Join(join, sources)
            .Where(Is("department.Name", Operator.Equal, "IT", DataType.Text))
            .Order(new OrderBy { Field = "Id", Direction = Direction.Descending })
            .Page(Page(1, 3));

        JoinedQuery<Staff> unpaged = root.Join(join, sources).Where(Is("department.Name", Operator.Equal, "IT", DataType.Text));
        Filter ending = new() { Selects = Fields("Name", "Bonus") };

        Assert.Equal(Json(await root.ToListAsync(Request(), sources)), Json(await chain.ToListAsync(ending)));
        Assert.Equal(Json(await root.ToListAsync(Request(), sources, none)), Json(await chain.ToListAsync(ending, none)));
        Assert.Equal(Json(await root.ToListAsync(Request(), sources, true, none)), Json(await chain.ToListAsync(ending, true, none)));

        Assert.Equal(Json(await root.ToListAsyncDynamic(Request(), sources)), Json(await chain.ToListAsyncDynamic(ending)));
        Assert.Equal(Json(await root.ToListAsyncDynamic(Request(), sources, none)), Json(await chain.ToListAsyncDynamic(ending, none)));
        Assert.Equal(
            Json(await root.ToListAsyncDynamic(Request(), sources, true, none)),
            Json(await chain.ToListAsyncDynamic(ending, true, none)));

        Assert.Equal(Json(await root.ToListAsync(Grouped(), sources)), Json(await unpaged.ToListAsync(Headcount())));
        Assert.Equal(Json(await root.ToListAsync(Grouped(), sources, none)), Json(await unpaged.ToListAsync(Headcount(), none)));
        Assert.Equal(
            Json(await root.ToListAsync(Grouped(), sources, true, none)),
            Json(await unpaged.ToListAsync(Headcount(), true, none)));

        // Under a policy as well, through every asynchronous ending of the guarded chain.
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Convenience))
            .Join(join, Sources())
            .Where(Is("department.Name", Operator.Equal, "IT", DataType.Text))
            .Order(new OrderBy { Field = "Id", Direction = Direction.Descending })
            .Page(Page(1, 3));

        PolicyJoinedQuery<Staff> guardedUnpaged = Guard(Data.Staff, Options(DwTier.Convenience))
            .Join(join, Sources())
            .Where(Is("department.Name", Operator.Equal, "IT", DataType.Text));

        PolicyQueryable<Staff> handle = Guard(Data.Staff, Options(DwTier.Convenience));

        Assert.Equal(Json(await handle.ToListAsync(Request(), Sources())), Json(await guarded.ToListAsync(ending)));
        Assert.Equal(Json(await handle.ToListAsync(Request(), Sources(), none)), Json(await guarded.ToListAsync(ending, none)));
        Assert.Equal(Json(await handle.ToListAsync(Request(), Sources(), true, none)), Json(await guarded.ToListAsync(ending, true, none)));
        Assert.Equal(Json(await handle.ToListAsyncDynamic(Request(), Sources())), Json(await guarded.ToListAsyncDynamic(ending)));
        Assert.Equal(Json(await handle.ToListAsyncDynamic(Request(), Sources(), none)), Json(await guarded.ToListAsyncDynamic(ending, none)));
        Assert.Equal(
            Json(await handle.ToListAsyncDynamic(Request(), Sources(), true, none)),
            Json(await guarded.ToListAsyncDynamic(ending, true, none)));

        Summary bonuses = new()
        {
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "department.Name" },
                AggregateBy = new List<AggregateBy> { new() { Field = "Bonus", Aggregator = Aggregator.Sumation, Alias = "Bonuses" } }
            }
        };

        Summary BonusesRequest()
        {
            Summary summary = bonuses.Clone();

            summary.Joins = new List<JoinBy> { join.Clone() };
            summary.ConditionGroup = AllOf(Is("department.Name", Operator.Equal, "IT", DataType.Text));

            return summary;
        }

        Assert.Equal(Json(await handle.ToListAsync(BonusesRequest(), Sources())), Json(await guardedUnpaged.ToListAsync(bonuses)));
        Assert.Equal(Json(await handle.ToListAsync(BonusesRequest(), Sources(), none)), Json(await guardedUnpaged.ToListAsync(bonuses, none)));
        Assert.Equal(
            Json(await handle.ToListAsync(BonusesRequest(), Sources(), true, none)),
            Json(await guardedUnpaged.ToListAsync(bonuses, true, none)));
    }

    // ------------------------------------------------------------- B1. Copies

    private static JoinBy Spaced() => new()
    {
        Sort = 1,
        Target = " departments ",
        Alias = " department ",
        On = new List<JoinCondition> { new() { LeftField = " departmentId ", RightField = " id " } }
    };

    [Fact]
    public void The_caller_s_objects_are_never_modified()
    {
        JoinBy join = Spaced();
        Condition condition = Is(" department.name ", Operator.Equal, "HR", DataType.Text);
        ConditionGroup where = AllOf(Is(" bonus ", Operator.GreaterThan, 1));
        List<OrderBy> orders = By((" department.name ", Direction.Ascending), (" id ", Direction.Descending));
        PageBy page = Page(1, 3);
        Filter ending = new() { Selects = Fields(" name ", " department.name ") };
        Summary summary = new()
        {
            GroupBy = new GroupBy
            {
                Fields = new List<string> { " department.name " },
                AggregateBy = new List<AggregateBy> { new() { Field = " bonus ", Aggregator = Aggregator.Sumation, Alias = "Bonuses" } }
            }
        };

        object[] given = { join, condition, where, orders, page, ending, summary };
        string before = Json(given);

        JoinedQuery<Staff> plain = Data.Staff.AsNoTracking().Join(join, Untracked()).Where(condition).Where(where);
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Convenience)).Join(join, Sources()).Where(condition).Where(where);

        Assert.Equal(3, plain.Order(orders).Page(page).ToListDynamic(ending).Data.Count);
        Assert.Equal(3, plain.Order(orders).Page(page).SelectDynamic(ending.Selects!).ToDynamicList().Count);
        Assert.Single(plain.ToList(summary).Data);
        Assert.Equal(3, guarded.Order(orders).Page(page).ToListDynamic(ending).Data.Count);
        Assert.Single(guarded.ToList(summary).Data);

        Assert.Equal(before, Json(given));
    }

    [Fact]
    public void An_edit_made_after_the_call_changes_nothing()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        ConditionGroup where = AllOf(Is("department.Name", Operator.Equal, "HR", DataType.Text));
        List<OrderBy> orders = By(("Id", Direction.Descending));
        PageBy page = Page(1, 3);
        Dictionary<string, IQueryable> sources = Sources();
        Filter ending = new() { Selects = Fields("Id", "department.Name") };

        JoinedQuery<Staff> plain = Data.Staff.AsNoTracking().Join(join, sources).Where(where).Order(orders).Page(page);
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Convenience))
            .Join(join, sources).Where(where).Order(orders).Page(page);

        string expected = Json(plain.ToListDynamic(ending).Data);
        string expectedGuarded = Json(guarded.ToListDynamic(ending).Data);

        Assert.Contains("\"Id\":12", expected);

        join.Alias = "other";
        join.On[0].LeftField = "Bonus";
        where.Conditions[0].Values[0] = "IT";
        where.Conditions.Add(Is("Id", Operator.Equal, 1));
        orders[0].Direction = Direction.Ascending;
        page.PageSize = 1;
        sources["Departments"] = Data.Departments.AsNoTracking().Where(department => department.Id == 0);

        Assert.Equal(expected, Json(plain.ToListDynamic(ending).Data));
        Assert.Equal(expectedGuarded, Json(guarded.ToListDynamic(ending).Data));
    }

    [Fact]
    public void One_joined_query_ends_as_a_list_and_as_a_summary_that_agree()
    {
        JoinedQuery<Staff> plain = Data.Staff.AsNoTracking()
            .Join(Join("Departments", "department", "DepartmentId", "Id"), Untracked())
            .Where(Is("Bonus", Operator.GreaterThan, 4));

        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict))
            .Join(Join("Departments", "department", "DepartmentId", "Id"), Sources())
            .Where(Is("Bonus", Operator.GreaterThan, 4));

        Summary counted = new()
        {
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "department.Name" },
                AggregateBy = new List<AggregateBy> { new() { Aggregator = Aggregator.Count, Alias = "People" } }
            },
            Orders = By(("department.Name", Direction.Ascending))
        };

        Filter named = new() { Selects = Fields("Name", "department.Name") };

        foreach ((FilterResult<dynamic> First, SummaryResult Totals, FilterResult<dynamic> Again) run in new[]
                 {
                     (plain.ToListDynamic(named), plain.ToList(counted), plain.ToListDynamic(named)),
                     (guarded.ToListDynamic(named), guarded.ToList(counted), guarded.ToListDynamic(named))
                 })
        {
            string rows = Json(run.First.Data);

            Assert.Equal(8, run.First.TotalCount);
            Assert.Equal(rows, Json(run.Again.Data));

            // Each department's count is the number of its rows in the list.
            Assert.Equal(4, rows.Split("\"Name\":\"HR\"").Length - 1);
            Assert.Equal(4, rows.Split("\"Name\":\"IT\"").Length - 1);
            Assert.Equal(
                "[{\"departmentName\":\"HR\",\"People\":4},{\"departmentName\":\"IT\",\"People\":4}]",
                Json(run.Totals.Data));
        }
    }

    // ------------------------------------------------------------- B2. Sources

    /// <summary>A host's dictionary that answers a key and refuses to be read any other way.</summary>
    private sealed class ExactKeysOnly : IReadOnlyDictionary<string, IQueryable>
    {
        private readonly Dictionary<string, IQueryable> _inner;

        public ExactKeysOnly(Dictionary<string, IQueryable> inner) => _inner = inner;

        public List<string> Asked { get; } = new();

        public bool TryGetValue(string key, [MaybeNullWhen(false)] out IQueryable value)
        {
            Asked.Add(key);

            return _inner.TryGetValue(key, out value);
        }

        public bool ContainsKey(string key)
        {
            Asked.Add(key);

            return _inner.ContainsKey(key);
        }

        public IQueryable this[string key] => throw new InvalidOperationException("read by index");

        public IEnumerable<string> Keys => throw new InvalidOperationException("keys enumerated");

        public IEnumerable<IQueryable> Values => throw new InvalidOperationException("values enumerated");

        public int Count => throw new InvalidOperationException("counted");

        public IEnumerator<KeyValuePair<string, IQueryable>> GetEnumerator() =>
            throw new InvalidOperationException("enumerated");

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void The_host_s_dictionary_is_asked_for_each_target_and_never_enumerated()
    {
        ExactKeysOnly plainSources = new(Untracked());
        ExactKeysOnly guardedSources = new(Sources());

        JoinBy department = Join("Departments", "department", "DepartmentId", "Id");
        JoinBy locker = Join(" Lockers ", "locker", "Name", "Tag", sort: 2);

        FilterResult<dynamic> plain = Data.Staff.AsNoTracking()
            .Join(department, plainSources)
            .Join(locker, plainSources)
            .Where(Is("locker.Wing", Operator.Equal, "East", DataType.Text))
            .ToListDynamic(new Filter { Selects = Fields("Name", "department.Name", "locker.Tag") });

        FilterResult<dynamic> guarded = Guard(Data.Staff, Options(DwTier.Strict))
            .Join(department, guardedSources)
            .Join(locker, guardedSources)
            .Where(Is("locker.Wing", Operator.Equal, "East", DataType.Text))
            .ToListDynamic(new Filter { Selects = Fields("Name", "department.Name", "locker.Tag") });

        Assert.Equal(6, plain.TotalCount);
        Assert.Equal(6, guarded.TotalCount);
        Assert.Equal(new[] { "Departments", "Lockers" }, plainSources.Asked);
        Assert.Equal(new[] { "Departments", "Lockers" }, guardedSources.Asked);
    }

    [Fact]
    public void A_target_is_one_query_for_the_whole_chain()
    {
        Dictionary<string, IQueryable> first = Sources();
        Dictionary<string, IQueryable> second = Sources(("Departments", Data.Departments.Where(department => department.Id > 0)));
        JoinBy department = Join("Departments", "department", "DepartmentId", "Id");
        JoinBy again = Join("departments", "other", "DepartmentId", "Id", sort: 2);

        Assert.Equal(
            "JoinSource[departments]MustBeOneQuery",
            Message(() => Data.Staff.Join(department, first).Join(again, second)));
        Assert.Equal(
            "JoinSource[departments]MustBeOneQuery",
            Message(() => Guard(Data.Staff, Options(DwTier.Strict)).Join(department, first).Join(again, second)));

        // The same query twice is one query, and a later call whose dictionary lacks the target reads the one taken.
        Assert.Equal(12, Data.Staff.Join(department, first).Join(again, first).ToListDynamic(new Filter()).TotalCount);
        Assert.Equal(12, Data.Staff.Join(department, first)
            .Join(again, new Dictionary<string, IQueryable>()).ToListDynamic(new Filter()).TotalCount);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_target_the_sources_lack_is_refused_as_the_filter_refuses_it(DwTier tier)
    {
        JoinBy unknown = Join("Nowhere", "gone", "DepartmentId", "Id");

        Assert.Equal("JoinTarget[Nowhere]NotFound", Message(() => Data.Staff.Join(unknown, Sources())));

        // Under a policy the call records it, and the request is judged when the chain ends.
        PolicyJoinedQuery<Staff> chain = Guard(Data.Staff, Options(tier)).Join(unknown, Sources());

        // A later call holding the target does not stand in for the one that lacked it.
        PolicyJoinedQuery<Staff> filled = chain.Join(
            Join("Nowhere", "again", "DepartmentId", "Id", sort: 2), Sources(("Nowhere", Data.Departments)));

        foreach (PolicyJoinedQuery<Staff> run in new[] { chain, filled })
        {
            if (tier == DwTier.Strict)
            {
                PolicyException refused = Assert.Throws<PolicyException>(() => run.ToListDynamic(new Filter()));

                Assert.Equal(PolicyErrorCode.JoinTargetDenied, refused.ErrorCode);
                Assert.Equal("*", refused.FieldPath);
            }
            else
            {
                Assert.Equal("JoinTarget[Nowhere]NotFound", Message(() => run.ToListDynamic(new Filter())));
            }
        }
    }

    // ------------------------------------------------------------- B3. Join order

    [Fact]
    public void A_later_join_follows_an_earlier_one_whatever_its_sort()
    {
        Dictionary<string, IQueryable> sources = Untracked();
        Filter request = Request(new List<JoinBy>
        {
            Join("Staff", "staff", "StaffId", "Id"),
            Join("Departments", "department", "staff.DepartmentId", "Id", sort: 2)
        }, "Id", "staff.Name", "department.Name");

        request.Orders = By(("Id", Direction.Ascending));

        string expected = Json(Data.Shifts.AsNoTracking().ToListDynamic(request, sources).Data);

        foreach ((int First, int Second) sorts in new[] { (5, 1), (int.MaxValue, int.MinValue), (1, 1), (int.MinValue, int.MaxValue) })
        {
            JoinedQuery<Shift> plain = Data.Shifts.AsNoTracking()
                .Join(Join("Staff", "staff", "StaffId", "Id", sort: sorts.First), sources)
                .Join(Join("Departments", "department", "staff.DepartmentId", "Id", sort: sorts.Second), sources);

            PolicyJoinedQuery<Shift> guarded = Guard(Data.Shifts, Options(DwTier.Strict))
                .Join(Join("Staff", "staff", "StaffId", "Id", sort: sorts.First), Sources())
                .Join(Join("Departments", "department", "staff.DepartmentId", "Id", sort: sorts.Second), Sources());

            Filter ending = new() { Selects = request.Selects, Orders = request.Orders };

            Assert.Equal(expected, Json(plain.ToListDynamic(ending).Data));
            Assert.Equal(72, guarded.ToListDynamic(ending).TotalCount);
        }
    }

    [Fact]
    public void Two_joins_of_one_call_sharing_a_sort_are_still_refused()
    {
        List<JoinBy> twins = new()
        {
            Join("Departments", "department", "DepartmentId", "Id", sort: 3),
            Join("Lockers", "locker", "Name", "Tag", sort: 3)
        };

        const string refused = "ListOfJoinsMustHasUniqueSortValue";

        Assert.Equal(refused, Message(() => Data.Staff.Join(twins, Sources())));
        Assert.Equal(refused, Message(() => Data.Staff.Join(Join("Grades", "grade", "Id", "Id"), Sources()).Join(twins, Sources())));
        Assert.Equal(refused, Message(() => Guard(Data.Staff, Options(DwTier.Strict))
            .Join(Join("Grades", "grade", "Id", "Id"), Sources()).Join(twins, Sources()).ToListDynamic(new Filter())));
    }

    // ------------------------------------------------------------- B4. Where

    private static ConditionGroup Recorded(params ConditionGroup[] groups)
    {
        JoinedRequest request = JoinedRequest.Of(new List<JoinBy>(), new Dictionary<string, IQueryable>());

        foreach (ConditionGroup group in groups)
        {
            request = request.Where(group);
        }

        return request.ToFilter(new Filter()).ConditionGroup!;
    }

    [Fact]
    public void One_group_stays_as_written_and_several_are_combined_by_and_without_nesting()
    {
        ConditionGroup alone = AnyOf(Is("Bonus", Operator.Equal, 1), Is("Bonus", Operator.Equal, 2));

        Assert.Equal(Json(alone), Json(Recorded(alone)));

        ConditionGroup twoAnds = AllOf(Is("Bonus", Operator.LessThan, 9), Is("Id", Operator.GreaterThan, 0));

        twoAnds.SubConditionGroups.Add(AnyOf(Is("Id", Operator.Equal, 3), Is("Id", Operator.Equal, 4)));

        ConditionGroup combined = Recorded(
            AllOf(Is("Bonus", Operator.GreaterThan, 1)),
            twoAnds,
            AnyOf(Is("Name", Operator.Equal, "S1", DataType.Text)),
            AnyOf(Is("Id", Operator.Equal, 1), Is("Id", Operator.Equal, 2)),
            new ConditionGroup { Conditions = null!, SubConditionGroups = null! });

        Assert.Equal(Connector.And, combined.Connector);
        Assert.Equal(new[] { "Bonus", "Bonus", "Id", "Name" }, combined.Conditions.Select(condition => condition.Field));
        Assert.Equal(new[] { 1, 2, 3, 4 }, combined.Conditions.Select(condition => condition.Sort));
        Assert.Equal(new[] { 1, 2 }, combined.SubConditionGroups.Select(group => group.Sort));
        Assert.All(combined.SubConditionGroups, group => Assert.Equal(Connector.Or, group.Connector));
        Assert.All(combined.SubConditionGroups, group => Assert.Empty(group.SubConditionGroups));
    }

    [Fact]
    public void Conditions_written_in_several_calls_all_hold()
    {
        JoinedQuery<Staff> plain = Data.Staff.AsNoTracking()
            .Join(Join("Departments", "department", "DepartmentId", "Id"), Untracked())
            .Where(Is("Bonus", Operator.GreaterThan, 3))
            .Where(AnyOf(Is("department.Name", Operator.Equal, "IT", DataType.Text), Is("Bonus", Operator.Equal, 4)))
            .Where(new ConditionGroup { Conditions = null!, SubConditionGroups = null! })
            .Where(Is("Bonus", Operator.LessThan, 10));

        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict))
            .Join(Join("Departments", "department", "DepartmentId", "Id"), Sources())
            .Where(Is("Bonus", Operator.GreaterThan, 3))
            .Where(AnyOf(Is("department.Name", Operator.Equal, "IT", DataType.Text), Is("Bonus", Operator.Equal, 4)))
            .Where(Is("Bonus", Operator.LessThan, 10));

        Filter ending = new() { Selects = Fields("Bonus"), Orders = By(("Bonus", Direction.Ascending)) };

        // IT holds the odd bonuses; 4 is let through by the second clause.
        Assert.Equal(new[] { 4, 5, 7, 9 }, plain.ToListDynamic(ending).Data.Select(row => (int)row.Bonus));
        Assert.Equal(new[] { 4, 5, 7, 9 }, guarded.ToListDynamic(ending).Data.Select(row => (int)row.Bonus));
    }

    [Fact]
    public void Conditions_sharing_a_sort_in_one_group_are_still_refused_once_combined()
    {
        ConditionGroup twins = AllOf(Is("Bonus", Operator.GreaterThan, 1), Is("Bonus", Operator.LessThan, 9));

        twins.Conditions[1].Sort = 1;

        string refused = ErrorCode.ConditionsUniqueSort;
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");

        Assert.Equal(refused, Message(() => Data.Staff.Join(join, Sources()).Where(Is("Id", Operator.GreaterThan, 0)).Where(twins)));
        Assert.Equal(refused, Message(() => Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources())
            .Where(Is("Id", Operator.GreaterThan, 0)).Where(twins).ToListDynamic(new Filter())));
        Assert.Equal(refused, Message(() => Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources())
            .Where(twins).ToListDynamic(new Filter { ConditionGroup = AllOf(Is("Id", Operator.GreaterThan, 0)) })));
    }

    // ------------------------------------------------------------- B5. Order

    [Fact]
    public void A_later_order_replaces_an_earlier_one_and_an_empty_one_changes_nothing()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        Filter ending = new() { Selects = Fields("Id") };

        foreach (Func<IReadOnlyList<int>> run in new Func<IReadOnlyList<int>>[]
                 {
                     () => Data.Staff.Join(join, Sources())
                         .Order(new OrderBy { Field = "Name" })
                         .Order(new OrderBy { Field = "Id", Direction = Direction.Descending })
                         .Order(new List<OrderBy>())
                         .Page(Page(1, 3)).ToListDynamic(ending).Data.Select(row => (int)row.Id).ToList(),
                     () => Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources())
                         .Order(new OrderBy { Field = "Name" })
                         .Order(new OrderBy { Field = "Id", Direction = Direction.Descending })
                         .Order(new List<OrderBy>())
                         .Page(Page(1, 3)).ToListDynamic(ending).Data.Select(row => (int)row.Id).ToList()
                 })
        {
            Assert.Equal(new[] { 12, 11, 10 }, run());
        }
    }

    // ------------------------------------------------------------- B6. Page is last

    [Fact]
    public void After_page_a_clause_is_refused_and_a_projection_is_not()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        Summary grouping = new() { GroupBy = new GroupBy { Fields = new List<string> { "department.Name" } } };
        ConditionGroup deep = new() { SubConditionGroups = { new ConditionGroup { SubConditionGroups = { AllOf(Is("Id", Operator.GreaterThan, 0)) } } } };
        ConditionGroup hollow = new() { SubConditionGroups = { new ConditionGroup { SubConditionGroups = { new ConditionGroup() } } } };

        JoinedQuery<Staff> plain = Data.Staff.AsNoTracking().Join(join, Untracked()).Page(Page(1, 4));
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources()).Page(Page(1, 4));

        Action[] refused =
        {
            () => plain.Join(Join("Lockers", "locker", "Name", "Tag", sort: 2), Untracked()),
            () => plain.Where(Is("Id", Operator.GreaterThan, 0)),
            () => plain.Where(AllOf(Is("Id", Operator.GreaterThan, 0))),
            () => plain.Order(new OrderBy { Field = "Id" }),
            () => plain.Order(new List<OrderBy>()),
            () => plain.Page(Page(2, 4)),
            () => plain.Group(grouping.GroupBy!),
            () => plain.Summary(grouping),
            () => plain.ToList(grouping),
            () => plain.ToListDynamic(new Filter { ConditionGroup = deep }),
            () => plain.ToListDynamic(new Filter { Orders = By(("Id", Direction.Ascending)) }),
            () => plain.ToListDynamic(new Filter { Page = Page(1, 2) }),
            () => plain.FilterDynamic(new Filter { ConditionGroup = deep }),
            () => guarded.Join(Join("Lockers", "locker", "Name", "Tag", sort: 2), Sources()),
            () => guarded.Where(Is("Id", Operator.GreaterThan, 0)),
            () => guarded.Where(AllOf(Is("Id", Operator.GreaterThan, 0))),
            () => guarded.Order(new OrderBy { Field = "Id" }),
            () => guarded.Order(new List<OrderBy>()),
            () => guarded.Page(Page(2, 4)),
            () => guarded.Group(grouping.GroupBy!),
            () => guarded.Summary(grouping),
            () => guarded.ToList(grouping),
            () => guarded.ToListDynamic(new Filter { ConditionGroup = deep }),
            () => guarded.ToListDynamic(new Filter { Orders = By(("Id", Direction.Ascending)) }),
            () => guarded.ToListDynamic(new Filter { Page = Page(1, 2) }),
            () => guarded.Filter(new Filter { ConditionGroup = deep })
        };

        foreach (Action run in refused)
        {
            Assert.Equal("JoinedQueryTakesNoClauseAfterPage", Message(run));
        }

        Assert.Equal(4, plain.SelectRoot().ToList().Count);
        Assert.Equal(4, plain.Select(Fields("Name")).ToList().Count);
        Assert.Equal(4, plain.SelectDynamic(Fields("Name", "department.Name")).ToDynamicList().Count);
        Assert.Equal(4, plain.ToListDynamic(new Filter { Selects = Fields("Name") }).Data.Count);
        Assert.Equal(4, plain.ToListDynamic(new Filter { ConditionGroup = hollow, Orders = new List<OrderBy>() }).Data.Count);
        Assert.Equal(4, guarded.SelectRoot().AsUnguardedQueryable().ToList().Count);
        Assert.Equal(4, guarded.Select(Fields("Name")).AsUnguardedQueryable().ToList().Count);
        Assert.Equal(4, guarded.ToListDynamic(new Filter { ConditionGroup = hollow, Orders = new List<OrderBy>() }).Data.Count);
    }

    [Fact]
    public async Task After_page_an_asynchronous_summary_is_refused()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        Summary grouping = new() { GroupBy = new GroupBy { Fields = new List<string> { "department.Name" } } };

        JoinedQuery<Staff> plain = Data.Staff.Join(join, Sources()).Page(Page(1, 4));
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources()).Page(Page(1, 4));

        foreach (Func<Task> run in new Func<Task>[]
                 {
                     () => plain.ToListAsync(grouping),
                     () => plain.ToListAsync(grouping, CancellationToken.None),
                     () => plain.ToListAsync(grouping, false, CancellationToken.None),
                     () => guarded.ToListAsync(grouping),
                     () => guarded.ToListAsync(grouping, CancellationToken.None),
                     () => guarded.ToListAsync(grouping, false, CancellationToken.None),
                     () => plain.ToListAsyncDynamic(new Filter { Page = Page(2, 2) }),
                     () => guarded.ToListAsync(new Filter { Orders = By(("Id", Direction.Ascending)) })
                 })
        {
            Assert.Equal("JoinedQueryTakesNoClauseAfterPage", (await Assert.ThrowsAsync<LogicException>(run)).Message);
        }
    }

    // ------------------------------------------------------------- B7, B8. Endings

    [Fact]
    public void A_filter_ending_the_chain_adds_its_conditions_and_brings_its_own_orders_and_page()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");

        JoinedQuery<Staff> plain = Data.Staff.AsNoTracking().Join(join, Untracked())
            .Where(Is("Bonus", Operator.GreaterThan, 3))
            .Order(new OrderBy { Field = "Bonus", Direction = Direction.Descending });

        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources())
            .Where(Is("Bonus", Operator.GreaterThan, 3))
            .Order(new OrderBy { Field = "Bonus", Direction = Direction.Descending });

        Filter narrower = new() { ConditionGroup = AllOf(Is("Bonus", Operator.LessThan, 8)), Selects = Fields("Bonus") };
        Filter reordered = new() { Selects = Fields("Bonus"), Orders = By(("Bonus", Direction.Ascending)), Page = Page(2, 2) };

        IEnumerable<int> Bonuses(FilterResult<dynamic> result) => result.Data.Select(row => (int)row.Bonus);

        Assert.Equal(new[] { 7, 6, 5, 4 }, Bonuses(plain.ToListDynamic(narrower)));
        Assert.Equal(new[] { 7, 6, 5, 4 }, Bonuses(guarded.ToListDynamic(narrower)));
        Assert.Equal(new[] { 6, 7 }, Bonuses(plain.ToListDynamic(reordered)));
        Assert.Equal(new[] { 6, 7 }, Bonuses(guarded.ToListDynamic(reordered)));

        // Without orders or a page of its own, the filter takes the chain's.
        Assert.Equal(new[] { 12, 11 }, Bonuses(plain.Page(Page(1, 2)).ToListDynamic(new Filter { Selects = Fields("Bonus") })));
        Assert.Equal(new[] { 12, 11 }, Bonuses(guarded.Page(Page(1, 2)).ToListDynamic(new Filter { Selects = Fields("Bonus") })));
        Assert.Equal(new[] { 12, 11 }, plain.Filter(new Filter { Page = Page(1, 2) }).Select(row => row.Bonus).ToList());
    }

    [Fact]
    public void A_summary_ending_the_chain_adds_its_conditions_and_leaves_the_row_orders_out()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        Summary counted = new()
        {
            ConditionGroup = AllOf(Is("Bonus", Operator.LessThan, 11)),
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "department.Name" },
                AggregateBy = new List<AggregateBy> { new() { Aggregator = Aggregator.Count, Alias = "People" } }
            },
            Orders = By(("department.Name", Direction.Ascending))
        };

        // An order on Bonus names no grouping key, and a summary carrying it would be refused.
        JoinedQuery<Staff> plain = Data.Staff.Join(join, Sources())
            .Where(Is("Bonus", Operator.GreaterThan, 6))
            .Order(new OrderBy { Field = "Bonus" });

        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources())
            .Where(Is("Bonus", Operator.GreaterThan, 6))
            .Order(new OrderBy { Field = "Bonus" });

        Assert.Equal("[{\"departmentName\":\"HR\",\"People\":2},{\"departmentName\":\"IT\",\"People\":2}]", Json(plain.ToList(counted).Data));
        Assert.Equal("[{\"departmentName\":\"HR\",\"People\":2},{\"departmentName\":\"IT\",\"People\":2}]", Json(guarded.ToList(counted).Data));
        Assert.Equal(2, plain.Group(counted.GroupBy!).ToDynamicList().Count);
    }

    // ------------------------------------------------------------- B9, B10. Joins only through Join

    [Fact]
    public void A_request_ending_the_chain_brings_no_joins_of_its_own()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        List<JoinBy> more = new() { Join("Lockers", "locker", "Name", "Tag", sort: 2) };
        Summary grouping = new() { Joins = more, GroupBy = new GroupBy { Fields = new List<string> { "Name" } } };

        JoinedQuery<Staff> plain = Data.Staff.Join(join, Sources());
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources());

        Action[] refused =
        {
            () => plain.ToListDynamic(new Filter { Joins = more }),
            () => plain.Filter(new Filter { Joins = more }),
            () => plain.FilterDynamic(new Filter { Joins = new List<JoinBy> { null! } }),
            () => plain.ToList(grouping),
            () => plain.Summary(grouping),
            () => guarded.ToListDynamic(new Filter { Joins = more }),
            () => guarded.ToList(new Filter { Joins = more }),
            () => guarded.ToList(grouping),
            () => guarded.Summary(grouping)
        };

        foreach (Action run in refused)
        {
            Assert.Equal("JoinedQueryTakesJoinsThroughJoin", Message(run));
        }

        Assert.Equal(12, plain.ToListDynamic(new Filter { Joins = new List<JoinBy>() }).TotalCount);
        Assert.Equal(12, guarded.ToListDynamic(new Filter { Joins = null }).TotalCount);
    }

    [Fact]
    public void An_empty_list_of_joins_runs_as_a_plain_query()
    {
        ConditionGroup where = AllOf(Is("Bonus", Operator.GreaterThan, 2));
        List<OrderBy> orders = By(("Name", Direction.Descending));
        PageBy page = Page(1, 5);
        Filter request = new() { ConditionGroup = where, Orders = orders, Page = page };

        JoinedQuery<Staff> chain = Data.Staff.AsNoTracking().Join(new List<JoinBy>(), Untracked())
            .Where(where).Order(orders).Page(page);

        Assert.Equal(Data.Staff.AsNoTracking().Filter(request.Clone()).ToQueryString(), chain.SelectRoot().ToQueryString());
        Assert.Equal(
            Json(Data.Staff.AsNoTracking().ToListDynamic(request.Clone()).Data),
            Json(chain.ToListDynamic(new Filter()).Data));

        // A clause the plain query refuses is refused at the call here too.
        Assert.Equal(
            Message(() => Data.Staff.Where(Is("Nope", Operator.Equal, 1))),
            Message(() => Data.Staff.Join(new List<JoinBy>(), Sources()).Where(Is("Nope", Operator.Equal, 1))));

        Assert.Equal(
            5,
            Guard(Data.Staff, Options(DwTier.Strict)).Join(new List<JoinBy>(), Sources())
                .Where(where).Order(orders).Page(page)
                .ToListDynamic(new Filter()).Data.Count);
    }

    // ------------------------------------------------------------- Null arguments

    [Fact]
    public void A_null_argument_is_refused_by_name()
    {
        IQueryable<Staff> staff = Data.Staff;
        Dictionary<string, IQueryable> sources = Sources();
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        PolicyQueryable<Staff> handle = Guard(staff, Options(DwTier.Strict));
        JoinedQuery<Staff> plain = staff.Join(join, sources);
        PolicyJoinedQuery<Staff> guarded = handle.Join(join, sources);

        (string Name, Action Run)[] calls =
        {
            ("query", () => ((IQueryable<Staff>)null!).Join(join, sources)),
            ("query", () => ((IQueryable<Staff>)null!).Join(new List<JoinBy>(), sources)),
            ("join", () => staff.Join((JoinBy)null!, sources)),
            ("joins", () => staff.Join((List<JoinBy>)null!, sources)),
            ("joinSources", () => staff.Join(join, null!)),
            ("joinSources", () => staff.Join(new List<JoinBy>(), null!)),
            ("join", () => handle.Join((JoinBy)null!, sources)),
            ("joins", () => handle.Join((List<JoinBy>)null!, sources)),
            ("joinSources", () => handle.Join(join, null!)),
            ("joinSources", () => handle.Join(new List<JoinBy>(), null!)),

            ("join", () => plain.Join((JoinBy)null!, sources)),
            ("joins", () => plain.Join((List<JoinBy>)null!, sources)),
            ("joinSources", () => plain.Join(join, null!)),
            ("condition", () => plain.Where((Condition)null!)),
            ("group", () => plain.Where((ConditionGroup)null!)),
            ("order", () => plain.Order((OrderBy)null!)),
            ("orders", () => plain.Order((List<OrderBy>)null!)),
            ("page", () => plain.Page(null!)),
            ("fields", () => plain.Select(null!)),
            ("fields", () => plain.SelectDynamic(null!)),
            ("groupBy", () => plain.Group(null!)),
            ("filter", () => plain.Filter(null!)),
            ("filter", () => plain.FilterDynamic(null!)),
            ("summary", () => plain.Summary(null!)),
            ("filter", () => plain.ToList((Filter)null!)),
            ("filter", () => plain.ToListDynamic(null!)),
            ("summary", () => plain.ToList((Summary)null!)),

            ("join", () => guarded.Join((JoinBy)null!, sources)),
            ("joins", () => guarded.Join((List<JoinBy>)null!, sources)),
            ("joinSources", () => guarded.Join(join, null!)),
            ("condition", () => guarded.Where((Condition)null!)),
            ("group", () => guarded.Where((ConditionGroup)null!)),
            ("order", () => guarded.Order((OrderBy)null!)),
            ("orders", () => guarded.Order((List<OrderBy>)null!)),
            ("page", () => guarded.Page(null!)),
            ("fields", () => guarded.Select(null!)),
            ("fields", () => guarded.SelectDynamic(null!)),
            ("groupBy", () => guarded.Group(null!)),
            ("filter", () => guarded.Filter(null!)),
            ("filter", () => guarded.FilterDynamic(null!)),
            ("summary", () => guarded.Summary(null!)),
            ("filter", () => guarded.ToList((Filter)null!)),
            ("filter", () => guarded.ToListDynamic(null!)),
            ("summary", () => guarded.ToList((Summary)null!))
        };

        foreach ((string name, Action run) in calls)
        {
            Assert.Equal(name, Assert.Throws<ArgumentNullException>(run).ParamName);
        }
    }

    [Fact]
    public async Task A_null_argument_to_an_asynchronous_ending_is_refused_by_name()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        JoinedQuery<Staff> plain = Data.Staff.Join(join, Sources());
        PolicyJoinedQuery<Staff> guarded = Guard(Data.Staff, Options(DwTier.Strict)).Join(join, Sources());
        CancellationToken none = CancellationToken.None;

        (string Name, Func<Task> Run)[] calls =
        {
            ("filter", () => plain.ToListAsync((Filter)null!)),
            ("filter", () => plain.ToListAsync((Filter)null!, none)),
            ("filter", () => plain.ToListAsync((Filter)null!, true, none)),
            ("filter", () => plain.ToListAsyncDynamic(null!)),
            ("filter", () => plain.ToListAsyncDynamic(null!, none)),
            ("filter", () => plain.ToListAsyncDynamic(null!, true, none)),
            ("summary", () => plain.ToListAsync((Summary)null!)),
            ("summary", () => plain.ToListAsync((Summary)null!, none)),
            ("summary", () => plain.ToListAsync((Summary)null!, true, none)),
            ("filter", () => guarded.ToListAsync((Filter)null!)),
            ("filter", () => guarded.ToListAsync((Filter)null!, none)),
            ("filter", () => guarded.ToListAsync((Filter)null!, true, none)),
            ("filter", () => guarded.ToListAsyncDynamic(null!)),
            ("filter", () => guarded.ToListAsyncDynamic(null!, none)),
            ("filter", () => guarded.ToListAsyncDynamic(null!, true, none)),
            ("summary", () => guarded.ToListAsync((Summary)null!)),
            ("summary", () => guarded.ToListAsync((Summary)null!, none)),
            ("summary", () => guarded.ToListAsync((Summary)null!, true, none))
        };

        foreach ((string name, Func<Task> run) in calls)
        {
            Assert.Equal(name, (await Assert.ThrowsAsync<ArgumentNullException>(run)).ParamName);
        }
    }

    // ------------------------------------------------------------- C. Refused at the call without a policy

    [Fact]
    public void Without_a_policy_a_bad_clause_is_refused_where_it_is_written_as_its_filter_refuses_it()
    {
        JoinBy join = Join("Departments", "department", "DepartmentId", "Id");
        JoinedQuery<Staff> chain = Data.Staff.Join(join, Sources());

        string Filtered(Filter request)
        {
            request.Joins = new List<JoinBy> { join.Clone() };

            return Message(() => Data.Staff.ToListDynamic(request, Sources()));
        }

        (string Expected, Action AtTheCall)[] cases =
        {
            (Filtered(new Filter { ConditionGroup = AllOf(Is("Nope", Operator.Equal, 1)) }),
                () => chain.Where(Is("Nope", Operator.Equal, 1))),
            (Filtered(new Filter { ConditionGroup = AllOf(Is("nope.Name", Operator.Equal, "x", DataType.Text)) }),
                () => chain.Where(Is("nope.Name", Operator.Equal, "x", DataType.Text))),
            (Filtered(new Filter { ConditionGroup = AllOf(Is("department.Nope", Operator.Equal, 1)) }),
                () => chain.Where(AllOf(Is("department.Nope", Operator.Equal, 1)))),
            (Filtered(new Filter { ConditionGroup = AllOf(Is("department.Id", Operator.Equal, "abc")) }),
                () => chain.Where(Is("department.Id", Operator.Equal, "abc"))),
            (Filtered(new Filter { Orders = By(("department.Nope", Direction.Ascending)) }),
                () => chain.Order(new OrderBy { Field = "department.Nope" })),
            (Filtered(new Filter { Orders = By(("department", Direction.Ascending)) }),
                () => chain.Order(By(("department", Direction.Ascending)))),
            (Filtered(new Filter { Page = Page(0, 5) }), () => chain.Page(Page(0, 5))),
            (Filtered(new Filter { Page = Page(1, 0) }), () => chain.Page(Page(1, 0))),
            ("JoinTarget[Nowhere]NotFound", () => chain.Join(Join("Nowhere", "gone", "Id", "Id", sort: 2), Sources())),
            ("JoinAlias[department]MustBeUnique", () => chain.Join(Join("Lockers", "department", "Name", "Tag", sort: 2), Sources())),
            ("JoinMustHasAtLeastOneOnCondition",
                () => chain.Join(new JoinBy { Sort = 2, Target = "Lockers", Alias = "locker" }, Sources())),
            ("JoinKeyTypes[department.Name:String]And[Id:Int32]AreIncompatible",
                () => chain.Join(Join("Lockers", "locker", "department.Name", "Id", sort: 2), Sources()))
        };

        foreach ((string expected, Action atTheCall) in cases)
        {
            Assert.Equal(expected, Message(atTheCall));
        }

        // An alias joined later is no alias yet.
        Assert.Throws<LogicException>(() => chain.Where(Is("locker.Wing", Operator.Equal, "East", DataType.Text)));
        Assert.Equal(
            6,
            chain.Join(Join("Lockers", "locker", "Name", "Tag", sort: 2), Sources())
                .Where(Is("locker.Wing", Operator.Equal, "East", DataType.Text))
                .ToListDynamic(new Filter()).TotalCount);
    }

    [Fact]
    public void Without_a_policy_a_type_requiring_one_is_refused_at_the_join()
    {
        JoinBy payslips = Join("Payslips", "slip", "Id", "Id");

        Action[] refused =
        {
            () => Data.Payslips.Join(Join("Departments", "department", "Id", "Id"), Sources()),
            () => Data.Payslips.Join(new List<JoinBy>(), Sources()),
            () => Data.Staff.Join(payslips, Sources()),
            () => Data.Staff.Join(Join("Departments", "department", "DepartmentId", "Id"), Sources()).Join(payslips, Sources())
        };

        foreach (Action run in refused)
        {
            Assert.Equal(PolicyErrorCode.PolicyRequired, Assert.Throws<PolicyException>(run).ErrorCode);
        }
    }

    [Fact]
    public void Under_a_policy_nothing_is_judged_until_the_chain_ends()
    {
        PolicyJoinedQuery<Staff> chain = Guard(Data.Staff, Options(DwTier.Strict))
            .Join(Join("Nowhere", "gone", "Id", "Id"), Sources())
            .Where(Is("gone.Secret", Operator.Equal, 1))
            .Order(new OrderBy { Field = "DeniedKey" })
            .Page(Page(0, 100000));

        Assert.Null(chain.LastTrace);
        Assert.Throws<PolicyException>(() => chain.ToListDynamic(new Filter()));
        Assert.NotNull(chain.LastTrace);
    }

    // ------------------------------------------------------------- D. Under a policy, as the Filter form

    private sealed record Outcome(string Result, string? Code, string? FieldPath, string? AuditPath, string Decisions, int Audits);

    private Outcome Observe<TRoot>(IQueryable<TRoot> root, DwPolicyOptions options, Func<PolicyQueryable<TRoot>, object?> run)
        where TRoot : class
    {
        DwPolicyContext caller = Caller();
        PolicyQueryable<TRoot> handle = root.ApplyPolicy(caller, options, Attributes());
        string result;
        string? code = null, fieldPath = null, auditPath = null;

        try
        {
            result = Shown(run(handle));
        }
        catch (PolicyException refusal)
        {
            result = "refused";
            code = refusal.ErrorCode.ToString();
            fieldPath = refusal.FieldPath;
            auditPath = refusal.AuditPath;
        }
        catch (LogicException refusal)
        {
            result = refusal.Message;
        }

        string decisions = string.Join(
            " | ",
            (handle.LastTrace?.Decisions ?? Array.Empty<PolicyDecision>())
                .Select(decision => $"{decision.FieldPath} {decision.Feature} {decision.Action} {decision.Reason}"));

        return new Outcome(result, code, fieldPath, auditPath, decisions, caller.TakeAuditEvents().Length);
    }

    private static string Shown(object? value)
    {
        // A guarded handle is read through its way out, which is the query the handle holds.
        if (value?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(PolicyQueryable<>))
        {
            value = type.GetMethod(nameof(PolicyQueryable<Staff>.AsUnguardedQueryable))!.Invoke(value, null);
        }

        return value is IQueryable query ? Rows(query) : Json(value);
    }

    /// <summary>Runs a chain and the request it stands for on fresh handles, and asserts they come out alike.</summary>
    private Outcome Alike<TRoot>(
        IQueryable<TRoot> root,
        DwPolicyOptions options,
        Func<PolicyQueryable<TRoot>, object?> chain,
        Func<PolicyQueryable<TRoot>, object?> request)
        where TRoot : class
    {
        Outcome expected = Observe(root, options, request);
        Outcome actual = Observe(root, options, chain);

        Assert.Equal(expected, actual);

        return actual;
    }

    private static DwPolicyOptions Audited(DwTier tier, int floor = 1, bool dryRun = false)
    {
        DwPolicyOptions options = Options(tier, floor, dryRun: dryRun);

        options.AuditRefusals = true;

        return options;
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_forced_predicate_on_the_joined_source_scopes_it_as_in_the_filter(DwTier tier)
    {
        Dictionary<string, IQueryable> sources = Sources(("Invoices", Data.Invoices));
        JoinBy invoices = Join("Invoices", "invoice", "Id", "DepartmentId");

        Outcome outcome = Alike(
            Data.Departments,
            Audited(tier),
            handle => handle.Join(invoices, sources).Order(new OrderBy { Field = "invoice.Number" })
                .ToListDynamic(new Filter { Selects = Fields("Name", "invoice.Number") }),
            handle => handle.ToListDynamic(
                new Filter
                {
                    Joins = new List<JoinBy> { invoices },
                    Orders = By(("invoice.Number", Direction.Ascending)),
                    Selects = Fields("Name", "invoice.Number")
                },
                sources));

        Assert.Contains("\"N5\"", outcome.Result);
        Assert.DoesNotContain("\"N6\"", outcome.Result);
        Assert.DoesNotContain("\"N8\"", outcome.Result);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_masked_field_comes_back_masked_as_in_the_filter(DwTier tier)
    {
        JoinBy staff = Join("Staff", "staff", "Id", "DepartmentId");

        Outcome outcome = Alike(
            Data.Departments,
            Audited(tier),
            handle => handle.Join(staff, Sources()).Where(Is("staff.Bonus", Operator.LessThan, 5))
                .ToListDynamic(new Filter { Selects = Fields("Name", "staff.MaskedKey") }),
            handle => handle.ToListDynamic(
                new Filter
                {
                    Joins = new List<JoinBy> { staff },
                    ConditionGroup = AllOf(Is("staff.Bonus", Operator.LessThan, 5)),
                    Selects = Fields("Name", "staff.MaskedKey")
                },
                Sources()));

        Assert.Contains("***", outcome.Result);
        Assert.DoesNotContain("\"M2\"", outcome.Result);
    }

    public static TheoryData<DwTier, string> Refusals
    {
        get
        {
            TheoryData<DwTier, string> data = new();

            foreach (DwTier tier in new[] { DwTier.Strict, DwTier.Convenience })
            {
                foreach (string shape in new[]
                         {
                             "no-join key", "closed type", "denied where", "denied joined where", "denied order",
                             "unknown target", "many to many", "max joins", "max conditions"
                         })
                {
                    data.Add(tier, shape);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public void A_request_the_policy_refuses_is_refused_alike_through_the_chain(DwTier tier, string shape)
    {
        DwPolicyOptions options = Audited(tier);
        JoinBy department = Join("Departments", "department", "DepartmentId", "Id");
        JoinBy locker = Join("Lockers", "locker", "Name", "Tag", sort: 2);
        Filter named = new() { Selects = Fields("Name") };

        Filter Request(List<JoinBy> joins, ConditionGroup? where = null, List<OrderBy>? orders = null) => new()
        {
            Joins = joins,
            ConditionGroup = where,
            Orders = orders,
            Selects = Fields("Name")
        };

        (Func<PolicyQueryable<Staff>, object?> Chain, Func<PolicyQueryable<Staff>, object?> Filter) run = shape switch
        {
            "no-join key" => (
                handle => handle.Join(Join("Grades", "grade", "NoJoinKey", "Id"), Sources()).ToListDynamic(named),
                handle => handle.ToListDynamic(Request(new() { Join("Grades", "grade", "NoJoinKey", "Id") }), Sources())),
            "closed type" => (
                handle => handle.Join(Join("Payslips", "slip", "Id", "Id"), Sources()).ToListDynamic(named),
                handle => handle.ToListDynamic(Request(new() { Join("Payslips", "slip", "Id", "Id") }), Sources())),
            "denied where" => (
                handle => handle.Join(department, Sources()).Where(Is("DeniedKey", Operator.Equal, 1)).ToListDynamic(named),
                handle => handle.ToListDynamic(Request(new() { department }, AllOf(Is("DeniedKey", Operator.Equal, 1))), Sources())),
            "denied joined where" => (
                handle => handle.Join(department, Sources()).Where(Is("department.Budget", Operator.Equal, "x", DataType.Text))
                    .ToListDynamic(named),
                handle => handle.ToListDynamic(
                    Request(new() { department }, AllOf(Is("department.Budget", Operator.Equal, "x", DataType.Text))), Sources())),
            "denied order" => (
                handle => handle.Join(department, Sources()).Order(new OrderBy { Field = "department.Budget" }).ToListDynamic(named),
                handle => handle.ToListDynamic(
                    Request(new() { department }, orders: By(("department.Budget", Direction.Ascending))), Sources())),
            "unknown target" => (
                handle => handle.Join(Join("Nowhere", "gone", "Id", "Id"), Sources()).ToListDynamic(named),
                handle => handle.ToListDynamic(Request(new() { Join("Nowhere", "gone", "Id", "Id") }), Sources())),
            "many to many" => (
                handle => handle.Join(Join("Staff", "peer", "DepartmentId", "DepartmentId"), Sources()).ToListDynamic(named),
                handle => handle.ToListDynamic(Request(new() { Join("Staff", "peer", "DepartmentId", "DepartmentId") }), Sources())),
            "max joins" => (
                handle => handle.Join(department, Sources()).Join(locker, Sources()).ToListDynamic(named),
                handle => handle.ToListDynamic(Request(new() { department, locker }), Sources())),
            _ => (
                handle => handle.Join(department, Sources())
                    .Where(Is("Bonus", Operator.GreaterThan, 1))
                    .Where(Is("Bonus", Operator.LessThan, 9))
                    .Where(Is("Id", Operator.GreaterThan, 0))
                    .ToListDynamic(named),
                handle => handle.ToListDynamic(
                    Request(new() { department }, AllOf(
                        Is("Bonus", Operator.GreaterThan, 1), Is("Bonus", Operator.LessThan, 9), Is("Id", Operator.GreaterThan, 0))),
                    Sources()))
        };

        options.Caps.MaxJoins = shape == "max joins" ? 1 : options.Caps.MaxJoins;
        options.Caps.MaxConditions = shape == "max conditions" ? 2 : options.Caps.MaxConditions;

        Outcome outcome = Alike(Data.Staff, options, run.Chain, run.Filter);

        // A convenience tier drops an order it refuses; everything else here is refused in both tiers.
        if (shape == "denied order" && tier == DwTier.Convenience)
        {
            Assert.Null(outcome.Code);
            Assert.Contains("Dropped", outcome.Decisions);
        }
        else if (shape == "unknown target" && tier == DwTier.Convenience)
        {
            Assert.Equal("JoinTarget[Nowhere]NotFound", outcome.Result);
        }
        else
        {
            Assert.Equal("refused", outcome.Result);
            Assert.Equal(1, outcome.Audits);
        }
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_chain_of_plain_conditions_grows_no_deeper(DwTier tier)
    {
        DwPolicyOptions options = Audited(tier);

        options.Caps.MaxConditionDepth = 1;

        JoinBy department = Join("Departments", "department", "DepartmentId", "Id");

        Outcome outcome = Alike(
            Data.Staff,
            options,
            handle => handle.Join(department, Sources())
                .Where(Is("Bonus", Operator.GreaterThan, 1))
                .Where(AllOf(Is("Bonus", Operator.LessThan, 9)))
                .Where(AnyOf(Is("department.Name", Operator.Equal, "IT", DataType.Text)))
                .ToListDynamic(new Filter { Selects = Fields("Bonus") }),
            handle => handle.ToListDynamic(
                new Filter
                {
                    Joins = new List<JoinBy> { department },
                    ConditionGroup = AllOf(
                        Is("Bonus", Operator.GreaterThan, 1),
                        Is("Bonus", Operator.LessThan, 9),
                        Is("department.Name", Operator.Equal, "IT", DataType.Text)),
                    Selects = Fields("Bonus")
                },
                Sources()));

        Assert.Null(outcome.Code);
        Assert.Contains("\"Bonus\":3", outcome.Result);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_value_transformed_on_the_way_out_refuses_a_query_handed_back_naming_the_method_called(DwTier tier)
    {
        JoinBy staff = Join("Staff", "staff", "Id", "DepartmentId");
        GroupBy byName = new() { Fields = new List<string> { "staff.Name" } };
        PolicyException? selected = null, grouped = null;

        Alike(
            Data.Departments,
            Audited(tier),
            handle =>
            {
                selected = Assert.Throws<PolicyException>(() => handle.Join(staff, Sources()).SelectDynamic(Fields("Name", "staff.Name")));

                throw selected;
            },
            handle => handle.FilterDynamic(
                new Filter { Joins = new List<JoinBy> { staff }, Selects = Fields("Name", "staff.Name") }, Sources()));

        Alike(
            Data.Departments,
            Audited(tier),
            handle =>
            {
                grouped = Assert.Throws<PolicyException>(() => handle.Join(staff, Sources()).Group(byName));

                throw grouped;
            },
            handle => handle.Summary(new Summary { Joins = new List<JoinBy> { staff }, GroupBy = byName }, Sources()));

        Assert.Equal(PolicyErrorCode.TransformRequiresMaterialization, selected!.ErrorCode);
        Assert.Equal(PolicyErrorCode.TransformRequiresMaterialization, grouped!.ErrorCode);
        Assert.StartsWith("SelectDynamic returns a query", selected.SourceOrigin);
        Assert.StartsWith("Group returns a query", grouped.SourceOrigin);
        Assert.Contains("Use ToListDynamic", selected.SourceOrigin);
        Assert.Contains("Use ToList(Summary)", grouped.SourceOrigin);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_group_is_held_to_the_floor_without_its_size_column(DwTier tier)
    {
        GroupBy byWing = new()
        {
            Fields = new List<string> { "Wing" },
            AggregateBy = new List<AggregateBy> { new() { Field = "shift.Hours", Aggregator = Aggregator.Maximum, Alias = "Top" } }
        };

        GroupBy byTag = new()
        {
            Fields = new List<string> { "Tag" },
            AggregateBy = new List<AggregateBy> { new() { Field = "shift.Hours", Aggregator = Aggregator.Maximum, Alias = "Top" } }
        };

        JoinBy shifts = Join("Shifts", "shift", "Id", "StaffId");

        foreach (GroupBy grouping in new[] { byWing, byTag })
        {
            Outcome outcome = Alike(
                Data.Lockers,
                Audited(tier, floor: 5),
                handle => handle.Join(shifts, Sources()).Group(grouping),
                handle => handle.Summary(new Summary { Joins = new List<JoinBy> { shifts }, GroupBy = grouping }, Sources()));

            Assert.DoesNotContain(GroupFloor.SizeAlias, outcome.Result);
            Assert.Equal(grouping == byWing ? 2 : 0, System.Text.Json.JsonDocument.Parse(outcome.Result).RootElement.GetArrayLength());
        }
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void The_default_page_holds_a_projection_and_not_a_grouping(DwTier tier)
    {
        DwPolicyOptions options = Audited(tier);

        options.Caps.DefaultPageSize = 2;

        // Neither side transforms a value, so a query handed back is not refused for it.
        JoinBy shifts = Join("Shifts", "shift", "Id", "StaffId");
        GroupBy byTag = new() { Fields = new List<string> { "Tag" } };

        Outcome root = Alike(
            Data.Lockers,
            options,
            handle => handle.Join(shifts, Sources()).SelectRoot(),
            handle => handle.Filter(new Filter { Joins = new List<JoinBy> { shifts } }, Sources()));

        Outcome named = Alike(
            Data.Lockers,
            options,
            handle => handle.Join(shifts, Sources()).Select(Fields("Tag")),
            handle => handle.Filter(new Filter { Joins = new List<JoinBy> { shifts }, Selects = Fields("Tag") }, Sources()));

        Outcome grouped = Observe(Data.Lockers, options, handle => handle.Join(shifts, Sources()).Group(byTag));
        Outcome summarized = Observe(
            Data.Lockers, options,
            handle => handle.Summary(new Summary { Joins = new List<JoinBy> { shifts }, GroupBy = byTag }, Sources()));

        int Count(Outcome outcome) => System.Text.Json.JsonDocument.Parse(outcome.Result).RootElement.GetArrayLength();

        Assert.Equal(2, Count(root));
        Assert.Equal(2, Count(named));
        Assert.Equal(2, Count(summarized));
        Assert.Equal(12, Count(grouped));
        Assert.Equal(summarized.Decisions, grouped.Decisions);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_type_s_default_order_applies_as_in_the_filter(DwTier tier)
    {
        JoinBy lockers = Join("Lockers", "locker", "Id", "Id");
        string? chained = null, filtered = null;

        Alike(
            Data.Teams,
            Audited(tier),
            handle =>
            {
                PolicyQueryable<Team> rows = handle.Join(lockers, Sources()).SelectRoot();

                chained = rows.AsUnguardedQueryable().ToQueryString();

                return rows;
            },
            handle =>
            {
                PolicyQueryable<Team> rows = handle.Filter(new Filter { Joins = new List<JoinBy> { lockers } }, Sources());

                filtered = rows.AsUnguardedQueryable().ToQueryString();

                return rows;
            });

        Assert.Equal(filtered, chained);
        Assert.Matches("ORDER BY \"t\".\"Name\", \"t\".\"Id\"", chained);
    }

    [Fact]
    public void A_dry_run_records_and_runs_what_the_filter_would_have_refused()
    {
        JoinBy peers = Join("Staff", "peer", "DepartmentId", "DepartmentId");

        Outcome outcome = Alike(
            Data.Staff,
            Audited(DwTier.Strict, dryRun: true),
            handle => handle.Join(peers, Sources()).ToListDynamic(new Filter { Selects = Fields("Name", "peer.Name") }),
            handle => handle.ToListDynamic(
                new Filter { Joins = new List<JoinBy> { peers }, Selects = Fields("Name", "peer.Name") }, Sources()));

        Assert.Null(outcome.Code);
        Assert.Contains("AllowManyToManyJoins", outcome.Decisions);
        Assert.Equal(72, System.Text.Json.JsonDocument.Parse(outcome.Result).RootElement.GetProperty("TotalCount").GetInt32());
    }

    // ------------------------------------------------------------- E. Surface

    [Fact]
    public void Every_method_of_a_joined_query_has_a_guarded_counterpart_with_the_same_parameters()
    {
        static IEnumerable<string> Signatures(Type type) => type
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => $"{method.Name}({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType))})");

        List<string> plain = Signatures(typeof(JoinedQuery<Staff>)).ToList();

        Assert.Equal(26, plain.Count);
        Assert.Empty(plain.Except(Signatures(typeof(PolicyJoinedQuery<Staff>))));
    }

    [Fact]
    public void Every_extension_method_has_a_counterpart_on_a_joined_query()
    {
        // The methods that start from a dictionary of sources come before any typed query or join chain
        // exists. They are left out by what they extend rather than by name, so a method added beside
        // them on a typed query is still held to having a counterpart here.
        HashSet<string> unguarded = typeof(Extension)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.DeclaringType == typeof(Extension))
            .Where(method => method.GetParameters()[0].ParameterType != typeof(IReadOnlyDictionary<string, IQueryable>))
            .Select(method => method.Name)
            .ToHashSet(StringComparer.Ordinal);

        HashSet<string> joined = typeof(JoinedQuery<Staff>)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(method => method.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("Join", unguarded);
        Assert.Empty(unguarded.Except(joined));
    }
}

/// <summary>
/// A joined query over a source the policy scopes by the caller, masks and audits, on the model of
/// <see cref="DynamicJoinPolicyTests"/>: what the chain reads, hides and records is what the filter does.
/// </summary>
public sealed class JoinedQueryAuditTests : IDisposable
{
    private sealed class Db : DbContext
    {
        public Db(DbContextOptions<Db> options) : base(options) { }

        public DbSet<PlainInvoice> Invoices => Set<PlainInvoice>();

        public DbSet<GuardedBankUpload> Uploads => Set<GuardedBankUpload>();
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    private readonly Db _db;

    public JoinedQueryAuditTests()
    {
        _connection.Open();
        _db = new Db(new DbContextOptionsBuilder<Db>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _db.Uploads.AddRange(
            new GuardedBankUpload { Id = 10, TenantId = 1, FileName = "t1_alpha.csv", SecretIban = "IQ99RAFIDAIN0001" },
            new GuardedBankUpload { Id = 11, TenantId = 1, FileName = "t1_beta.csv", SecretIban = "IQ99RAFIDAIN0002" },
            new GuardedBankUpload { Id = 20, TenantId = 2, FileName = "t2_foreign.csv", SecretIban = "IQ99FOREIGN9999" });

        _db.Invoices.AddRange(
            new PlainInvoice { Id = 1, Number = "INV-1", BankUploadId = 10 },
            new PlainInvoice { Id = 2, Number = "INV-2", BankUploadId = 10 },
            new PlainInvoice { Id = 3, Number = "INV-3", BankUploadId = 11 },
            new PlainInvoice { Id = 4, Number = "INV-CROSS", BankUploadId = 20 },
            new PlainInvoice { Id = 5, Number = "INV-MANUAL", BankUploadId = null });

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    public static TheoryData<DwTier> Tiers => new() { DwTier.Strict, DwTier.Convenience };

    private IReadOnlyDictionary<string, IQueryable> Sources() =>
        new Dictionary<string, IQueryable> { ["BankUploads"] = _db.Uploads };

    private static JoinBy Upload() => new()
    {
        Sort = 1,
        Type = JoinType.Left,
        Target = "BankUploads",
        Alias = "upload",
        On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
    };

    private static DwPolicyContext Caller() =>
        new DwPolicyContext().WithSubject(DwSubjectKind.User, "u-1").WithValue("TenantId", 1);

    private static DwPolicyOptions Options(DwTier tier)
    {
        DwPolicyOptions options = new() { Tier = tier, IncludeTraceInResult = true, AuditRefusals = true };

        options.Caps.MinGroupSize = 1;

        return options;
    }

    private static PolicyResolver Resolver() => new(new IDwPolicyProvider[] { new AttributePolicyProvider() });

    private static readonly JsonSerializerOptions Cyclic = new() { ReferenceHandler = ReferenceHandler.IgnoreCycles };

    private static string Json(object? value) => JsonSerializer.Serialize(value, Cyclic);

    private static string Events(DwPolicyContext caller) => string.Join(
        " | ",
        caller.TakeAuditEvents().Select(audit => $"{audit.EntityType} {audit.FieldPath} {audit.Feature} {audit.Effect}"));

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_scoped_masked_and_audited_source_reads_as_in_the_filter(DwTier tier)
    {
        DwPolicyContext filterCaller = Caller();
        DwPolicyContext chainCaller = Caller();
        List<string> fields = new() { "Number", "upload.upload_file", "upload.SecretIban" };

        FilterResult<dynamic> expected = await _db.Invoices
            .ApplyPolicy(filterCaller, Options(tier), Resolver())
            .ToListAsyncDynamic(
                new Filter
                {
                    Joins = new List<JoinBy> { Upload() },
                    Orders = new List<OrderBy> { new() { Field = "Id" } },
                    Selects = fields
                },
                Sources());

        FilterResult<dynamic> actual = await _db.Invoices
            .ApplyPolicy(chainCaller, Options(tier), Resolver())
            .Join(Upload(), Sources())
            .Order(new OrderBy { Field = "Id" })
            .ToListAsyncDynamic(new Filter { Selects = fields });

        string rows = Json(actual.Data);
        string recorded = Events(filterCaller);

        Assert.Equal(Json(expected), Json(actual));
        Assert.Equal(recorded, Events(chainCaller));
        Assert.Contains("SecretIban Select Mask", recorded);

        // Every invoice, the other tenant's upload scoped away rather than its invoice, and the IBAN masked.
        Assert.Equal(5, actual.TotalCount);
        Assert.Contains("t1_alpha.csv", rows);
        Assert.Contains("[REDACTED]", rows);
        Assert.DoesNotContain("IQ99", rows);
        Assert.DoesNotContain("foreign", rows);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_query_handed_back_over_a_masked_source_is_refused_and_recorded_as_in_the_filter(DwTier tier)
    {
        DwPolicyContext filterCaller = Caller();
        DwPolicyContext chainCaller = Caller();

        PolicyException expected = Assert.Throws<PolicyException>(() => _db.Invoices
            .ApplyPolicy(filterCaller, Options(tier), Resolver())
            .FilterDynamic(
                new Filter { Joins = new List<JoinBy> { Upload() }, Selects = new List<string> { "Number", "upload.SecretIban" } },
                Sources()));

        PolicyException actual = Assert.Throws<PolicyException>(() => _db.Invoices
            .ApplyPolicy(chainCaller, Options(tier), Resolver())
            .Join(Upload(), Sources())
            .SelectDynamic(new List<string> { "Number", "upload.SecretIban" }));

        string recorded = Events(filterCaller);

        Assert.Equal(PolicyErrorCode.TransformRequiresMaterialization, actual.ErrorCode);
        Assert.Equal(expected.ErrorCode, actual.ErrorCode);
        Assert.Equal(expected.FieldPath, actual.FieldPath);
        Assert.Equal(expected.AuditPath, actual.AuditPath);
        Assert.NotEmpty(recorded);
        Assert.Equal(recorded, Events(chainCaller));
    }

    [Fact]
    public void A_joined_type_requiring_a_policy_is_refused_without_one_and_read_with_one()
    {
        PolicyException refused = Assert.Throws<PolicyException>(() => _db.Invoices.Join(Upload(), Sources()));

        Assert.Equal(PolicyErrorCode.PolicyRequired, refused.ErrorCode);
        Assert.Equal(
            5,
            _db.Invoices.ApplyPolicy(Caller(), Options(DwTier.Strict), Resolver())
                .Join(Upload(), Sources())
                .ToListDynamic(new Filter { Selects = new List<string> { "Number", "upload.upload_file" } })
                .TotalCount);
    }
}
