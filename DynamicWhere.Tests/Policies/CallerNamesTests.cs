using System.Linq.Dynamic.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;

namespace DynamicWhere.Tests.Policies;

/// <summary>Run alone: how many sets of names the process remembers is one number for all of it.</summary>
[CollectionDefinition("CallerNames", DisableParallelization = true)]
public sealed class CallerNamesCollection
{
}

/// <summary>
/// The aliases a caller makes up. Each new one left a type behind for the life of the process, so a client
/// naming its columns afresh on every request took memory until there was none.
/// </summary>
[Collection("CallerNames")]
public sealed class CallerNamesTests : JoinHardeningModel, IDisposable
{
    private const int Usual = 1_000;

    void IDisposable.Dispose()
    {
        CallerNames.Limit = Usual;
        CallerNames.Forget();
        Dispose();
    }

    /// <summary>Answers a request as it is answered before the limit, and after it.</summary>
    private static (string Before, string After) Both(Func<object?> run)
    {
        CallerNames.Forget();
        CallerNames.Limit = Usual;

        string before = Answer(run);

        CallerNames.Forget();
        CallerNames.Limit = 0;

        return (before, Answer(run));
    }

    private static string Answer(Func<object?> run)
    {
        try
        {
            return Json(run());
        }
        catch (Exception refused) when (refused is LogicException or PolicyException)
        {
            return $"{refused.GetType().Name} {refused.Message} {(refused as LogicException)?.Subject}";
        }
    }

    private static int EmittedTypes() => AppDomain.CurrentDomain.GetAssemblies()
        .Where(assembly => assembly.IsDynamic && assembly.GetName().Name!.StartsWith("System.Linq.Dynamic.Core", StringComparison.Ordinal))
        .Sum(assembly => assembly.GetTypes().Length);

    private static Summary Counted(string alias, string by = "DepartmentId") => new()
    {
        GroupBy = new GroupBy
        {
            Fields = new List<string> { by },
            AggregateBy = new List<AggregateBy> { new() { Alias = alias, Aggregator = Aggregator.Count } }
        },
        Orders = new List<OrderBy> { new() { Field = by } }
    };

    private Summary Joined(string source, string alias) => new()
    {
        Joins = new List<JoinBy> { Join("Departments", source, "DepartmentId", "Id") },
        GroupBy = new GroupBy
        {
            Fields = new List<string> { source + ".Name" },
            AggregateBy = new List<AggregateBy> { new() { Alias = alias, Field = "Bonus", Aggregator = Aggregator.Sumation } }
        },
        Orders = new List<OrderBy> { new() { Field = source + ".Name" } }
    };

    [Fact]
    public async Task New_names_leave_no_type_behind_once_the_limit_is_reached()
    {
        CallerNames.Forget();
        CallerNames.Limit = 5;

        PolicyQueryable<Staff> guarded = Data.Staff.ApplyPolicy(Caller(), Options(DwTier.Strict), Attributes());
        List<Staff> staff = Data.Staff.ToList();

        async Task Every(string name)
        {
            Data.Staff.ToList(Counted(name));
            staff.ToList(Counted(name));
            await Data.Staff.ToListAsync(Counted(name));
            guarded.ToList(Counted(name));
            await guarded.ToListAsync(Counted(name));
            Data.Staff.ToList(Joined(name, name + "s"), Sources());
            await Data.Staff.ToListAsync(Joined(name, name + "s"), Sources());
            guarded.ToList(Joined(name, name + "s"), Sources());
            await guarded.ToListAsync(Joined(name, name + "s"), Sources());
            Filter filter = Request(Join("Grades", name, "Id", "Id"), "Id", name + ".Title");
            Data.Staff.ToListDynamic(filter, Sources());
            await Data.Staff.ToListAsyncDynamic(filter, Sources());
            guarded.ToListDynamic(filter, Sources());
            await guarded.ToListAsyncDynamic(filter, Sources());
        }

        for (int i = 0; i < 10; i++)
        {
            await Every("first" + i);
        }

        int emitted = EmittedTypes();

        for (int i = 0; i < 200; i++)
        {
            await Every("next" + i);
        }

        Assert.Equal(emitted, EmittedTypes());
    }

