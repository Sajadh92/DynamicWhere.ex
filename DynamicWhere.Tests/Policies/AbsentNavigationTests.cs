using System.Linq.Dynamic.Core;
using System.Text.Json;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// Paths through a navigation that is not there. A database answers null beneath one: reading that null as a
/// plain value threw from a grouping, an aggregate and a projection inside a collection, and rows in memory
/// threw from every clause.
/// </summary>
public sealed class AbsentNavigationTests : IDisposable
{
    public enum Kind { Junior, Senior }

    public class Office
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Floor { get; set; }
    }

    public class Task
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Hours { get; set; }
        public int BossId { get; set; }
    }

    public class Boss
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Grade { get; set; }
        public int? Extra { get; set; }
        public DateTime Born { get; set; }
        public Kind Kind { get; set; }
        public bool Active { get; set; }
        public int? OfficeId { get; set; }
        public Office? Office { get; set; }
        public List<Task> Tasks { get; set; } = new();
    }

    public class Member
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string BossName { get; set; } = string.Empty;
        public int TeamId { get; set; }
        public int? BossId { get; set; }
        public Boss? Boss { get; set; }
        public int? DeputyId { get; set; }
        public Boss? Deputy { get; set; }
        public DateTime Hired { get; set; }
        public DateTime? Ended { get; set; }
    }

    public class Team
    {
        public int Id { get; set; }
        public List<Member> Members { get; set; } = new();
    }

    private sealed class Db : DbContext
    {
        public Db(DbContextOptions<Db> options) : base(options) { }

        public DbSet<Team> Teams => Set<Team>();
        public DbSet<Member> Members => Set<Member>();

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<Member>().HasOne(member => member.Boss).WithMany().HasForeignKey(member => member.BossId);
            model.Entity<Member>().HasOne(member => member.Deputy).WithMany().HasForeignKey(member => member.DeputyId);
        }
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Db _db;
    private readonly IQueryable<Member> _memory;
    private readonly IQueryable<Team> _teams;

    public AbsentNavigationTests()
    {
        _connection.Open();
        _db = new Db(new DbContextOptionsBuilder<Db>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        Boss first = new()
        {
            Id = 1, Name = "Ann", Grade = 5, Extra = 1, Born = new(1980, 2, 3), Kind = Kind.Senior, Active = true,
            Office = new Office { Id = 1, Name = "North", Floor = 3 },
            Tasks = { new Task { Id = 1, Name = "plan", Hours = 4 }, new Task { Id = 2, Name = "hire", Hours = 2 } }
        };
        Boss second = new() { Id = 2, Name = "Ben", Grade = 7, Born = new(1990, 2, 3) };

        _db.Add(new Team
        {
            Id = 1,
            Members =
            {
                new Member { Id = 1, Name = "M1", BossName = "x", Boss = first, Deputy = second, Hired = new(2020, 1, 1), Ended = new(2021, 1, 1) },
                new Member { Id = 2, Name = "M2", BossName = "y", Boss = second, Hired = new(2021, 1, 1) },
                new Member { Id = 3, Name = "M3", BossName = "z", Hired = new(2021, 5, 1) }
            }
        });

        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        _teams = _db.Teams.AsNoTrackingWithIdentityResolution()
            .Include(team => team.Members).ThenInclude(member => member.Boss).ThenInclude(boss => boss!.Office)
            .Include(team => team.Members).ThenInclude(member => member.Boss).ThenInclude(boss => boss!.Tasks)
            .Include(team => team.Members).ThenInclude(member => member.Deputy)
            .ToList().AsQueryable();
        _memory = _teams.Single().Members.OrderBy(member => member.Id).ToList().AsQueryable();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value);

    private static Summary Grouped(string[] fields, params (string Alias, string? Field, Aggregator Aggregator)[] aggregates) => new()
    {
        GroupBy = new GroupBy
        {
            Fields = fields.ToList(),
            AggregateBy = aggregates
                .Select(a => new AggregateBy { Alias = a.Alias, Field = a.Field, Aggregator = a.Aggregator }).ToList()
        },
        Orders = fields.Select((field, sort) => new OrderBy { Sort = sort, Field = field }).ToList()
    };

    /// <summary>The same answer from the database and from memory.</summary>
    private string Agreed(Func<IQueryable<Member>, object?> run)
    {
        string database = Json(run(_db.Members));

        Assert.Equal(database, Json(run(_memory)));

        return database;
    }

    [Theory]
    [InlineData("Boss.Name", "null,\"Ann\",\"Ben\"")]
    [InlineData("Boss.Grade", "null,5,7")]
    [InlineData("Boss.Born", "null,\"1980-02-03T00:00:00\",\"1990-02-03T00:00:00\"")]
    [InlineData("Boss.Born.Year", "null,1980,1990")]
    [InlineData("Boss.Kind", "null,0,1")]
    [InlineData("Boss.Active", "null,false,true")]
    [InlineData("Boss.Office.Floor", "null,3")]
    [InlineData("Ended.Value.Year", "null,2021")]
    [InlineData("Hired.Year", "2020,2021")]
    public void A_group_beneath_an_absent_navigation_is_the_group_of_null(string field, string keys)
    {
        string column = field.Replace(".", string.Empty);

        string rows = Agreed(members => members.ToList(Grouped(new[] { field })).Data);

        Assert.Equal("[" + string.Join(",", keys.Split(',').Select(key => $"{{\"{column}\":{key}}}")) + "]", rows);

        // And as one field of several, where the key is an object.
        Assert.Contains($"\"{column}\":", Agreed(members => members.ToList(Grouped(new[] { "Id", field })).Data));
    }

    [Fact]
    public async System.Threading.Tasks.Task Every_summary_method_takes_such_a_group()
    {
        Summary summary = Grouped(new[] { "Boss.Grade" }, ("Count", null, Aggregator.Count));

        summary.Having = new ConditionGroup
        {
            Conditions = new List<Condition>
            {
                new() { Field = "Count", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = new List<object> { 0 } }
            }
        };

        const string expected = "[{\"BossGrade\":null,\"Count\":1},{\"BossGrade\":5,\"Count\":1},{\"BossGrade\":7,\"Count\":1}]";

        Assert.Equal(expected, Json(_db.Members.ToList(summary).Data));
        Assert.Equal(expected, Json((await _db.Members.ToListAsync(summary)).Data));
        Assert.Equal(expected, Json(_db.Members.Summary(summary).ToDynamicList()));
        Assert.Equal(3, _db.Members.Group(summary.GroupBy!).Count());
    }

    [Theory]
    [InlineData(Aggregator.Minimum, "Boss.Grade", "5,7,null")]
    [InlineData(Aggregator.Maximum, "Boss.Grade", "5,7,null")]
    [InlineData(Aggregator.Average, "Boss.Grade", "5,7,null")]
    [InlineData(Aggregator.Sumation, "Boss.Grade", "5,7,0")]
    [InlineData(Aggregator.FirstOrDefault, "Boss.Grade", "5,7,null")]
    [InlineData(Aggregator.LastOrDefault, "Boss.Office.Floor", "3,null,null")]
    [InlineData(Aggregator.Minimum, "Boss.Kind", "1,0,null")]
    [InlineData(Aggregator.Maximum, "Boss.Name", "\"Ann\",\"Ben\",null")]
    public void An_aggregate_beneath_an_absent_navigation_has_no_value_to_report(Aggregator aggregator, string field, string values)
    {
        string rows = Agreed(members => members.ToList(Grouped(new[] { "Id" }, ("Value", field, aggregator))).Data);

        Assert.Equal(
            "[" + string.Join(",", values.Split(',').Select((value, i) => $"{{\"Id\":{i + 1},\"Value\":{value}}}")) + "]", rows);

        // Over one group the values that are there are the ones read.
        if (aggregator is Aggregator.Minimum or Aggregator.Maximum && field == "Boss.Grade")
        {
            Assert.Contains(
                aggregator == Aggregator.Minimum ? "\"Value\":5" : "\"Value\":7",
                Agreed(members => members.ToList(Grouped(new[] { "TeamId" }, ("Value", field, aggregator))).Data));
        }
    }

    [Fact]
    public void Fields_ending_in_the_same_name_group_together()
    {
        Assert.Equal(
            "[{\"Name\":\"M1\",\"DeputyName\":\"Ben\",\"Count\":1},{\"Name\":\"M2\",\"DeputyName\":null,\"Count\":1},{\"Name\":\"M3\",\"DeputyName\":null,\"Count\":1}]",
            Agreed(members => members.ToList(Grouped(new[] { "Name", "Deputy.Name" }, ("Count", null, Aggregator.Count))).Data));

        Assert.Equal(
            "[{\"BossGrade\":null,\"DeputyGrade\":null,\"Id\":3},{\"BossGrade\":5,\"DeputyGrade\":7,\"Id\":1},{\"BossGrade\":7,\"DeputyGrade\":null,\"Id\":2}]",
            Agreed(members => members.ToList(Grouped(new[] { "Boss.Grade", "Deputy.Grade", "Id" })).Data));
    }

    [Fact]
    public void Two_columns_of_one_name_are_refused_where_one_was_lost()
    {
        Summary aliased = Grouped(new[] { "Boss.Grade" }, ("bossGrade", null, Aggregator.Count));
        Summary doubled = Grouped(new[] { "BossName", "Boss.Name" });

        foreach (IQueryable<Member> members in new[] { _db.Members, _memory })
        {
            Assert.Equal(
                "AggregationAlias[bossGrade]CannotBeUsedInGroupByFields",
                Assert.Throws<LogicException>(() => members.ToList(aliased)).Message);
            Assert.Equal(
                ErrorCode.GroupByFieldsMustBeUnique, Assert.Throws<LogicException>(() => members.ToList(doubled)).Message);
        }
    }

    [Theory]
    [InlineData("Boss.Name")]
    [InlineData("Boss.Grade")]
    [InlineData("Boss.Extra")]
    [InlineData("Boss.Born.Year")]
    [InlineData("Boss.Office.Name")]
    [InlineData("Boss.Office.Floor")]
    [InlineData("Ended.Value.Year")]
    public void A_projection_and_an_order_read_null_beneath_what_is_absent(string field)
    {
        foreach (Direction direction in new[] { Direction.Ascending, Direction.Descending })
        {
            Agreed(members => members.ToListDynamic(new Filter
            {
                Selects = new List<string> { "Id", field },
                Orders = new List<OrderBy> { new() { Field = field, Direction = direction }, new() { Sort = 1, Field = "Id" } }
            }).Data);
        }
    }

    [Theory]
    [InlineData("Members.Boss.Name", "{\"Boss\":{\"Name\":null}}")]
    [InlineData("Members.Boss.Grade", "{\"Boss\":{\"Grade\":null}}")]
    [InlineData("Members.Boss.Born", "{\"Boss\":{\"Born\":null}}")]
    [InlineData("Members.Boss.Office.Floor", "{\"Boss\":{\"Office\":{\"Floor\":null}}}")]
    [InlineData("Members.Boss.Extra", "{\"Boss\":{\"Extra\":null}}")]
    [InlineData("Members.Id", "{\"Id\":3}")]
    public void A_projection_inside_a_collection_reads_null_beneath_what_is_absent(string field, string absent)
    {
        Filter filter = new() { Selects = new List<string> { "Id", field } };

        string database = Json(_db.Teams.ToListDynamic(filter).Data);

        Assert.Contains(absent, database);
        Assert.Equal(database, Json(_teams.ToListDynamic(filter).Data));
    }

    [Fact]
    public void A_collection_that_is_not_there_in_memory_is_read_as_nothing()
    {
        IQueryable<Member> members = new[]
        {
            new Member { Id = 1, Boss = new Boss { Tasks = null! } },
            new Member { Id = 2 },
            new Member { Id = 3, Boss = new Boss { Tasks = { new Task { Hours = 4, Name = "plan" } } } }
        }.AsQueryable();

        Assert.Equal(
            "[{\"Boss\":{\"Tasks\":null}},{\"Boss\":{\"Tasks\":null}},{\"Boss\":{\"Tasks\":[{\"Name\":\"plan\"}]}}]",
            Json(members.ToListDynamic(new Filter { Selects = new List<string> { "Boss.Tasks.Name" } }).Data));

        Filter hours = new()
        {
            ConditionGroup = new ConditionGroup
            {
                Conditions = new List<Condition>
                {
                    new() { Field = "Boss.Tasks.Hours", DataType = DataType.Number, Operator = Operator.Equal, Values = new List<object> { 4 } }
                }
            }
        };

        Assert.Equal(3, Assert.Single(members.ToList(hours).Data).Id);

        foreach (string field in new[] { "Boss.Tasks.Hours", "Boss.Tasks.Name" })
        {
            Assert.Equal(3, members.ToList(new Filter
            {
                Orders = new List<OrderBy> { new() { Field = field, Direction = Direction.Descending } }
            }).Data[0].Id);
        }
    }

    public static TheoryData<string, DataType, object> Fields => new()
    {
        { "Boss.Name", DataType.Text, "Ann" },
        { "Boss.Grade", DataType.Number, 5 },
        { "Boss.Extra", DataType.Number, 1 },
        { "Boss.Born", DataType.DateTime, "1980-02-03" },
        { "Boss.Born.Year", DataType.Number, 1980 },
        { "Boss.Kind", DataType.Enum, "Senior" },
        { "Boss.Active", DataType.Boolean, true },
        { "Boss.Office.Name", DataType.Text, "North" },
        { "Boss.Office.Floor", DataType.Number, 3 },
        { "Ended.Value.Year", DataType.Number, 2021 },
        { "Boss.Tasks.Name", DataType.Text, "plan" },
        { "Boss.Tasks.Hours", DataType.Number, 2 }
    };

    [Theory]
    [MemberData(nameof(Fields))]
    public void Every_operator_answers_in_memory_as_the_database_does(string field, DataType type, object value)
    {
        int compared = 0;

        foreach (Operator op in Enum.GetValues<Operator>())
        {
            List<object> values = op switch
            {
                Operator.IsNull or Operator.IsNotNull => new(),
                Operator.Between or Operator.NotBetween => new() { value, value },
                _ => new() { value }
            };

            Filter filter = new()
            {
                ConditionGroup = new ConditionGroup
                {
                    Conditions = new List<Condition> { new() { Field = field, DataType = type, Operator = op, Values = values } }
                },
                Orders = new List<OrderBy> { new() { Field = "Id" } }
            };

            string Run(IQueryable<Member> members)
            {
                try
                {
                    return string.Join(",", members.ToList(filter).Data.Select(member => member.Id));
                }
                catch (LogicException refused)
                {
                    return refused.Message;
                }
                catch (System.Linq.Dynamic.Core.Exceptions.ParseException unread)
                {
                    // A pattern has no meaning on an enum, for either.
                    return $"[{unread.Message}]";
                }
            }

            string database = Run(_db.Members);

            Assert.True(database == Run(_memory), $"{field} {op}: database [{database}], memory [{Run(_memory)}]");

            compared += database.Contains('[') ? 0 : 1;
        }

        Assert.True(compared >= 4, $"{field}: {compared} operators ran");
    }
}
