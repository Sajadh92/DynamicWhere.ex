using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Discovery;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// What a dynamic join must not disclose, multiply or read. Each test is a request that did, before the fix
/// it names: a denied field beneath a navigation the query never loaded, a group of one reported as twelve
/// rows, a hidden key read from the other side of its join, and a join that pairs a table with itself.
/// </summary>
public sealed class JoinHardeningTests : JoinHardeningModel
{
    public static TheoryData<DwTier> Tiers => new() { DwTier.Strict, DwTier.Convenience };

    private PolicyQueryable<T> Guard<T>(IQueryable<T> source, DwPolicyOptions options) where T : class =>
        source.ApplyPolicy(Caller(), options, Attributes());

    // ------------------------------------------------------------- 1. No projection named

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_join_naming_no_projection_hands_back_no_denied_field(DwTier tier)
    {
        FilterResult<dynamic> result = Guard(Data.People, Options(tier))
            .ToListDynamic(Request(Join("Badges", "badge", "BadgeId", "Id", JoinType.Left)), Sources());

        string json = Json(result.Data);

        Assert.Equal(3, result.Data.Count);
        Assert.DoesNotContain("LEAK", json);
        Assert.DoesNotContain("\"Department\"", json);
        Assert.DoesNotContain("\"Remarks\"", json);
        Assert.Contains("\"DepartmentId\"", json);
        Assert.Contains("\"badge\"", json);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_join_naming_no_projection_obeys_a_stored_rule_beneath_a_navigation(DwTier tier)
    {
        DwPolicyOptions options = Options(tier);
        (PolicyResolver resolver, DwPolicyContext caller) = await Stored(
            options, Deny<Department>("Name", PolicyFeature.All), Deny<Person>("Remarks.Text", PolicyFeature.All));

        FilterResult<dynamic> result = await Data.People
            .ApplyPolicy(caller, options, resolver)
            .ToListAsyncDynamic(Request(Join("Badges", "badge", "BadgeId", "Id", JoinType.Left)), Sources());

        string json = Json(result.Data);

        Assert.DoesNotContain("\"HR\"", json);
        Assert.DoesNotContain("seen", json);
        Assert.DoesNotContain("LEAK", json);
    }

    [Fact]
    public void A_join_naming_no_projection_reads_no_table_the_query_does_not()
    {
        string? sql = Data.People
            .ToListDynamic(Request(Join("Badges", "badge", "BadgeId", "Id", JoinType.Left)), Sources(), getQueryString: true)
            .QueryString;

        Assert.DoesNotContain("Departments", sql);
        Assert.DoesNotContain("Remark", sql);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void An_included_navigation_comes_back_without_its_denied_field(DwTier tier)
    {
        IQueryable<Person> included = Data.People.Include(person => person.Department);
        Filter request = Request(Join("Badges", "badge", "BadgeId", "Id", JoinType.Left));

        string unguarded = Json(included.ToListDynamic(request, Sources()).Data);
        string guarded = Json(Guard(included, Options(tier)).ToListDynamic(request, Sources()).Data);

        Assert.Contains("BUDGET-LEAK", unguarded);
        Assert.DoesNotContain("REMARK", unguarded);
        Assert.DoesNotContain("LEAK", guarded);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_joined_source_including_a_navigation_hands_back_no_denied_field(DwTier tier)
    {
        Dictionary<string, IQueryable> sources = Sources(
            ("People", Data.People.Include(person => person.Department).Include(person => person.Remarks)));

        foreach (Filter request in new[]
                 {
                     Request(Join("People", "person", "Id", "BadgeId", JoinType.Left)),
                     Request(Join("People", "person", "Id", "BadgeId", JoinType.Left), "Code", "person")
                 })
        {
            string json = Json(Guard(Data.Badges, Options(tier)).ToListDynamic(request, sources).Data);

            Assert.Contains("\"person\"", json);
            Assert.DoesNotContain("LEAK", json);
        }
    }

    [Fact]
    public void A_filtered_include_never_hands_back_what_its_filter_left_out()
    {
        Filter request = Request(Join("Badges", "badge", "BadgeId", "Id", JoinType.Left));

        IQueryable<Person>[] filtered =
        {
            Data.People.Include(person => person.Remarks.Where(remark => remark.Id == 1)),
            Data.People.Include(person => person.Remarks.OrderBy(remark => remark.Id).Take(0))
        };

        foreach (IQueryable<Person> people in filtered)
        {
            string plain = Json(people.AsNoTracking().ToListDynamic(new Filter()).Data);
            string joined = Json(people.AsNoTracking().ToListDynamic(request, Sources()).Data);

            Assert.DoesNotContain("\"PersonId\":2", plain);
            Assert.DoesNotContain("\"PersonId\":2", joined);
        }

        // Beneath an included navigation the filter still applies, so that one comes back.
        IQueryable<Person> nested = Data.People
            .AsNoTrackingWithIdentityResolution()
            .Include(person => person.Department)
            .ThenInclude(department => department!.Members.Where(member => member.Id == 1));

        List<Department> departments = nested.ToListDynamic(request, Sources()).Data
            .Select(row => (Department)row.Department).ToList();

        Assert.Equal(3, departments.Count);
        Assert.Contains(departments, department => department.Members.Count > 0);
        Assert.All(departments.SelectMany(department => department.Members), member => Assert.Equal(1, member.Id));
    }

    [Fact]
    public void Rows_in_memory_still_come_back_whole()
    {
        List<Person> people = Data.People.Include(person => person.Department).ToList();

        FilterResult<dynamic> result = people.ToListDynamic(
            Request(Join("Badges", "badge", "BadgeId", "Id", JoinType.Left)),
            Sources(("Badges", Data.Badges.ToList().AsQueryable())));

        Assert.Contains("BUDGET-LEAK", Json(result.Data));
    }

    // ------------------------------------------------------------- 2. Group floor

    private static Summary BestPaid(JoinBy? join, string group = "Name", string field = "Salary") => new()
    {
        Joins = join is null ? null : new List<JoinBy> { join },
        GroupBy = new GroupBy
        {
            Fields = new List<string> { group },
            AggregateBy = new List<AggregateBy> { new() { Field = field, Aggregator = Aggregator.Maximum, Alias = "Top" } }
        }
    };

    [Theory]
    [MemberData(nameof(Tiers))]
    public void Repeating_one_record_does_not_lift_a_group_over_the_floor(DwTier tier)
    {
        // Six shifts each, so a floor of five reading rows would answer for every member of staff by name.
        JoinBy shifts = Join("Shifts", "shift", "Id", "StaffId");

        foreach ((int floor, string field) in new[] { (1, "Salary"), (5, "Bonus") })
        {
            PolicyQueryable<Staff> staff = Guard(Data.Staff, Options(tier, floor));

            Assert.Empty(staff.ToList(BestPaid(null, field: field)).Data);

            SummaryResult joined = staff.ToList(BestPaid(shifts, field: field), Sources());

            Assert.Empty(joined.Data);
            Assert.Equal(0, joined.TotalCount);
        }
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_joined_record_is_held_to_its_own_floor(DwTier tier)
    {
        // The root holds six distinct shifts per name and the aggregate still reads one salary.
        Summary byName = BestPaid(Join("Staff", "staff", "StaffId", "Id"), "staff.Name", "staff.Salary");
        Summary byDepartment = BestPaid(Join("Staff", "staff", "StaffId", "Id"), "staff.DepartmentId", "staff.Salary");
        PolicyQueryable<Shift> shifts = Guard(Data.Shifts, Options(tier));

        Assert.Empty((await shifts.ToListAsync(byName, Sources())).Data);
        Assert.Equal(2, (await shifts.ToListAsync(byDepartment, Sources())).Data.Count);
    }

    [Fact]
    public void A_group_large_enough_is_reported_without_the_columns_that_measured_it()
    {
        Summary request = BestPaid(Join("Shifts", "shift", "Id", "StaffId"), "DepartmentId");

        dynamic row = Guard(Data.Staff, Options(DwTier.Strict)).ToList(request, Sources()).Data[0];

        Assert.Equal("{\"DepartmentId\":1,\"Top\":1012}", Json((object)row));
    }

    [Fact]
    public void A_composable_summary_is_held_to_the_floor_and_hides_its_columns()
    {
        Summary request = BestPaid(Join("Shifts", "shift", "Id", "StaffId"), "Wing", "shift.Hours");

        List<dynamic> rows = new();

        foreach (object row in Guard(Data.Lockers, Options(DwTier.Strict, floor: 5)).Summary(request, Sources()))
        {
            rows.Add(row);
        }

        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain(GroupFloor.SizeAlias, Json(rows));
    }

    [Fact]
    public void A_composite_key_never_counts_more_records_than_there_are()
    {
        // Two parts per shift: neither column of the key reaches five, whatever the join repeats.
        Summary request = BestPaid(Join("Shifts", "shift", "ShiftId", "Id"), "ShiftId", "Minutes");
        Summary joined = BestPaid(Join("Parts", "part", "Id", "ShiftId"), "Id", "part.Minutes");

        Assert.Empty(Guard(Data.Parts, Options(DwTier.Strict, floor: 5)).ToList(request, Sources()).Data);
        Assert.Empty(Guard(Data.Shifts, Options(DwTier.Strict, floor: 5)).ToList(joined, Sources()).Data);

        joined.GroupBy!.Fields = new List<string> { "StaffId" };

        // Six shifts, twelve parts: the shift column of the key reaches five.
        Assert.Equal(12, Guard(Data.Shifts, Options(DwTier.Strict, floor: 5)).ToList(joined, Sources()).Data.Count);
    }

    [Fact]
    public void Rows_in_memory_are_held_to_the_floor_and_an_unmatched_row_is_no_record()
    {
        List<Staff> staff = Data.Staff.AsNoTracking().ToList();

        Dictionary<string, IQueryable> Worked(int shifts) => new()
        {
            // The first member of either department, with this many shifts each.
            ["Shifts"] = Data.Shifts.AsNoTracking()
                .Where(shift => shift.StaffId <= 2 && shift.Id <= shifts * 12).ToList().AsQueryable()
        };

        SummaryResult Report(string group, string field, int floor, int shifts) =>
            Guard(staff.AsQueryable(), Options(DwTier.Strict, floor)).ToList(
                BestPaid(Join("Shifts", "shift", "Id", "StaffId", JoinType.Left), group, field), Worked(shifts));

        Assert.Empty(Report("Name", "Salary", floor: 1, shifts: 6).Data);

        // Six members of staff in either department. Six shifts reach the floor, and five with a row that
        // matched none do not.
        Assert.Equal(2, Report("DepartmentId", "shift.Hours", floor: 6, shifts: 6).Data.Count);
        Assert.Empty(Report("DepartmentId", "shift.Hours", floor: 6, shifts: 5).Data);
    }

    [Fact]
    public void A_dry_run_reports_the_groups_it_would_have_withheld()
    {
        SummaryResult result = Guard(Data.Staff, Options(DwTier.Strict, dryRun: true))
            .ToList(BestPaid(Join("Shifts", "shift", "Id", "StaffId")), Sources());

        Assert.Equal(12, result.Data.Count);
        Assert.DoesNotContain(GroupFloor.SizeAlias, Json(result.Data));
        Assert.Contains(result.Policy!.Decisions, decision => decision.Reason!.Contains("a group of 1, below the group floor of 5"));
    }

    [Theory]
    [InlineData("__dwGroupSize")]
    [InlineData("__dwGroupSize1")]
    public void The_floor_keeps_its_aliases_to_itself(string alias)
    {
        Summary request = BestPaid(Join("Shifts", "shift", "Id", "StaffId"));

        request.GroupBy!.AggregateBy!.Add(new AggregateBy { Aggregator = Aggregator.Count, Alias = alias });

        PolicyException refused = Assert.Throws<PolicyException>(
            () => Guard(Data.Staff, Options(DwTier.Convenience)).ToList(request, Sources()));

        Assert.Equal(PolicyErrorCode.GroupTooSmall, refused.ErrorCode);
    }

    // ------------------------------------------------------------- 3. Join keys

    public static TheoryData<DwTier, string, string> HiddenKeys
    {
        get
        {
            TheoryData<DwTier, string, string> data = new();

            foreach (DwTier tier in new[] { DwTier.Strict, DwTier.Convenience })
            {
                foreach (string key in new[] { "NoWhereKey", "NoSelectKey", "NoJoinKey", "DeniedKey", "RangeOnlyKey" })
                {
                    data.Add(tier, key, "Id");
                }

                data.Add(tier, "MaskedKey", "Mark");
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(HiddenKeys))]
    public void A_field_the_caller_may_not_read_or_compare_is_no_join_key(DwTier tier, string hidden, string shown)
    {
        Filter fromRoot = Request(Join("Grades", "grade", hidden, shown), "Name", $"grade.{shown}");
        Filter fromJoined = Request(Join("Staff", "staff", shown, hidden), shown, "staff.Name");
        Summary grouped = new()
        {
            Joins = new List<JoinBy> { Join("Grades", "grade", hidden, shown) },
            GroupBy = new GroupBy { Fields = new List<string> { $"grade.{shown}" } }
        };

        PolicyException[] refusals =
        {
            Assert.Throws<PolicyException>(() => Guard(Data.Staff, Options(tier)).ToListDynamic(fromRoot, Sources())),
            Assert.Throws<PolicyException>(() => Guard(Data.Grades, Options(tier)).ToListDynamic(fromJoined, Sources())),
            Assert.Throws<PolicyException>(() => Guard(Data.Staff, Options(tier)).ToList(grouped, Sources()))
        };

        foreach (PolicyException refusal in refusals)
        {
            Assert.Equal(PolicyErrorCode.FieldDeniedForJoin, refusal.ErrorCode);
            Assert.Equal(tier == DwTier.Strict ? "*" : hidden, refusal.FieldPath);
        }
    }

    [Theory]
    [InlineData(PolicyFeature.Where)]
    [InlineData(PolicyFeature.Select)]
    [InlineData(PolicyFeature.Join)]
    [InlineData(PolicyFeature.Where | PolicyFeature.Select | PolicyFeature.Order | PolicyFeature.Group | PolicyFeature.Aggregate)]
    public async Task A_stored_rule_withholds_a_join_key_as_an_attribute_does(PolicyFeature denied)
    {
        DwPolicyOptions options = Options(DwTier.Convenience);
        (PolicyResolver resolver, DwPolicyContext caller) = await Stored(options, Deny<Person>("DepartmentId", denied));
        Filter request = Request(Join("Departments", "dep", "DepartmentId", "Id"), "Name", "dep.Id");

        PolicyException refused = Assert.Throws<PolicyException>(
            () => Data.People.ApplyPolicy(caller, options, resolver).ToListDynamic(request, Sources()));

        Assert.Equal(PolicyErrorCode.FieldDeniedForJoin, refused.ErrorCode);
    }

    [Fact]
    public async Task A_key_denied_only_for_ordering_or_grouping_still_joins()
    {
        DwPolicyOptions options = Options(DwTier.Strict);
        (PolicyResolver resolver, DwPolicyContext caller) = await Stored(
            options, Deny<Person>("DepartmentId", PolicyFeature.Order | PolicyFeature.Group | PolicyFeature.Aggregate));

        FilterResult<dynamic> result = Data.People.ApplyPolicy(caller, options, resolver).ToListDynamic(
            Request(Join("Departments", "dep", "DepartmentId", "Id"), "Name", "dep.Name"), Sources());

        Assert.Equal(3, result.TotalCount);
    }

    [Fact]
    public void The_schema_offers_as_a_join_key_only_what_the_gate_takes()
    {
        DwPolicyOptions options = Options(DwTier.Convenience);

        options.Entities.Expose<Staff>("Staff");

        PolicySchema schema = PolicySchemaBuilder.Describe(typeof(Staff), options.Entities, Caller(), options, Attributes());

        string[] offered = schema.Fields.Where(field => field.CanJoin).Select(field => field.Path).OrderBy(path => path).ToArray();

        Assert.Equal(new[] { "Bonus", "DepartmentId", "Id", "ManagerId", "Name" }, offered);
    }

    // ------------------------------------------------------------- 4. Rows multiplied

    public static TheoryData<DwTier, string> Multiplying => new()
    {
        { DwTier.Strict, "low cardinality" }, { DwTier.Convenience, "low cardinality" },
        { DwTier.Strict, "through a parent" }, { DwTier.Convenience, "through a parent" },
        { DwTier.Strict, "two children" }, { DwTier.Convenience, "two children" },
        { DwTier.Strict, "repeated source" }, { DwTier.Convenience, "repeated source" }
    };

    private (IQueryable<Staff> Root, List<JoinBy> Joins) Multiplied(string shape) => shape switch
    {
        // Everyone in a department with everyone in it.
        "low cardinality" => (Data.Staff, new() { Join("Staff", "peer", "DepartmentId", "DepartmentId") }),

        // The same pairs, by way of a primary key.
        "through a parent" => (Data.Staff, new()
        {
            Join("Departments", "department", "DepartmentId", "Id"),
            Join("Staff", "peer", "department.Id", "DepartmentId", sort: 2)
        }),

        // Each person's shifts with each of their reports.
        "two children" => (Data.Staff, new()
        {
            Join("Shifts", "shift", "Id", "StaffId"),
            Join("Staff", "report", "Id", "ManagerId", sort: 2)
        }),

        _ => (Data.Staff.Concat(Data.Staff), new() { Join("Shifts", "shift", "Id", "StaffId") })
    };

    [Theory]
    [MemberData(nameof(Multiplying))]
    public void A_key_repeating_on_both_sides_is_refused(DwTier tier, string shape)
    {
        (IQueryable<Staff> root, List<JoinBy> joins) = Multiplied(shape);

        PolicyException refused = Assert.Throws<PolicyException>(
            () => Guard(root, Options(tier)).ToListDynamic(Request(joins, "Name"), Sources()));

        Assert.Equal(PolicyErrorCode.CapExceeded, refused.ErrorCode);
        Assert.Equal("*", refused.FieldPath);
        Assert.Contains("AllowManyToManyJoins", refused.SourceOrigin);

        Summary summary = new() { Joins = joins, GroupBy = new GroupBy { Fields = new List<string> { "Name" } } };

        Assert.Equal(
            PolicyErrorCode.CapExceeded,
            Assert.Throws<PolicyException>(() => Guard(root, Options(tier)).ToList(summary, Sources())).ErrorCode);
    }

    [Theory]
    [InlineData("low cardinality", 72)]
    [InlineData("through a parent", 72)]
    [InlineData("two children", 66)]
    [InlineData("repeated source", 144)]
    public void A_host_can_allow_a_key_repeating_on_both_sides(string shape, int rows)
    {
        (IQueryable<Staff> root, List<JoinBy> joins) = Multiplied(shape);

        Assert.Equal(
            rows,
            Guard(root, Options(DwTier.Strict, manyToMany: true)).ToListDynamic(Request(joins, "Name"), Sources()).TotalCount);

        // No cap holds an unguarded call.
        Assert.Equal(rows, root.ToListDynamic(Request(joins, "Name"), Sources()).TotalCount);
    }

    [Fact]
    public void A_key_telling_one_side_apart_is_taken_wherever_it_is_declared()
    {
        PolicyQueryable<Staff> staff = Guard(Data.Staff, Options(DwTier.Strict));

        IQueryable<StaffRow> rows = Data.Staff.Select(
            member => new StaffRow { Id = member.Id, Name = member.Name, DepartmentId = member.DepartmentId });

        IQueryable<HeadcountRow> headcount = Data.Staff
            .GroupBy(member => member.DepartmentId)
            .Select(group => new HeadcountRow { Dept = group.Key, People = group.Count() });

        Dictionary<string, IQueryable> sources = Sources(("Rows", rows), ("Headcount", headcount));

        (int Expected, List<JoinBy> Joins)[] accepted =
        {
            // Many to one, one to many, and one to many to many, by primary key.
            (12, new() { Join("Departments", "department", "DepartmentId", "Id") }),
            (72, new() { Join("Shifts", "shift", "Id", "StaffId") }),
            (144, new() { Join("Shifts", "shift", "Id", "StaffId"), Join("Parts", "part", "shift.Id", "ShiftId", sort: 2) }),

            // A unique index, a projection copying the key, and a row type declaring its own.
            (12, new() { Join("Lockers", "locker", "Name", "Tag") }),
            (11, new() { Join("Rows", "manager", "ManagerId", "Id") }),
            (12, new() { Join("Headcount", "headcount", "DepartmentId", "Dept") })
        };

        foreach ((int expected, List<JoinBy> joins) in accepted)
        {
            Assert.Equal(expected, staff.ToListDynamic(Request(joins, "Name"), sources).TotalCount);
        }

        // Naming a member Id does not make the column it copies a key.
        IQueryable<StaffRow> misnamed = Data.Staff.Select(member => new StaffRow { Id = member.DepartmentId, Name = member.Name });

        Assert.Throws<PolicyException>(() => staff.ToListDynamic(
            Request(Join("Rows", "row", "DepartmentId", "Id"), "Name"), Sources(("Rows", misnamed))));
    }

    [Fact]
    public void A_composite_key_has_to_be_named_whole()
    {
        JoinBy whole = Join("Parts", "other", "ShiftId", "ShiftId");
        JoinBy half = Join("Parts", "other", "ShiftId", "ShiftId");

        whole.On.Add(new JoinCondition { LeftField = "Line", RightField = "Line" });

        PolicyQueryable<Part> parts = Guard(Data.Parts, Options(DwTier.Strict));

        Assert.Equal(144, parts.ToListDynamic(Request(whole, "Minutes"), Sources()).TotalCount);
        Assert.Throws<PolicyException>(() => parts.ToListDynamic(Request(half, "Minutes"), Sources()));
    }

    [Fact]
    public void A_dry_run_records_a_multiplying_join_and_runs_it()
    {
        FilterResult<dynamic> result = Guard(Data.Staff, Options(DwTier.Strict, dryRun: true))
            .ToListDynamic(Request(Join("Staff", "peer", "DepartmentId", "DepartmentId"), "Name"), Sources());

        Assert.Equal(72, result.TotalCount);
        Assert.Contains(result.Policy!.Decisions, decision =>
            decision.Action == PolicyAction.Denied && decision.Reason!.Contains("AllowManyToManyJoins"));
    }

    [Fact]
    public void Pages_stay_total_when_a_join_repeats_the_root()
    {
        Filter request = Request(Join("Shifts", "shift", "Rank", "StaffId", JoinType.Left), "Name", "shift.Id");

        request.Orders = new List<OrderBy> { new() { Sort = 1, Field = "Rank" } };
        request.Page = new PageBy { PageNumber = 1, PageSize = 4 };

        FilterResult<dynamic> page = Guard(Data.Teams, Options(DwTier.Strict, manyToMany: true))
            .ToListDynamic(request, Sources(), getQueryString: false);

        Assert.Equal(12, page.TotalCount);
        Assert.Equal(new[] { 1, 13, 25, 37 }, page.Data.Select(row => (int)row.shift.Id));

        string sql = Guard(Data.Teams, Options(DwTier.Convenience, manyToMany: true))
            .FilterDynamic(request, Sources()).ToQueryString();

        Assert.Matches("ORDER BY \"t\".\"Rank\", \"t\".\"Name\", \"t\".\"Id\", \"s\".\"Id\"", sql);

        request.Orders = null;

        Assert.Contains("\"s\".\"Id\"", Guard(Data.Teams, Options(DwTier.Convenience, manyToMany: true))
            .FilterDynamic(request, Sources()).ToQueryString().Split("ORDER BY")[1]);
    }

    // ------------------------------------------------------------- 5. SQL shape

    [Theory]
    [InlineData(JoinType.Inner)]
    [InlineData(JoinType.Left)]
    public void Selecting_a_value_reads_that_column_and_no_other(JoinType type)
    {
        string joined = Data.People
            .FilterDynamic(Request(Join("Badges", "badge", "BadgeId", "Id", type), "Name", "badge.Level"), Sources())
            .ToQueryString();

        string beneath = Data.People
            .FilterDynamic(Request(Join("Badges", "badge", "BadgeId", "Id", type), "Name", "Department.Id", "badge.Code"), Sources())
            .ToQueryString();

        string nested = Data.Badges
            .FilterDynamic(Request(Join("People", "person", "Id", "BadgeId", type), "Code", "person.Department.Id"), Sources())
            .ToQueryString();

        Assert.Contains("\"Level\"", joined);

        foreach (string sql in new[] { joined, beneath })
        {
            Assert.DoesNotContain("\"Payload\"", sql);
            Assert.DoesNotContain("SELECT \"p\".\"Name\", \"p\".\"Id\"", sql);
        }

        Assert.DoesNotContain("\"Budget\"", beneath);
        Assert.DoesNotContain("\"Payload\"", nested);
        Assert.DoesNotContain("\"Budget\"", nested);
    }

    [Fact]
    public void A_value_of_an_unmatched_row_is_null_and_a_matched_one_is_itself()
    {
        Filter request = Request(
            Join("Badges", "badge", "BadgeId", "Id", JoinType.Left), "Name", "Department.Id", "badge.Level");

        request.Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id" } };

        Assert.Equal(
            "[{\"Name\":\"P1\",\"Department\":{\"Id\":2},\"badge\":{\"Level\":3}},"
            + "{\"Name\":\"P2\",\"Department\":{\"Id\":1},\"badge\":{\"Level\":7}},"
            + "{\"Name\":\"P3\",\"Department\":{\"Id\":2},\"badge\":null}]",
            Json(Data.People.ToListDynamic(request, Sources()).Data));
    }

    [Theory]
    [InlineData(JoinType.Inner)]
    [InlineData(JoinType.Left)]
    public void A_composite_key_empty_on_both_sides_compiles_to_plain_equality(JoinType type)
    {
        JoinBy join = Join("Batches", "other", "Tenant", "Tenant", type);

        foreach (string column in new[] { "Sequence", "Run", "Rate", "Closed", "Day" })
        {
            join.On.Add(new JoinCondition { LeftField = column, RightField = column });
        }

        Filter request = Request(join, "Id", "other.Id");

        request.Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id" } };

        FilterResult<dynamic> result = Data.Batches.ToListDynamic(request, Sources(), getQueryString: true);

        // The comparison a database can hash, in place of one that also asks whether both are empty.
        Assert.DoesNotContain(" OR ", result.QueryString);

        // An empty key matches nothing: not another empty key, and not the value that stands in for it.
        string[] matched = { "1-1", "4-4" };
        string[] pairs = result.Data.Select(row => $"{row.Id}-{row.other?.Id}").ToArray();

        Assert.Equal(type == JoinType.Inner ? matched : new[] { "1-1", "2-", "3-", "4-4" }, pairs);

        List<Batch> rows = Data.Batches.AsNoTracking().ToList();

        Assert.Equal(pairs, rows
            .ToListDynamic(request, new Dictionary<string, IQueryable> { ["Batches"] = rows.AsQueryable() })
            .Data.Select(row => $"{row.Id}-{row.other?.Id}"));
    }

    [Fact]
    public void Every_column_of_a_long_key_is_compared()
    {
        string[] columns = { "Id", "DepartmentId", "Bonus", "NoWhereKey", "NoSelectKey", "NoJoinKey", "DeniedKey", "RangeOnlyKey" };
        List<Staff> rows = Data.Staff.AsNoTracking().ToList();

        for (int count = 1; count <= columns.Length; count++)
        {
            JoinBy join = Join("Staff", "other", columns[0], columns[0]);

            join.On = columns.Take(count)
                .Select(column => new JoinCondition { LeftField = column, RightField = column }).ToList();

            FilterResult<dynamic> result = Data.Staff.ToListDynamic(Request(join, "Id", "other.Id"), Sources(), getQueryString: true);

            Assert.Equal(12, result.TotalCount);
            Assert.Equal(count - 1, result.QueryString!.Split(" AND ").Length - 1);
            Assert.Equal(12, rows.ToListDynamic(
                Request(join, "Id"), new Dictionary<string, IQueryable> { ["Staff"] = rows.AsQueryable() }).TotalCount);
        }

        JoinBy longer = Join("Staff", "other", "Id", "Id");

        longer.On = Enumerable.Repeat(longer.On[0], 9).ToList();

        Assert.Equal(
            "JoinMustHasAtMost[8]OnConditions",
            Assert.Throws<LogicException>(() => Data.Staff.ToListDynamic(Request(longer, "Id"), Sources())).Message);
        Assert.Throws<LogicException>(
            () => Guard(Data.Staff, Options(DwTier.Strict)).ToListDynamic(Request(longer, "Id"), Sources()));
    }

    [Fact]
    public void A_required_key_column_is_compared_as_it_is()
    {
        JoinBy join = Join("Staff", "staff", "Tag", "Name");

        join.On.Add(new JoinCondition { LeftField = "Id", RightField = "Id" });

        string sql = Data.Lockers.FilterDynamic(Request(join, "Wing", "staff.Name"), Sources()).ToQueryString();

        Assert.DoesNotContain("COALESCE", sql);
        Assert.DoesNotContain("IS NOT NULL", sql);
        Assert.DoesNotContain(" OR ", sql);
    }

    // ------------------------------------------------------------- 6. Host and request mistakes

    [Fact]
    public void One_source_ignoring_query_filters_does_not_lift_them_from_the_rest()
    {
        Filter request = Request(Join("Files", "file", "FileId", "Id", JoinType.Left), "Title", "file.Path");
        IQueryable<TenantDocument> filtered = Data.Documents;
        IQueryable<TenantDocument> unfiltered = Data.Documents.IgnoreQueryFilters();
        Dictionary<string, IQueryable> ignoring = Sources(("Files", Data.Files.IgnoreQueryFilters().OrderBy(file => file.Id)));

        Assert.DoesNotContain("OTHER", Json(filtered.ToListDynamic(request, Sources()).Data));
        Assert.Contains("OTHER", Json(unfiltered.ToListDynamic(request, ignoring).Data));

        Action[] mixed =
        {
            () => filtered.ToListDynamic(request, ignoring),
            () => unfiltered.ToListDynamic(request, Sources()),
            () => filtered.Filter(Request(Join("Files", "file", "FileId", "Id")), ignoring).ToList(),
            () => Guard(filtered, Options(DwTier.Strict)).ToListDynamic(request, ignoring)
        };

        foreach (Action run in mixed)
        {
            Assert.Equal("JoinSource[Files]QueryFiltersMismatch", Assert.Throws<LogicException>(run).Message);
        }

        // A source the request does not join says nothing about it.
        Assert.Equal(1, filtered.ToListDynamic(
            Request(Join("Badges", "badge", "Id", "Id", JoinType.Left), "Title"), ignoring).TotalCount);
    }

    [Fact]
    public void A_number_naming_no_join_type_is_refused()
    {
        Filter request = Request(Join("Badges", "badge", "BadgeId", "Id", (JoinType)7), "Name");
        Summary summary = new() { Joins = request.Joins, GroupBy = new GroupBy { Fields = new List<string> { "Name" } } };

        Action[] runs =
        {
            () => Data.People.ToListDynamic(request, Sources()),
            () => Data.People.ToList(summary, Sources()),
            () => Guard(Data.People, Options(DwTier.Strict)).ToListDynamic(request, Sources())
        };

        foreach (Action run in runs)
        {
            Assert.Equal("JoinMustHasValidType", Assert.Throws<LogicException>(run).Message);
        }
    }

    public static TheoryData<DataType, Operator, object[]> Malformed => new()
    {
        { DataType.Number, Operator.Equal, new object[] { "abc" } },
        { DataType.Number, Operator.Equal, Array.Empty<object>() },
        { DataType.Number, Operator.Between, new object[] { 1 } },
        { DataType.Number, Operator.In, Array.Empty<object>() },
        { DataType.Number, Operator.IsNull, new object[] { 1 } },
        { DataType.Guid, Operator.Equal, new object[] { "abc" } },
        { DataType.Boolean, Operator.Equal, new object[] { "abc" } },
        { DataType.Date, Operator.Equal, new object[] { "abc" } }
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void A_condition_on_a_joined_field_is_refused_as_one_on_the_root_is(DataType type, Operator op, object[] values)
    {
        ConditionGroup On(string field) => new()
        {
            Conditions = new List<Condition>
            {
                new() { Field = field, DataType = type, Operator = op, Values = values.ToList() }
            }
        };

        Filter joined = Request(Join("Badges", "badge", "BadgeId", "Id"), "Name");

        joined.ConditionGroup = On("badge.Level");

        string expected = Assert.Throws<LogicException>(
            () => Data.Badges.ToList(new Filter { ConditionGroup = On("Level") })).Message;

        Assert.Equal(expected, Assert.Throws<LogicException>(() => Data.People.ToListDynamic(joined, Sources())).Message);

        Summary Having(List<JoinBy>? joins) => new()
        {
            Joins = joins,
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "Name" },
                AggregateBy = new List<AggregateBy> { new() { Field = "Id", Aggregator = Aggregator.Maximum, Alias = "Top" } }
            },
            Having = On("Top")
        };

        Assert.Equal(
            Assert.Throws<LogicException>(() => Data.People.ToList(Having(null))).Message,
            Assert.Throws<LogicException>(() => Data.People.ToList(Having(joined.Joins), Sources())).Message);
    }
}