    [Fact]
    public void The_sets_met_first_keep_the_rows_they_had()
    {
        CallerNames.Forget();
        CallerNames.Limit = 1;

        object first = Data.Staff.ToList(Counted("Total")).Data[0];
        object second = Data.Staff.ToList(Counted("Heads")).Data[0];
        object again = Data.Staff.ToList(Counted("Total")).Data[0];

        Assert.IsAssignableFrom<DynamicClass>(first);
        Assert.IsNotAssignableFrom<DynamicClass>(second);
        Assert.Equal(first.GetType(), again.GetType());
        Assert.Equal(Json(first), Json(second).Replace("Heads", "Total"));
    }

    [Fact]
    public void A_name_too_long_to_remember_is_never_remembered()
    {
        CallerNames.Forget();
        CallerNames.Limit = Usual;

        string endless = new('a', 5_000);

        Assert.IsNotAssignableFrom<DynamicClass>((object)Data.Staff.ToList(Counted(endless)).Data[0]);
        Assert.Contains(endless, Json(Data.Staff.ToList(Counted(endless)).Data));
    }

    [Fact]
    public void A_row_under_a_callers_names_reads_as_the_emitted_one_does()
    {
        Summary summary = Counted("Total");

        summary.GroupBy!.Fields.Add("ManagerId");
        summary.GroupBy.AggregateBy.Add(new AggregateBy { Alias = "Nobody", Field = "ManagerId", Aggregator = Aggregator.Minimum });
        summary.GroupBy.AggregateBy.Add(new AggregateBy { Alias = "Zero", Field = "Never", Aggregator = Aggregator.Minimum });
        summary.Orders!.Add(new OrderBy { Sort = 1, Field = "Total" });

        (dynamic Row, List<dynamic> Rows) Run(int limit)
        {
            CallerNames.Forget();
            CallerNames.Limit = limit;

            List<dynamic> rows = Data.Staff.ToList(summary).Data;

            return (rows[0], rows);
        }

        (dynamic emitted, List<dynamic> emittedRows) = Run(Usual);
        (dynamic named, List<dynamic> namedRows) = Run(0);

        Assert.Equal((int)emitted.Total, (int)named.Total);
        Assert.Equal((int?)emitted.ManagerId, (int?)named.ManagerId);
        Assert.Equal((object?)emitted["Total"], (object?)named["Total"]);
        Assert.Equal((object?)emitted["Nowhere"], (object?)named["Nowhere"]);
        Assert.Equal(
            ((System.Dynamic.DynamicObject)emitted).GetDynamicMemberNames(),
            ((System.Dynamic.DynamicObject)named).GetDynamicMemberNames());
        Assert.Throws<Microsoft.CSharp.RuntimeBinder.RuntimeBinderException>(() => (object)named.Nowhere);
        Assert.Equal(((object)emitted).ToString(), ((object)named).ToString());
        Assert.Equal((object)namedRows[0], (object)Run(0).Rows[0]);
        Assert.NotEqual((object)namedRows[0], (object)namedRows[1]);

        JsonSerializerOptions[] written =
        {
            new(),
            new(JsonSerializerDefaults.Web),
            new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull },
            new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault },
            new() { WriteIndented = true, NumberHandling = JsonNumberHandling.WriteAsString }
        };

        foreach (JsonSerializerOptions options in written)
        {
            Assert.Equal(JsonSerializer.Serialize(emittedRows, options), JsonSerializer.Serialize(namedRows, options));
        }
    }

    [Theory]
    [InlineData(DwTier.Strict)]
    [InlineData(DwTier.Convenience)]
    public void A_guarded_answer_is_the_same_past_the_limit(DwTier tier)
    {
        DwPolicyOptions options = Options(tier, floor: 2);
        PolicyQueryable<Staff> staff = Data.Staff.ApplyPolicy(Caller(), options, Attributes());
        PolicyQueryable<Invoice> invoices = Data.Invoices.ApplyPolicy(Caller(), Options(tier, floor: 2, manyToMany: true), Attributes());

        Summary rounded = Counted("Paid");

        rounded.GroupBy!.AggregateBy[0] = new AggregateBy { Alias = "Paid", Field = "Salary", Aggregator = Aggregator.Average };
        rounded.Having = new ConditionGroup
        {
            Conditions = new List<Condition>
            {
                new() { Field = "Paid", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = new List<object> { 1 } }
            }
        };

        // Cost is Price to a caller. One aggregate takes the public name, and one the name behind it.
        Summary priced = Counted("Price", "Cost");
        Summary costed = Counted("Cost");

        Filter masked = Request(Join("Staff", "colleague", "Id", "Id"), "Name", "colleague.MaskedKey", "colleague.Salary");
        Filter whole = Request(Join("Staff", "Owner", "DepartmentId", "DepartmentId", JoinType.Left));

        whole.Orders = new List<OrderBy> { new() { Field = "Number" }, new() { Sort = 1, Field = "Owner.Id" } };

        Summary counted = Joined("Owner", "Total");

        counted.GroupBy!.AggregateBy[0] = new AggregateBy { Alias = "Total", Aggregator = Aggregator.Count };

        // Each floor is measured over a key: the joined source's, then the root's under an alias spelled like it.
        Summary shifts = new()
        {
            Joins = new List<JoinBy> { Join("Staff", "worker", "StaffId", "Id") },
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "worker.DepartmentId" },
                AggregateBy = new List<AggregateBy> { new() { Alias = "Pay", Field = "worker.Salary", Aggregator = Aggregator.Maximum } }
            },
            Orders = new List<OrderBy> { new() { Field = "workerDepartmentId", Direction = Direction.Descending } }
        };

        Summary lone = new()
        {
            Joins = new List<JoinBy> { Join("Staff", "Id", "DepartmentId", "DepartmentId") },
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "DepartmentId" },
                AggregateBy = new List<AggregateBy> { new() { Alias = "Rows", Aggregator = Aggregator.Count } }
            }
        };

        PolicyQueryable<Shift> worked = Data.Shifts.ApplyPolicy(Caller(), options, Attributes());

        Func<object>[] requests =
        {
            () => worked.ToList(shifts, Sources()),
            () => invoices.ToList(lone, Sources()),
            () => staff.ToListAsync(rounded).GetAwaiter().GetResult(),
            () => staff.ToList(rounded),
            () => staff.ToList(Counted("Heads")),
            () => staff.ToList(Counted("Id", "Id")),
            () => staff.ToList(Joined("dept", "Paid"), Sources()),
            () => staff.ToListAsync(Joined("dept", "deptName"), Sources()).GetAwaiter().GetResult(),
            () => staff.ToList(Joined("Name", "Paid"), Sources()),
            () => staff.ToListDynamic(masked, Sources()),
            () => staff.ToListAsyncDynamic(masked, Sources()).GetAwaiter().GetResult(),
            () => invoices.ToList(priced),
            () => invoices.ToList(costed),
            () => invoices.ToListDynamic(whole, Sources()),
            () => invoices.ToList(counted, Sources())
        };

        List<string> answered = new();

        foreach (Func<object> request in requests)
        {
            (string before, string after) = Both(request);

            Assert.Equal(before, after);
            Assert.DoesNotContain("__dwJ", after);
            Assert.DoesNotContain("__dwN", after);

            answered.Add(before);
        }

        // The comparison is of rows, with what the policy does to them, and not of refusals.
        Assert.True(answered.Count(answer => answer.Contains("\"Data\":[{", StringComparison.Ordinal)) >= 7, string.Join("\n", answered));
        Assert.Contains(answered, answer => answer.Contains("\"MaskedKey\":\"***\"", StringComparison.Ordinal));
        Assert.Contains(answered, answer => answer.Contains("\"Price\"", StringComparison.Ordinal));
    }

    [Fact]
    public void A_refusal_past_the_limit_names_what_the_caller_wrote()
    {
        Summary Broken(Action<Summary> broken)
        {
            Summary summary = Joined("dept", "Paid");

            broken(summary);

            return summary;
        }

        ConditionGroup On(string field, DataType type, params object[] values) => new()
        {
            Conditions = new List<Condition> { new() { Field = field, DataType = type, Operator = Operator.Equal, Values = values.ToList() } }
        };

        Summary[] summaries =
        {
            Broken(summary => summary.Joins!.Add(Join("Grades", "DEPT", "Id", "Id", sort: 2))),
            Broken(summary => summary.GroupBy!.AggregateBy.Add(new AggregateBy { Alias = "paid", Aggregator = Aggregator.Count })),
            Broken(summary => summary.GroupBy!.AggregateBy[0].Alias = "deptName"),
            Broken(summary => summary.GroupBy!.AggregateBy[0].Alias = "not valid"),
            Broken(summary => summary.GroupBy!.AggregateBy[0].Alias = null),
            Broken(summary => summary.GroupBy!.AggregateBy[0].Field = "dept.Name"),
            Broken(summary => summary.Orders![0].Field = "dept.Budget"),
            Broken(summary => summary.Orders![0].Field = "elsewhere"),
            Broken(summary => summary.Having = On("elsewhere", DataType.Number, 1)),
            Broken(summary => summary.Having = On("Paid", DataType.Number, "many")),
            Broken(summary => summary.ConditionGroup = On("dept.Nothing", DataType.Number, 1)),
            Broken(summary => summary.ConditionGroup = On("dept.Id", DataType.Number, "many")),
            Broken(summary => summary.Joins![0].Alias = "Name"),
            Broken(summary => summary.Joins![0].On[0].LeftField = "dept.Id")
        };

        foreach (Summary summary in summaries)
        {
            (string before, string after) = Both(() => Data.Staff.ToList(summary.Clone(), Sources()));

            Assert.StartsWith("LogicException", before);
            Assert.Equal(before, after);

            foreach (DwTier tier in new[] { DwTier.Strict, DwTier.Convenience })
            {
                (before, after) = Both(() => Data.Staff.ApplyPolicy(Caller(), Options(tier), Attributes()).ToList(summary.Clone(), Sources()));

                Assert.Contains("Exception", before);
                Assert.Equal(before, after);
            }
        }
    }

    [Theory]
    [InlineData(DwTier.Strict)]
    [InlineData(DwTier.Convenience)]
    public void A_refusal_past_the_limit_keeps_to_the_public_name_of_a_field(DwTier tier)
    {
        Filter filter = Request(Join("Staff", "colleague", "Id", "Id"), "Name");

        filter.ConditionGroup = new ConditionGroup
        {
            Conditions = new List<Condition>
            {
                new() { Field = "colleague.Hired", DataType = DataType.Date, Operator = Operator.Equal, Values = new List<object> { "someday" } }
            }
        };

        (string before, string after) = Both(() =>
            Data.Staff.ApplyPolicy(Caller(), Options(tier), Attributes()).ToListDynamic(filter, Sources()));

        Assert.EndsWith("colleague.Hired", before);
        Assert.Equal(before, after);
    }

    [Fact]
    public void A_caller_cannot_write_a_stand_in()
    {
        CallerNames.Forget();
        CallerNames.Limit = 0;

        Summary summary = Joined("__dwJ0_", "__dwN0_");

        summary.Joins!.Add(Join("Grades", "grade", "Id", "Id", sort: 0));
        summary.GroupBy!.AggregateBy.Insert(0, new AggregateBy { Alias = "First", Aggregator = Aggregator.Count });

        Assert.Equal(
            "{\"__dwJ0_Name\":\"HR\",\"First\":4,\"__dwN0_\":20}",
            Json(Data.Staff.ToList(summary, Sources()).Data[0]));
    }

    [Fact]
    public void More_joins_than_ten_keep_their_names_apart()
    {
        // Told apart by a letter, so a stand-in taken for the start of another shows.
        static string Name(int i) => "grade" + (char)('a' + i);

        List<JoinBy> joins = Enumerable.Range(0, 12)
            .Select(i => Join("Grades", Name(i), i == 0 ? "Id" : $"{Name(i - 1)}.Id", "Id", sort: i))
            .ToList();

        Filter filter = Request(joins, Enumerable.Range(0, 12).Select(i => $"{Name(i)}.Title").ToArray());

        (string before, string after) = Both(() => Data.People.ToListDynamic(filter.Clone(), Sources()).Data);

        Assert.Contains("\"gradel\":{\"Title\":\"G1\"}", before);
        Assert.Equal(before, after);
    }
}
