using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Policies.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// The model, the seed and the request builders behind <see cref="JoinHardeningTests"/>: a staff directory
/// whose navigations, salaries and hidden keys are what a dynamic join could disclose.
/// </summary>
public abstract class JoinHardeningModel : IDisposable
{
    public class Department
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        [DwDenied]
        public string Budget { get; set; } = string.Empty;

        public List<Person> Members { get; set; } = new();
    }

    /// <summary>Nothing of its own is withheld; only what its navigations hold is.</summary>
    public class Person
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int DepartmentId { get; set; }
        public Department? Department { get; set; }
        public List<Remark> Remarks { get; set; } = new();
        public int? BadgeId { get; set; }
    }

    public class Remark
    {
        public int Id { get; set; }
        public int PersonId { get; set; }
        public string Text { get; set; } = string.Empty;

        [DwDenied]
        public string Hidden { get; set; } = string.Empty;
    }

    public class Badge
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public int Level { get; set; }
        public string Payload { get; set; } = string.Empty;
    }

    public class Staff
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int DepartmentId { get; set; }
        public int? ManagerId { get; set; }

        /// <summary>Zero in every row, in a column that may be empty.</summary>
        public int? Never { get; set; } = 0;

        [DwAlias("Hired")]
        public DateTime HiredOn { get; set; } = new(2020, 1, 1);

        [DwGeneralize(GeneralizeMode.Round, Step = 1, AllowAggregate = true, MinGroupSize = 5)]
        public int Salary { get; set; }

        public int Bonus { get; set; }

        [DwNoWhere]
        public int NoWhereKey { get; set; }

        [DwNoSelect]
        public int NoSelectKey { get; set; }

        [DwNoJoin]
        public int NoJoinKey { get; set; }

        [DwDenied]
        public int DeniedKey { get; set; }

        [DwMask(MaskStrategy.Fixed, Text = "***")]
        public string MaskedKey { get; set; } = string.Empty;

        [DwOperators(Allow = new[] { Operator.GreaterThan })]
        public int RangeOnlyKey { get; set; }
    }

    /// <summary>A lookup a caller may read in full, so its key tells what a hidden key joined to it holds.</summary>
    public class Grade
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Mark { get; set; } = string.Empty;
    }

    public class Shift
    {
        public int Id { get; set; }
        public int StaffId { get; set; }
        public int Hours { get; set; }
    }

    public class Part
    {
        public int ShiftId { get; set; }
        public int Line { get; set; }
        public int Minutes { get; set; }
    }

    public class Locker
    {
        public int Id { get; set; }
        public string Tag { get; set; } = string.Empty;
        public string Wing { get; set; } = string.Empty;
    }

    [DwEntity(DefaultOrder = "Name, Id", DefaultOrderAsTiebreak = true)]
    public class Team
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Rank { get; set; }
    }

    public class TenantDocument
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int? FileId { get; set; }
    }

    public class TenantFile
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string Path { get; set; } = string.Empty;
    }

    public readonly record struct Money(decimal Amount);

    /// <summary>Values a caller may use nowhere: the key, one the policy filters by, one with a public name.</summary>
    public class Invoice
    {
        [DwDenied]
        public int Id { get; set; }

        public string Number { get; set; } = string.Empty;
        public int DepartmentId { get; set; }
        public Department? Department { get; set; }

        [DwDenied]
        [DwForceWhere(Operator.Equal, Value = "1")]
        public int Owner { get; set; }

        [DwDenied]
        [DwAlias("Margin")]
        public int Profit { get; set; }

        [DwDenied]
        public byte[] Scan { get; set; } = Array.Empty<byte>();

        [DwDenied]
        [NotMapped]
        public List<string> Tags { get; set; } = new();

        [DwDenied]
        [NotMapped]
        public Money Total { get; set; }

        [DwDenied]
        public DateTime Issued { get; set; } = new(2026, 1, 1);

        public int? AuditorId { get; set; }

        /// <summary>Denied itself, while what is beneath it keeps its own policy.</summary>
        [DwDenied]
        public Department? Auditor { get; set; }

        [DwNoSelect]
        [DwAlias("Price")]
        public int Cost { get; set; }
    }

    /// <summary>A type no caller combines with another.</summary>
    [DwEntity(RequirePolicy = true, RefuseJoins = true)]
    public class Payslip
    {
        public int Id { get; set; }
        public string Month { get; set; } = string.Empty;
    }

    /// <summary>Takes joins again: its own <c>[DwEntity]</c> replaces the one it would inherit.</summary>
    [DwEntity(RequirePolicy = true)]
    public class OpenPayslip : Payslip
    {
    }

    public class InheritedPayslip : Payslip
    {
    }

    [DwEntity(RefuseJoins = true)]
    public class LoosePayslip
    {
        public int Id { get; set; }
    }

    public class Period
    {
        public int Id { get; set; }

        [DwRequireWhere]
        public int Year { get; set; }
    }

    /// <summary>Two key columns a row may leave empty on either side.</summary>
    public class Batch
    {
        public int Id { get; set; }
        public string? Tenant { get; set; }
        public int? Sequence { get; set; }
        public Guid? Run { get; set; }
        public decimal? Rate { get; set; }
        public bool? Closed { get; set; }
        public DayOfWeek? Day { get; set; }
    }

    public class StaffRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int DepartmentId { get; set; }
    }

    public class HeadcountRow
    {
        [Key]
        public int Dept { get; set; }
        public int People { get; set; }
    }

    public sealed class Db : DbContext
    {
        public Db(DbContextOptions<Db> options) : base(options) { }

        public DbSet<Person> People => Set<Person>();
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<Badge> Badges => Set<Badge>();
        public DbSet<Staff> Staff => Set<Staff>();
        public DbSet<Grade> Grades => Set<Grade>();
        public DbSet<Shift> Shifts => Set<Shift>();
        public DbSet<Part> Parts => Set<Part>();
        public DbSet<Locker> Lockers => Set<Locker>();
        public DbSet<Team> Teams => Set<Team>();
        public DbSet<TenantDocument> Documents => Set<TenantDocument>();
        public DbSet<TenantFile> Files => Set<TenantFile>();
        public DbSet<Batch> Batches => Set<Batch>();
        public DbSet<Invoice> Invoices => Set<Invoice>();
        public DbSet<Period> Periods => Set<Period>();
        public DbSet<Payslip> Payslips => Set<Payslip>();

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<Person>().HasMany(person => person.Remarks).WithOne().HasForeignKey(remark => remark.PersonId);
            model.Entity<Part>().HasKey(part => new { part.ShiftId, part.Line });
            model.Entity<Locker>().HasIndex(locker => locker.Tag).IsUnique();
            model.Entity<TenantDocument>().HasQueryFilter(document => document.TenantId == 1);
            model.Entity<TenantFile>().HasQueryFilter(file => file.TenantId == 1);
        }
    }

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    protected Db Data { get; }

    protected JoinHardeningModel()
    {
        _connection.Open();
        Data = new Db(new DbContextOptionsBuilder<Db>().UseSqlite(_connection).Options);
        Data.Database.EnsureCreated();

        Data.Departments.AddRange(
            new Department { Id = 1, Name = "HR", Budget = "BUDGET-LEAK" },
            new Department { Id = 2, Name = "IT", Budget = "BUDGET-LEAK" });

        Data.Badges.AddRange(
            new Badge { Id = 1, Code = "B1", Level = 3, Payload = "wide" },
            new Badge { Id = 2, Code = "B2", Level = 7, Payload = "wide" });

        for (int i = 1; i <= 3; i++)
        {
            Data.People.Add(new Person
            {
                Id = i,
                Name = "P" + i,
                DepartmentId = i % 2 + 1,
                BadgeId = i == 3 ? null : i,
                Remarks = { new Remark { Id = i, Text = "seen", Hidden = "REMARK-LEAK" } }
            });
        }

        for (int i = 1; i <= 9; i++)
        {
            Data.Grades.Add(new Grade { Id = i, Title = "G" + i, Mark = "M" + i });
        }

        for (int i = 1; i <= 12; i++)
        {
            Data.Staff.Add(new Staff
            {
                Id = i,
                Name = "S" + i,
                DepartmentId = i % 2 + 1,
                ManagerId = i == 1 ? null : 1,
                Salary = 1000 + i,
                Bonus = i,
                NoWhereKey = i % 9 + 1,
                NoSelectKey = i % 9 + 1,
                NoJoinKey = i % 9 + 1,
                DeniedKey = i % 9 + 1,
                MaskedKey = "M" + (i % 9 + 1),
                RangeOnlyKey = i % 9 + 1
            });

            Data.Lockers.Add(new Locker { Id = i, Tag = "S" + i, Wing = i <= 6 ? "East" : "West" });
        }

        // Every member of staff works six shifts of two parts each.
        for (int i = 0; i < 72; i++)
        {
            Data.Shifts.Add(new Shift { Id = i + 1, StaffId = i % 12 + 1, Hours = 8 });
            Data.Parts.AddRange(
                new Part { ShiftId = i + 1, Line = 1, Minutes = 10 },
                new Part { ShiftId = i + 1, Line = 2, Minutes = 20 });
        }

        Data.Teams.AddRange(
            new Team { Id = 1, Name = "Red", Rank = 1 },
            new Team { Id = 2, Name = "Blue", Rank = 1 });

        Data.Documents.AddRange(
            new TenantDocument { Id = 1, TenantId = 1, Title = "mine", FileId = 1 },
            new TenantDocument { Id = 2, TenantId = 2, Title = "OTHER-TENANT", FileId = 2 });

        Data.Files.AddRange(
            new TenantFile { Id = 1, TenantId = 1, Path = "/mine" },
            new TenantFile { Id = 2, TenantId = 2, Path = "/OTHER-TENANT" });

        for (int i = 1; i <= 8; i++)
        {
            Data.Invoices.Add(new Invoice
            {
                Id = i,
                Number = "N" + i,
                DepartmentId = i <= 6 ? 1 : 2,
                AuditorId = 2,
                Owner = i is 6 or 8 ? 2 : 1,
                Profit = i,
                Cost = i
            });
        }

        Data.Payslips.AddRange(new Payslip { Id = 1, Month = "May" }, new Payslip { Id = 2, Month = "June" });
        Data.Periods.Add(new Period { Id = 1, Year = 2026 });

        Guid run = new("11111111-1111-1111-1111-111111111111");

        Data.Batches.AddRange(
            new Batch { Id = 1, Tenant = "A", Sequence = 1, Run = run, Rate = 1.5m, Closed = true, Day = DayOfWeek.Monday },
            new Batch { Id = 2, Tenant = "A", Sequence = null, Run = null, Rate = null, Closed = null, Day = null },
            new Batch { Id = 3, Tenant = null, Sequence = 1, Run = run, Rate = 1.5m, Closed = true, Day = DayOfWeek.Monday },

            // What an empty key must not be mistaken for: the value each type starts at.
            new Batch { Id = 4, Tenant = string.Empty, Sequence = 0, Run = Guid.Empty, Rate = 0m, Closed = false, Day = DayOfWeek.Sunday });

        Data.SaveChanges();
        Data.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        Data.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    protected Dictionary<string, IQueryable> Sources(params (string Name, IQueryable Source)[] replaced)
    {
        Dictionary<string, IQueryable> sources = new()
        {
            ["People"] = Data.People,
            ["Departments"] = Data.Departments,
            ["Badges"] = Data.Badges,
            ["Staff"] = Data.Staff,
            ["Grades"] = Data.Grades,
            ["Shifts"] = Data.Shifts,
            ["Parts"] = Data.Parts,
            ["Lockers"] = Data.Lockers,
            ["Teams"] = Data.Teams,
            ["Files"] = Data.Files,
            ["Periods"] = Data.Periods,
            ["Payslips"] = Data.Payslips,
            ["Batches"] = Data.Batches
        };

        foreach ((string name, IQueryable source) in replaced)
        {
            sources[name] = source;
        }

        return sources;
    }

    protected static JoinBy Join(
        string target, string alias, string left, string right, JoinType type = JoinType.Inner, int sort = 1) =>
        new()
        {
            Sort = sort,
            Type = type,
            Target = target,
            Alias = alias,
            On = new List<JoinCondition> { new() { LeftField = left, RightField = right } }
        };

    protected static Filter Request(JoinBy join, params string[] selects) =>
        Request(new List<JoinBy> { join }, selects);

    protected static Filter Request(List<JoinBy> joins, params string[] selects) =>
        new() { Joins = joins, Selects = selects.Length == 0 ? null : selects.ToList() };

    protected static DwPolicyContext Caller() =>
        new DwPolicyContext().WithSubject(DwSubjectKind.User, "u-1").WithSubject(DwSubjectKind.Role, "clerk");

    protected static DwPolicyOptions Options(DwTier tier, int floor = 1, bool manyToMany = false, bool dryRun = false)
    {
        DwPolicyOptions options = new() { Tier = tier, IncludeTraceInResult = true, DryRun = dryRun };

        options.Caps.MinGroupSize = floor;
        options.Caps.AllowManyToManyJoins = manyToMany;

        return options;
    }

    protected static PolicyResolver Attributes() =>
        new(new IDwPolicyProvider[] { new AttributePolicyProvider() });

    /// <summary>A resolver reading the attributes and the given stored rules, with a context prepared on both.</summary>
    protected static async Task<(PolicyResolver Resolver, DwPolicyContext Caller)> Stored(
        DwPolicyOptions options, params PolicyRule[] rules)
    {
        InMemoryPolicyStore store = new InMemoryPolicyStore(
            name => typeof(JoinHardeningModel).Assembly.GetType(name)).Seed(rules);

        StorePolicyProvider provider = await StorePolicyProvider.CreateAsync(store, options, autoRefresh: false);

        return (
            new PolicyResolver(new IDwPolicyProvider[] { new AttributePolicyProvider(), provider }),
            await provider.PrepareAsync(Caller(), default));
    }

    protected static PolicyRule Deny<TEntity>(string field, PolicyFeature features) =>
        new(DwSubjectKind.Role, "clerk", typeof(TEntity).FullName!, field, features, PolicyEffect.Deny);

    private static readonly JsonSerializerOptions Cyclic = new() { ReferenceHandler = ReferenceHandler.IgnoreCycles };

    protected static string Json(object? value) => JsonSerializer.Serialize(value, Cyclic);
}
