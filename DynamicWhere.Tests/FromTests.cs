using System.Collections;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Audit;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Discovery;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Policies.Validation;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace DynamicWhere.Tests;

public sealed class FromTests
{
    // ------------------------------------------------------------------ test domain

    private sealed class FromCustomer
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
    }

    private sealed class FromOrder
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public decimal Total { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    [DwEntity(RequirePolicy = true)]
    private sealed class ProtectedInvoice
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public string TenantId { get; set; } = string.Empty;

        [DwForceWhere(Operator.Equal, ContextValue = "tenant")]
        public string TenantScope { get => TenantId; set => TenantId = value; }

        [DwMask(MaskStrategy.Full)]
        public string SecretNote { get; set; } = string.Empty;

        [DwNoSelect]
        public string InternalCode { get; set; } = string.Empty;

        public decimal Amount { get; set; }
        public string Region { get; set; } = string.Empty;
    }

    [DwEntity(RequirePolicy = true, RefuseFrom = true)]
    private sealed class JoinOnlyLookup
    {
        public int Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    [DwEntity(RequirePolicy = true, RefuseJoins = true)]
    private sealed class FromOnlyLedger
    {
        public int Id { get; set; }
        public string Reference { get; set; } = string.Empty;
    }

    [DwEntity(RefuseFrom = true)]
    private sealed class RefuseFromWithoutRequirePolicy
    {
        public int Id { get; set; }
    }

    private sealed class FromDbContext : DbContext
    {
        public FromDbContext(DbContextOptions<FromDbContext> options) : base(options) { }
        public DbSet<FromCustomer> Customers => Set<FromCustomer>();
        public DbSet<FromOrder> Orders => Set<FromOrder>();
        public DbSet<ProtectedInvoice> Invoices => Set<ProtectedInvoice>();
    }

    private static async Task<(SqliteConnection Connection, FromDbContext Db, IReadOnlyDictionary<string, IQueryable> Sources)> OpenSqliteAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var dbOptions = new DbContextOptionsBuilder<FromDbContext>().UseSqlite(connection).Options;
        var db = new FromDbContext(dbOptions);
        await db.Database.EnsureCreatedAsync();

        var (customers, orders, invoices, _, _) = Seed();
        db.Customers.AddRange(customers);
        db.Orders.AddRange(orders);
        db.Invoices.AddRange(invoices);
        await db.SaveChangesAsync();

        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["customers"] = db.Customers.AsNoTracking(),
            ["orders"] = db.Orders.AsNoTracking(),
            ["invoices"] = db.Invoices.AsNoTracking()
        };

        return (connection, db, sources);
    }

    private static (List<FromCustomer> Customers, List<FromOrder> Orders, List<ProtectedInvoice> Invoices, List<JoinOnlyLookup> Lookups, List<FromOnlyLedger> Ledgers) Seed()
    {
        var customers = new List<FromCustomer>
        {
            new() { Id = 1, Name = "Alice", Email = "alice@test.io", Region = "North" },
            new() { Id = 2, Name = "Bob", Email = "bob@test.io", Region = "South" },
            new() { Id = 3, Name = "Charlie", Email = "charlie@test.io", Region = "North" }
        };

        var orders = new List<FromOrder>
        {
            new() { Id = 10, CustomerId = 1, Total = 100m, Status = "Paid" },
            new() { Id = 11, CustomerId = 1, Total = 50m, Status = "Pending" },
            new() { Id = 12, CustomerId = 2, Total = 200m, Status = "Paid" },
            new() { Id = 13, CustomerId = 3, Total = 75m, Status = "Paid" }
        };

        var invoices = new List<ProtectedInvoice>
        {
            new() { Id = 100, CustomerId = 1, TenantId = "t1", SecretNote = "S1", InternalCode = "IC1", Amount = 10m, Region = "North" },
            new() { Id = 101, CustomerId = 2, TenantId = "t1", SecretNote = "S22", InternalCode = "IC2", Amount = 20m, Region = "North" },
            new() { Id = 102, CustomerId = 3, TenantId = "t2", SecretNote = "S333", InternalCode = "IC3", Amount = 30m, Region = "South" },
            new() { Id = 103, CustomerId = 1, TenantId = "t1", SecretNote = "S4444", InternalCode = "IC4", Amount = 40m, Region = "North" },
            new() { Id = 104, CustomerId = 2, TenantId = "t1", SecretNote = "S55555", InternalCode = "IC5", Amount = 50m, Region = "North" },
            new() { Id = 105, CustomerId = 3, TenantId = "t1", SecretNote = "S666666", InternalCode = "IC6", Amount = 60m, Region = "North" }
        };

        var lookups = new List<JoinOnlyLookup>
        {
            new() { Id = 1, Label = "VIP" },
            new() { Id = 2, Label = "Standard" }
        };

        var ledgers = new List<FromOnlyLedger>
        {
            new() { Id = 1, Reference = "LDG-001" }
        };

        return (customers, orders, invoices, lookups, ledgers);
    }

    private static IReadOnlyDictionary<string, IQueryable> BuildSources()
    {
        var (customers, orders, invoices, lookups, ledgers) = Seed();
        return new Dictionary<string, IQueryable>(StringComparer.Ordinal) // intentionally case-sensitive to verify engine
        {
            ["Customers"] = customers.AsQueryable(),
            ["Orders"] = orders.AsQueryable(),
            ["Invoices"] = invoices.AsQueryable(),
            ["Lookups"] = lookups.AsQueryable(),
            ["Ledgers"] = ledgers.AsQueryable()
        };
    }

    private static DwPolicyContext TenantContext(string tenant = "t1", bool dryRun = false)
    {
        var ctx = new DwPolicyContext { DryRun = dryRun }
            .WithValue("tenant", tenant);
        ctx.MarkPrepared();
        return ctx;
    }

    private static PolicyResolver AttrResolver() => new(new IDwPolicyProvider[] { new AttributePolicyProvider() });

    /// <summary>A join of the SQLite sources' customers, as <c>c</c>, on the root's <paramref name="leftField"/>.</summary>
    private static JoinBy CustomersOf(string leftField, JoinType type = JoinType.Inner) => new()
    {
        Sort = 1,
        Type = type,
        Target = "customers",
        Alias = "c",
        On = new() { new JoinCondition { LeftField = leftField, RightField = "Id" } }
    };

    /// <summary>The customers of the North, united with Bob: all three, in two sets.</summary>
    private static Segment NorthOrBob(string? from) => new()
    {
        From = from,
        ConditionSets = new()
        {
            new ConditionSet
            {
                Sort = 1,
                Intersection = Intersection.Union,
                ConditionGroup = new ConditionGroup
                {
                    Conditions = new() { new Condition { Field = "Region", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "North" } } }
                }
            },
            new ConditionSet
            {
                Sort = 2,
                Intersection = Intersection.Union,
                ConditionGroup = new ConditionGroup
                {
                    Conditions = new() { new Condition { Field = "Name", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "Bob" } } }
                }
            }
        },
        Orders = new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
    };

    /// <summary>A query that says its rows are of a class and is no <see cref="IQueryable{T}"/> of it.</summary>
    private sealed class Untyped : IQueryable
    {
        private readonly IQueryable _inner;

        public Untyped(IQueryable inner) => _inner = inner;

        public Type ElementType => _inner.ElementType;

        public Expression Expression => _inner.Expression;

        public IQueryProvider Provider => _inner.Provider;

        public IEnumerator GetEnumerator() => _inner.GetEnumerator();
    }

    /// <summary>Awaits a call that must hand its failure back in the task, never throw it at the call.</summary>
    private static async Task<TException> FaultsAsync<TException>(Func<Task> call) where TException : Exception
    {
        Task task;

        try
        {
            task = call();
        }
        catch (Exception thrown)
        {
            Assert.Fail($"Thrown at the call instead of in the task: {thrown.GetType().Name}: {thrown.Message}");
            throw;
        }

        return await Assert.ThrowsAsync<TException>(() => task);
    }

    // ------------------------------------------------------------------ 1. Clone & JSON

    [Fact]
    public void Clone_CopiesFrom_OnAllThreeShapes()
    {
        var filter = new Filter { From = "Orders" };
        var summary = new Summary { From = "Orders", GroupBy = new GroupBy { Fields = new() { "Status" } } };
        var segment = new Segment { From = "Orders" };

        Assert.Equal("Orders", filter.Clone().From);
        Assert.Equal("Orders", summary.Clone().From);
        Assert.Equal("Orders", segment.Clone().From);
    }

    [Fact]
    public void JsonBinding_ReadsFrom_CaseInsensitive()
    {
        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        var filter = JsonSerializer.Deserialize<Filter>("""{"from":"orders","selects":["Id","Total"]}""", opts);
        var summary = JsonSerializer.Deserialize<Summary>("""{"from":"orders","groupBy":{"fields":["Status"]}}""", opts);
        var segment = JsonSerializer.Deserialize<Segment>("""{"from":"orders","conditionSets":[]}""", opts);

        Assert.Equal("orders", filter?.From);
        Assert.Equal("orders", summary?.From);
        Assert.Equal("orders", segment?.From);
    }

    [Fact]
    public void A_request_without_From_serializes_it_as_null()
    {
        // The wire shape of all three requests gained a member, written as null like Joins before it.
        Assert.StartsWith("{\"From\":null,", JsonSerializer.Serialize(new Filter()));
        Assert.StartsWith("{\"From\":null,", JsonSerializer.Serialize(new Summary()));
        Assert.StartsWith("{\"From\":null,", JsonSerializer.Serialize(new Segment()));
    }

    [Fact]
    public async Task A_typed_call_reads_its_own_source_whatever_From_says()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        // Plain, in memory and on a database: the rows are customers though From names another table,
        // a closed one, or nothing the host listed.
        FilterResult<FromCustomer> plain = db.Customers.AsNoTracking().ToList(new Filter { From = "orders" });
        Assert.Equal(new[] { "Alice", "Bob", "Charlie" }, plain.Data.Select(c => c.Name).OrderBy(n => n));
        Assert.Equal(3, Seed().Customers.AsQueryable().ToList(new Filter { From = "NonExistentTable" }).TotalCount);
        Assert.Equal(3, db.Customers.AsNoTracking().ToListDynamic(new Filter { From = "invoices", Selects = new() { "Name" } }).TotalCount);

        // Joined: the root stays the typed one.
        FilterResult<dynamic> joined = db.Orders.AsNoTracking().ToListDynamic(
            new Filter
            {
                From = "customers",
                Joins = new() { CustomersOf("CustomerId") },
                Selects = new() { "Id", "c.Name" },
                Orders = new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
            },
            sources);
        Assert.Equal(new[] { 10, 11, 12, 13 }, joined.Data.Select(row => (int)row.Id));

        // Summary and Segment.
        SummaryResult grouped = db.Orders.AsNoTracking().ToList(new Summary
        {
            From = "customers",
            GroupBy = new GroupBy
            {
                Fields = new() { "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "Cnt" } }
            }
        });
        Assert.Equal(2, grouped.TotalCount);

        SegmentResult<FromCustomer> segment = await db.Customers.AsNoTracking().ToListAsync(NorthOrBob("orders"));
        Assert.Equal(3, segment.TotalCount);
        Assert.All(segment.Data, row => Assert.IsType<FromCustomer>(row));

        // A typed query taken from the dictionary is typed from then on.
        Assert.Equal(3, sources.From<FromCustomer>("customers").ToList(new Filter { From = "orders" }).TotalCount);

        // Guarded and typed: the tenant's invoices, not the orders From names, and no refusal for a closed name.
        var options = new DwPolicyOptions { Tier = DwTier.Strict };
        FilterResult<dynamic> guarded = db.Invoices.AsNoTracking()
            .ApplyPolicy(TenantContext("t1"), options, AttrResolver())
            .ToListDynamic(new Filter { From = "orders", Selects = new() { "Id" } });
        Assert.Equal(new[] { 100, 101, 103, 104, 105 }, guarded.Data.Select(row => (int)row.Id).OrderBy(id => id));

        var simulated = PolicySimulator.Simulate<ProtectedInvoice>(
            new Filter { From = "Lookups", Selects = new() { "Id" } }, TenantContext("t1"), options, AttrResolver());
        Assert.True(simulated.WouldRun);
    }

    // ------------------------------------------------------------------ 2. Unguarded dictionary extensions

    [Fact]
    public void Unguarded_ToListDynamic_ResolvesCaseInsensitiveAndTrimmed()
    {
        var sources = BuildSources();
        var filter = new Filter
        {
            From = "  oRdErS  ",
            ConditionGroup = new ConditionGroup
            {
                Conditions = new()
                {
                    new Condition { Field = "Status", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "Paid" } }
                }
            },
            Orders = new() { new OrderBy { Sort = 1, Field = "Total", Direction = Direction.Descending } },
            Selects = new() { "Id", "Total" }
        };

        FilterResult<dynamic> result = sources.ToListDynamic(filter);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(3, result.Data.Count);
        Assert.Equal(12, (int)result.Data[0].Id);
    }

    [Fact]
    public async Task Unguarded_ToListAsyncDynamic_ReadsTheNamedTable_WithALiveToken()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        var result = await sources.ToListAsyncDynamic(new Filter { From = "Customers", Selects = new() { "Name" } }, CancellationToken.None);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(new[] { "Alice", "Bob", "Charlie" }, result.Data.Select(row => (string)row.Name).OrderBy(n => n));
    }

    [Fact]
    public void Unguarded_FilterDynamic_ReturnsComposableQueryable()
    {
        var sources = BuildSources();
        var query = sources.FilterDynamic(new Filter { From = "Customers", Selects = new() { "Id", "Name" } });
        var rows = query.Cast<object>().ToList();
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void Unguarded_From_WithJoins_ReusesSameSourcesDictionary()
    {
        var sources = BuildSources();
        var filter = new Filter
        {
            From = "Orders",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Customers",
                    Alias = "c",
                    On = new() { new JoinCondition { LeftField = "CustomerId", RightField = "Id" } }
                }
            },
            Selects = new() { "Id", "Total", "c.Name" },
            Orders = new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        var result = sources.ToListDynamic(filter);
        Assert.Equal(4, result.TotalCount);
        Assert.Equal("Alice", (string)result.Data[0].c.Name);
        Assert.Equal("Bob", (string)result.Data[2].c.Name);
    }

    [Fact]
    public void Unguarded_From_SelfJoin_Works()
    {
        var sources = BuildSources();
        var filter = new Filter
        {
            From = "Customers",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "Customers",
                    Alias = "peer",
                    On = new() { new JoinCondition { LeftField = "Region", RightField = "Region" } }
                }
            },
            Selects = new() { "Name", "peer.Name" }
        };

        var result = sources.ToListDynamic(filter);
        Assert.Equal(5, result.TotalCount); // North: 2x2=4, South: 1x1=1
    }

    [Fact]
    public async Task Unguarded_Summary_SyncAndAsync_AndQueryable()
    {
        var sources = BuildSources();
        var summary = new Summary
        {
            From = "Orders",
            GroupBy = new GroupBy
            {
                Fields = new() { "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Sumation, Field = "Total", Alias = "SumTotal" } }
            },
            Orders = new() { new OrderBy { Sort = 1, Field = "Status", Direction = Direction.Ascending } }
        };

        var sync = sources.ToList(summary);
        var q = sources.Summary(summary).Cast<object>().ToList();

        Assert.Equal(2, sync.TotalCount);
        Assert.Equal(2, q.Count);
        Assert.Equal(375m, (decimal)sync.Data[0].SumTotal);

        var (connection, db, efSources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        var asyncRes = await efSources.ToListAsync(new Summary
        {
            From = "orders",
            GroupBy = new GroupBy
            {
                Fields = new() { "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "Cnt" } }
            }
        }, CancellationToken.None);

        Assert.Equal(2, asyncRes.TotalCount);
    }

    [Fact]
    public async Task Unguarded_Segment_ToListAsync_Works()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        var segment = new Segment
        {
            From = "Customers",
            ConditionSets = new()
            {
                new ConditionSet
                {
                    Sort = 1,
                    Intersection = Intersection.Union,
                    ConditionGroup = new ConditionGroup
                    {
                        Conditions = new() { new Condition { Field = "Region", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "North" } } }
                    }
                },
                new ConditionSet
                {
                    Sort = 2,
                    Intersection = Intersection.Union,
                    ConditionGroup = new ConditionGroup
                    {
                        Conditions = new() { new Condition { Field = "Name", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "Bob" } } }
                    }
                }
            },
            Orders = new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        SegmentResult<dynamic> result = await sources.ToListAsync(segment);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(3, result.Data.Count);
    }

    [Fact]
    public void Unguarded_ValidationErrors_ThrowProperExceptions()
    {
        IReadOnlyDictionary<string, IQueryable>? nullSources = null;
        Assert.Throws<ArgumentNullException>(() => nullSources!.ToListDynamic(new Filter { From = "Customers" }));

        var sources = new Dictionary<string, IQueryable>
        {
            ["Customers"] = Seed().Customers.AsQueryable(),
            ["NullSource"] = null!,
            ["Numbers"] = new[] { 1, 2, 3 }.AsQueryable()
        };

        Assert.Throws<ArgumentNullException>(() => sources.ToListDynamic((Filter)null!));
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter())).Message);
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "   " })).Message);
        Assert.Equal(ErrorCode.FromSourceNotFound("Missing"), Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Missing" })).Message);
        Assert.Equal(ErrorCode.FromSourceNotFound("NullSource"), Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "NullSource" })).Message);
        Assert.Equal(ErrorCode.FromSourceMustBeClassType("Numbers"), Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Numbers" })).Message);
    }

    [Fact]
    public void Unguarded_ProtectedEntity_ThrowsPolicyRequired()
    {
        var sources = BuildSources();
        var ex = Assert.Throws<PolicyException>(() => sources.ToListDynamic(new Filter { From = "Invoices" }));
        Assert.Equal(PolicyErrorCode.PolicyRequired, ex.ErrorCode);
    }

    [Fact]
    public void An_unguarded_read_of_a_protected_source_is_refused_by_the_name_the_caller_sent()
    {
        var sources = BuildSources();

        // The caller chose a key and never saw the CLR type behind it, so the refusal names the key as sent.
        var named = Assert.Throws<PolicyException>(() => sources.ToListDynamic(new Filter { From = "  invoices " }));
        Assert.Equal(PolicyErrorCode.PolicyRequired, named.ErrorCode);
        Assert.Equal("invoices", named.FieldPath);
        Assert.DoesNotContain(nameof(ProtectedInvoice), named.Message);

        var typed = Assert.Throws<PolicyException>(() => sources.From<ProtectedInvoice>("INVOICES"));
        Assert.Equal("INVOICES", typed.FieldPath);

        // With no From it is the sole key that answers.
        IReadOnlyDictionary<string, IQueryable> single = new Dictionary<string, IQueryable>
        {
            ["Billing"] = Seed().Invoices.AsQueryable()
        };
        var sole = Assert.Throws<PolicyException>(() => single.ToListDynamic(new Filter()));
        Assert.Equal(PolicyErrorCode.PolicyRequired, sole.ErrorCode);
        Assert.Equal("Billing", sole.FieldPath);
    }

    // ------------------------------------------------------------------ 3. EF Core SQLite integration

    [Fact]
    public async Task EfCore_Sqlite_From_Filter_Summary_And_Joins()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var dbOptions = new DbContextOptionsBuilder<FromDbContext>().UseSqlite(connection).Options;
        await using var db = new FromDbContext(dbOptions);
        await db.Database.EnsureCreatedAsync();

        var (customers, orders, _, _, _) = Seed();
        db.Customers.AddRange(customers);
        db.Orders.AddRange(orders);
        await db.SaveChangesAsync();

        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["customers"] = db.Customers.AsNoTracking(),
            ["orders"] = db.Orders.AsNoTracking()
        };

        var joined = await sources.ToListAsyncDynamic(new Filter
        {
            From = "orders",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "customers",
                    Alias = "c",
                    On = new() { new JoinCondition { LeftField = "CustomerId", RightField = "Id" } }
                }
            },
            Selects = new() { "Id", "Total", "c.Name" },
            Orders = new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        }, getQueryString: true, CancellationToken.None);

        Assert.Equal(4, joined.TotalCount);
        Assert.NotNull(joined.QueryString);
        Assert.Contains("JOIN", joined.QueryString!, StringComparison.OrdinalIgnoreCase);

        var summary = await sources.ToListAsync(new Summary
        {
            From = "orders",
            GroupBy = new GroupBy
            {
                Fields = new() { "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "Cnt" } }
            }
        });
        Assert.Equal(2, summary.TotalCount);
    }

    // ------------------------------------------------------------------ 4. Guarded PolicySources

    [Fact]
    public void Guarded_EnforcesForcedWhere_Mask_And_NoSelect()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var ctx = TenantContext("t1");

        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());
        var result = handle.ToListDynamic(new Filter
        {
            From = "Invoices",
            Selects = new() { "Id", "SecretNote", "InternalCode", "Amount" }
        });

        // Tenant t1 has 5 rows (t2 row excluded by forced predicate)
        Assert.Equal(5, result.TotalCount);
        Assert.NotNull(handle.LastTrace);

        Dictionary<int, string> secrets = Seed().Invoices.ToDictionary(i => i.Id, i => i.SecretNote);
        Assert.Equal(new[] { 100, 101, 103, 104, 105 }, result.Data.Select(row => (int)row.Id).OrderBy(id => id));

        foreach (dynamic row in result.Data)
        {
            // Each row's own secret, masked whole: the secrets differ in length, so one row's mask is not another's.
            Assert.Equal(new string('*', secrets[(int)row.Id].Length), (string)row.SecretNote);

            // A field no caller may select is not a member of the row at all.
            Assert.Null(((object)row).GetType().GetProperty(nameof(ProtectedInvoice.InternalCode)));
        }

        Assert.DoesNotContain("IC", JsonSerializer.Serialize(result.Data));
    }

    [Fact]
    public void Guarded_Strict_AntiOracle_Unknown_RefuseFrom_And_UnexposedCatalog_ReturnIdenticalError()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions
        {
            Tier = DwTier.Strict,
            RequireCatalogForFrom = true,
            AuditRefusals = true
        };
        options.Entities.Expose<ProtectedInvoice>("Invoices");
        options.Entities.Expose<JoinOnlyLookup>("Lookups");
        options.Freeze();

        var ctx = TenantContext("t1");
        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());

        var exUnknown = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "DoesNotExist" }));
        var exRefuseFrom = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "Lookups" }));
        var exNotInCatalog = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "Customers" }));

        foreach (var ex in new[] { exUnknown, exRefuseFrom, exNotInCatalog })
        {
            Assert.Equal(PolicyErrorCode.FromSourceDenied, ex.ErrorCode);
            Assert.Equal("*", ex.FieldPath);
            Assert.Equal(DwTier.Strict, ex.Tier);
            Assert.Null(ex.SourceOrigin);
            Assert.Equal(exUnknown.Message, ex.Message);
        }

        DwAuditEvent[] audits = ctx.TakeAuditEvents();
        Assert.Equal(3, audits.Length);
        Assert.All(audits, a => Assert.Equal(PolicyErrorCode.FromSourceDenied, a.ErrorCode));
        Assert.Equal("DoesNotExist", audits[0].FieldPath);
        Assert.Equal("Lookups", audits[1].FieldPath);
        Assert.Equal("Customers", audits[2].FieldPath);
    }

    [Fact]
    public void Guarded_RefuseFrom_TableCanStillBeJoined()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var ctx = TenantContext("t1");
        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());

        // Cannot be root From
        var ex = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "Lookups" }));
        Assert.Equal(PolicyErrorCode.FromSourceDenied, ex.ErrorCode);
        Assert.Equal("Lookups", ex.FieldPath);
        Assert.Equal("DwEntityAttribute(RefuseFrom = true)", ex.SourceOrigin);

        // CAN be joined from Invoices
        var result = handle.ToListDynamic(new Filter
        {
            From = "Invoices",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Lookups",
                    Alias = "lk",
                    On = new() { new JoinCondition { LeftField = "CustomerId", RightField = "Id" } }
                }
            },
            Selects = new() { "Id", "lk.Label" }
        });
        Assert.Equal(5, result.TotalCount);
    }

    [Fact]
    public void Guarded_RefuseJoins_TableCanStillBeFromRoot()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var ctx = TenantContext("t1");
        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());

        var result = handle.ToListDynamic(new Filter { From = "Ledgers", Selects = new() { "Id", "Reference" } });
        Assert.Equal(1, result.TotalCount);

        var ex = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter
        {
            From = "Invoices",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Ledgers",
                    Alias = "l",
                    On = new() { new JoinCondition { LeftField = "Id", RightField = "Id" } }
                }
            },
            Selects = new() { "Id" }
        }));
        Assert.Equal(PolicyErrorCode.JoinTargetDenied, ex.ErrorCode);
    }

    [Fact]
    public void Guarded_DryRun_AllowsRefuseFromAndCatalogViolation_AndRecordsTrace()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions
        {
            Tier = DwTier.Strict,
            DryRun = true,
            RequireCatalogForFrom = true
        };
        options.Freeze();

        var ctx = TenantContext("t1");
        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());

        var result = handle.ToListDynamic(new Filter { From = "Lookups", Selects = new() { "Id", "Label" } });
        Assert.Equal(2, result.TotalCount);
        Assert.NotNull(handle.LastTrace);

        // The catalogue and the attribute each refused the source, in that order, and the query ran.
        Assert.Equal(
            new[]
            {
                "Lookups|None|DwPolicyOptions.RequireCatalogForFrom",
                "Lookups|None|DwEntityAttribute(RefuseFrom = true)"
            },
            handle.LastTrace!.Decisions
                .Where(d => d.Action == PolicyAction.Denied)
                .Select(d => $"{d.FieldPath}|{d.Feature}|{d.Reason}"));
    }

    [Fact]
    public async Task Guarded_Summary_And_Segment_WorkThroughPolicySources()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var ctx = TenantContext("t1");
        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());

        var summary = handle.ToList(new Summary
        {
            From = "Invoices",
            GroupBy = new GroupBy
            {
                Fields = new() { "Region" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Sumation, Field = "Amount", Alias = "TotalAmount" } }
            }
        });
        Assert.Equal(1, summary.TotalCount); // t1 has 5 rows in North, meets MinGroupSize=5
        Assert.Equal(180m, (decimal)summary.Data[0].TotalAmount);

        var (connection, db, efSources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        var efHandle = efSources.ApplyPolicy(TenantContext("t1"), options, AttrResolver());
        var segment = await efHandle.ToListAsync(new Segment
        {
            From = "Invoices",
            ConditionSets = new()
            {
                new ConditionSet
                {
                    Sort = 1,
                    Intersection = Intersection.Union,
                    ConditionGroup = new ConditionGroup
                    {
                        Conditions = new() { new Condition { Field = "Region", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "North" } } }
                    }
                }
            }
        });
        Assert.Equal(5, segment.TotalCount);
    }

    [Fact]
    public void Guarded_RequireCatalogForFrom_BindsFromConfiguration_AndFreezes()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RequireCatalogForFrom"] = "true"
            })
            .Build();

        var options = new DwPolicyOptions().Bind(config);
        Assert.True(options.RequireCatalogForFrom);

        options.Freeze();
        Assert.Throws<InvalidOperationException>(() => options.RequireCatalogForFrom = false);
    }

    [Fact]
    public void Guarded_UnpreparedContext_Rejected()
    {
        var sources = BuildSources();
        var unprepared = new DwPolicyContext();
        var ex = Assert.Throws<PolicyException>(() => sources.ApplyPolicy(unprepared));
        Assert.Equal(PolicyErrorCode.PolicyContextNotPrepared, ex.ErrorCode);
    }

    // ------------------------------------------------------------------ 5. Schema & Model Validator

    [Fact]
    public void Schema_And_Validator_ReportRefuseFrom()
    {
        var options = new DwPolicyOptions();
        options.Entities.Expose<JoinOnlyLookup>("Lookups");
        options.Entities.Expose<ProtectedInvoice>("Invoices");
        options.Freeze();

        var schemaLookup = PolicySchemaBuilder.Describe(typeof(JoinOnlyLookup), options.Entities, TenantContext(), options, AttrResolver());
        var schemaInvoice = PolicySchemaBuilder.Describe(typeof(ProtectedInvoice), options.Entities, TenantContext(), options, AttrResolver());

        Assert.True(schemaLookup.RefusesFrom);
        Assert.False(schemaInvoice.RefusesFrom);

        var reportBad = PolicyModelValidator.Inspect(new[] { typeof(RefuseFromWithoutRequirePolicy) }, options);
        Assert.Contains(reportBad.Warnings, w => w.Contains("RefuseFrom", StringComparison.Ordinal));

        var reportGood = PolicyModelValidator.Inspect(new[] { typeof(JoinOnlyLookup) }, options);
        Assert.DoesNotContain(reportGood.Warnings, w => w.Contains("RefuseFrom", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ 6. PolicySimulator

    [Fact]
    public void Simulator_SupportsFrom_Filter_Summary_Segment_WithoutAuditing()
    {
        var map = new Dictionary<string, Type>
        {
            ["Invoices"] = typeof(ProtectedInvoice),
            ["Lookups"] = typeof(JoinOnlyLookup)
        };
        var options = new DwPolicyOptions { Tier = DwTier.Strict, AuditRefusals = true };
        var ctx = TenantContext("t1");

        var simOk = PolicySimulator.Simulate(
            new Filter { From = "Invoices", Selects = new() { "Id", "Amount" } },
            map, ctx, options, AttrResolver());
        Assert.True(simOk.WouldRun);
        Assert.NotNull(simOk.Clause);

        var simRefuseFrom = PolicySimulator.Simulate(
            new Filter { From = "Lookups" },
            map, ctx, options, AttrResolver());
        Assert.False(simRefuseFrom.WouldRun);
        Assert.Equal(PolicyErrorCode.FromSourceDenied, simRefuseFrom.Refusal!.ErrorCode);
        Assert.Equal("*", simRefuseFrom.Refusal.FieldPath);

        var simSummary = PolicySimulator.Simulate(
            new Summary
            {
                From = "Invoices",
                GroupBy = new GroupBy { Fields = new() { "Region" } }
            },
            map, ctx, options, AttrResolver());
        Assert.True(simSummary.WouldRun);

        var simSegment = PolicySimulator.Simulate(
            new Segment
            {
                From = "Invoices",
                ConditionSets = new() { new ConditionSet { Sort = 1, Intersection = Intersection.Union } }
            },
            map, ctx, options, AttrResolver());
        Assert.True(simSegment.WouldRun);

        Assert.Empty(ctx.TakeAuditEvents());
    }

    // ------------------------------------------------------------------ 7. Concurrency

    [Fact]
    public async Task Concurrency_ParallelRequestsAcrossTables_AreThreadSafe()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var resolver = AttrResolver();

        var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(() =>
        {
            var ctx = TenantContext(i % 2 == 0 ? "t1" : "t2");
            var handle = sources.ApplyPolicy(ctx, options, resolver);
            if (i % 3 == 0)
            {
                var r = handle.ToListDynamic(new Filter { From = "Orders", Selects = new() { "Id" } });
                Assert.Equal(4, r.TotalCount);
            }
            else if (i % 3 == 1)
            {
                var r = handle.ToListDynamic(new Filter { From = "Invoices", Selects = new() { "Id", "SecretNote" } });
                Assert.Equal(i % 2 == 0 ? 5 : 1, r.TotalCount);
            }
            else
            {
                var r = handle.ToList(new Summary
                {
                    From = "Orders",
                    GroupBy = new GroupBy { Fields = new() { "Status" } }
                });
                Assert.Equal(0, r.TotalCount); // Default MinGroupSize=5 suppresses groups of size 3 and 1
            }
        }));

        await Task.WhenAll(tasks);
    }

    // ------------------------------------------------------------------ 8. Additional edge cases

    [Fact]
    public void Guarded_RequireCatalogForFrom_MatchesExposedAliasOnly()
    {
        var (_, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["sales"] = orders.AsQueryable(),
            ["raw_orders"] = orders.AsQueryable()
        };

        var options = new DwPolicyOptions
        {
            Tier = DwTier.Convenience,
            RequireCatalogForFrom = true
        };
        options.Entities.Expose<FromOrder>("sales");
        options.Freeze();

        var handle = sources.ApplyPolicy(TenantContext(), options, AttrResolver());

        // Exposed alias succeeds
        var ok = handle.ToListDynamic(new Filter { From = "sales", Selects = new() { "Id" } });
        Assert.Equal(4, ok.TotalCount);

        // Alternate dictionary key not exposed in catalog is denied
        var ex = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "raw_orders" }));
        Assert.Equal(PolicyErrorCode.FromSourceDenied, ex.ErrorCode);
    }

    [Fact]
    public void Guarded_ApplyPolicy_NullArguments_ThrowArgumentNullException()
    {
        var sources = BuildSources();
        var ctx = TenantContext();
        var options = new DwPolicyOptions();
        var resolver = AttrResolver();

        Assert.Throws<ArgumentNullException>(() => ((IReadOnlyDictionary<string, IQueryable>)null!).ApplyPolicy(ctx));
        Assert.Throws<ArgumentNullException>(() => sources.ApplyPolicy(null!));
        Assert.Throws<ArgumentNullException>(() => sources.ApplyPolicy(ctx, null!, resolver));
        Assert.Throws<ArgumentNullException>(() => sources.ApplyPolicy(ctx, options, null!));
    }

    [Fact]
    public void Simulator_FromWithJoins_And_InvalidFrom_BehaveCorrectly()
    {
        var map = new Dictionary<string, Type>
        {
            ["Invoices"] = typeof(ProtectedInvoice),
            ["Lookups"] = typeof(JoinOnlyLookup),
            ["Ledgers"] = typeof(FromOnlyLedger)
        };
        var options = new DwPolicyOptions { Tier = DwTier.Strict };
        var ctx = TenantContext("t1");

        // Blank From throws LogicException
        Assert.Equal(ErrorCode.InvalidFrom,
            Assert.Throws<LogicException>(() => PolicySimulator.Simulate(new Filter { From = " " }, map, ctx, options, AttrResolver())).Message);

        // From + Join to allowed lookup succeeds
        var ok = PolicySimulator.Simulate(new Filter
        {
            From = "Invoices",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Lookups",
                    Alias = "lk",
                    On = new() { new JoinCondition { LeftField = "CustomerId", RightField = "Id" } }
                }
            },
            Selects = new() { "Id", "lk.Label" }
        }, map, ctx, options, AttrResolver());
        Assert.True(ok.WouldRun);

        // From + Join to RefuseJoins entity is denied
        var denied = PolicySimulator.Simulate(new Filter
        {
            From = "Invoices",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "Ledgers",
                    Alias = "l",
                    On = new() { new JoinCondition { LeftField = "Id", RightField = "Id" } }
                }
            },
            Selects = new() { "Id" }
        }, map, ctx, options, AttrResolver());
        Assert.False(denied.WouldRun);
        Assert.Equal(PolicyErrorCode.JoinTargetDenied, denied.Refusal!.ErrorCode);

        // Value type in map throws LogicException where the tier hides nothing
        var badMap = new Dictionary<string, Type> { ["Nums"] = typeof(int) };
        var open = new DwPolicyOptions { Tier = DwTier.Convenience };
        Assert.Equal(ErrorCode.FromSourceMustBeClassType("Nums"),
            Assert.Throws<LogicException>(() => PolicySimulator.Simulate(new Filter { From = "Nums" }, badMap, ctx, open, AttrResolver())).Message);

        // Under the strict tier it is the refusal of a name the map does not hold, as the call answers
        var hidden = PolicySimulator.Simulate(new Filter { From = "Nums" }, badMap, ctx, options, AttrResolver());
        var unknown = PolicySimulator.Simulate(new Filter { From = "Nope" }, badMap, ctx, options, AttrResolver());
        Assert.False(hidden.WouldRun);
        Assert.Equal(PolicyErrorCode.FromSourceDenied, hidden.Refusal!.ErrorCode);
        Assert.Equal("*", hidden.Refusal.FieldPath);
        Assert.Equal(unknown.Refusal!.Message, hidden.Refusal.Message);
    }

    [Fact]
    public async Task Guarded_Segment_RefuseFrom_ThrowsFromSourceDenied()
    {
        var sources = BuildSources();
        var options = new DwPolicyOptions { Tier = DwTier.Strict, AuditRefusals = true };
        var ctx = TenantContext("t1");
        var handle = sources.ApplyPolicy(ctx, options, AttrResolver());

        var ex = await Assert.ThrowsAsync<PolicyException>(() => handle.ToListAsync(new Segment
        {
            From = "Lookups",
            ConditionSets = new() { new ConditionSet { Sort = 1, Intersection = Intersection.Union } }
        }));
        Assert.Equal(PolicyErrorCode.FromSourceDenied, ex.ErrorCode);
        Assert.Equal("*", ex.FieldPath);
        Assert.Equal(PolicyFeature.Segment, ex.Feature);
    }

    // ------------------------------------------------------------------ 9. Standalone From extension & optional config rules

    [Fact]
    public void Standalone_From_Extension_Unguarded_And_Guarded()
    {
        var sources = BuildSources();

        IQueryable<FromOrder> orders = sources.From<FromOrder>("orders");
        Assert.Equal(4, orders.Count());

        // It composes like any typed query.
        Assert.Equal(new[] { 12, 10, 13 }, orders
            .Where(new Condition { Field = "Status", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "Paid" } })
            .Order(new OrderBy { Sort = 1, Field = "Total", Direction = Direction.Descending })
            .Select(o => o.Id));

        // A name that holds rows of another type is not the source asked for.
        Assert.Equal(ErrorCode.FromSourceNotFound("orders"),
            Assert.Throws<LogicException>(() => sources.From<FromCustomer>("orders")).Message);

        // RequirePolicy entity is refused on unguarded standalone From
        var exPolicy = Assert.Throws<PolicyException>(() => sources.From<ProtectedInvoice>("Invoices"));
        Assert.Equal(PolicyErrorCode.PolicyRequired, exPolicy.ErrorCode);

        // Guarded standalone From respects RefuseFrom & returns a guarded handle for an allowed entity
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var handle = sources.ApplyPolicy(TenantContext("t1"), options, AttrResolver());
        PolicyQueryable<ProtectedInvoice> invoices = handle.From<ProtectedInvoice>("Invoices");
        Assert.Equal(5, invoices.ToListDynamic(new Filter { Selects = new() { "Id" } }).TotalCount);

        var exRefused = Assert.Throws<PolicyException>(() => handle.From<JoinOnlyLookup>("Lookups"));
        Assert.Equal(PolicyErrorCode.FromSourceDenied, exRefused.ErrorCode);
    }

    [Fact]
    public void OptionalFrom_SingleSourceFallback_WorksWhenRequireFromIsFalse()
    {
        var (_, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> single = new Dictionary<string, IQueryable>
        {
            ["Orders"] = orders.AsQueryable()
        };

        // Unguarded single source without From
        var unguarded = single.ToListDynamic(new Filter { Selects = new() { "Id" } });
        Assert.Equal(4, unguarded.TotalCount);

        // Guarded single source without From
        var options = new DwPolicyOptions { Tier = DwTier.Convenience, RequireFrom = false };
        var handle = single.ApplyPolicy(TenantContext(), options, AttrResolver());
        var guarded = handle.ToListDynamic(new Filter { Selects = new() { "Id" } });
        Assert.Equal(4, guarded.TotalCount);
        Assert.Equal(4, handle.From<FromOrder>().ToList(new Filter()).TotalCount);

        // Empty dictionary still throws InvalidFrom
        IReadOnlyDictionary<string, IQueryable> empty = new Dictionary<string, IQueryable>();
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => empty.From<FromOrder>()).Message);
    }

    [Fact]
    public void OptionalFrom_DefaultFrom_And_RequireFrom_DrivenByConfiguration()
    {
        var sources = BuildSources();

        // DefaultFrom selects Orders when From is omitted
        var withDefault = new DwPolicyOptions { Tier = DwTier.Convenience, DefaultFrom = "Orders" };
        var handleDefault = sources.ApplyPolicy(TenantContext(), withDefault, AttrResolver());
        var res = handleDefault.ToListDynamic(new Filter { Selects = new() { "Id" } });
        Assert.Equal(4, res.TotalCount);

        // Explicit From overrides DefaultFrom
        var explicitRes = handleDefault.ToListDynamic(new Filter { From = "Customers", Selects = new() { "Id" } });
        Assert.Equal(3, explicitRes.TotalCount);

        // Simulator honors DefaultFrom too
        var map = new Dictionary<string, Type>
        {
            ["Orders"] = typeof(FromOrder),
            ["Customers"] = typeof(FromCustomer)
        };
        var sim = PolicySimulator.Simulate(new Filter { Selects = new() { "Id" } }, map, TenantContext(), withDefault, AttrResolver());
        Assert.True(sim.WouldRun);

        // RequireFrom = true refuses omitted From even when DefaultFrom is set or only one source exists
        var strictRequire = new DwPolicyOptions { Tier = DwTier.Convenience, RequireFrom = true, DefaultFrom = "Orders" };
        var handleRequire = sources.ApplyPolicy(TenantContext(), strictRequire, AttrResolver());
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => handleRequire.ToListDynamic(new Filter())).Message);
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => handleRequire.From<FromOrder>()).Message);

        // Configuration binding & Freeze
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RequireFrom"] = "true",
                ["DefaultFrom"] = "  Orders  "
            })
            .Build();
        var bound = new DwPolicyOptions().Bind(config);
        Assert.True(bound.RequireFrom);
        Assert.Equal("Orders", bound.DefaultFrom);

        bound.Freeze();
        Assert.Throws<InvalidOperationException>(() => bound.RequireFrom = false);
        Assert.Throws<InvalidOperationException>(() => bound.DefaultFrom = "Customers");
    }

    // ------------------------------------------------------------------ 10. Names

    [Fact]
    public void Keys_that_differ_only_by_case_are_refused_in_whatever_order_they_were_added()
    {
        var (customers, orders, _, _, _) = Seed();

        foreach (bool ordersFirst in new[] { true, false })
        {
            Dictionary<string, IQueryable> sources = new(StringComparer.Ordinal);

            if (ordersFirst)
            {
                sources["orders"] = orders.AsQueryable();
                sources["ORDERS"] = customers.AsQueryable();
            }
            else
            {
                sources["ORDERS"] = customers.AsQueryable();
                sources["orders"] = orders.AsQueryable();
            }

            // A third spelling is neither key and two keys answer to it: the order they were added in must not choose.
            Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
                Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Orders" })).Message);
            Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
                Assert.Throws<LogicException>(() => sources.From<FromOrder>("Orders")).Message);

            // The same behind a policy, and in a simulation.
            var options = new DwPolicyOptions { Tier = DwTier.Convenience };
            var handle = sources.ApplyPolicy(TenantContext(), options, AttrResolver());
            Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
                Assert.Throws<LogicException>(() => handle.ToListDynamic(new Filter { From = "Orders" })).Message);

            var map = sources.ToDictionary(entry => entry.Key, entry => entry.Value.ElementType, StringComparer.Ordinal);
            Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
                Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                    new Filter { From = "Orders" }, map, TenantContext(), options, AttrResolver())).Message);

            // A key written exactly as the name is taken, whatever else there is.
            Assert.Equal(4, sources.ToListDynamic(new Filter { From = "orders", Selects = new() { "Id" } }).TotalCount);
            Assert.Equal(3, sources.ToListDynamic(new Filter { From = "ORDERS", Selects = new() { "Id" } }).TotalCount);
            Assert.Equal(4, handle.ToListDynamic(new Filter { From = "orders", Selects = new() { "Id" } }).TotalCount);
            Assert.Equal(3, handle.ToListDynamic(new Filter { From = "ORDERS", Selects = new() { "Id" } }).TotalCount);
        }
    }

    [Fact]
    public void A_null_at_the_exact_key_is_not_found_and_never_another_spelling_of_it()
    {
        var (customers, _, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>(StringComparer.Ordinal)
        {
            ["Orders"] = null!,
            ["orders"] = customers.AsQueryable()
        };

        // The host listed the name and left it empty. Reading the other entry would answer with another table.
        Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
            Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Orders" })).Message);

        var handle = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());
        Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
            Assert.Throws<LogicException>(() => handle.ToListDynamic(new Filter { From = "Orders" })).Message);

        Assert.Equal(3, sources.ToListDynamic(new Filter { From = "orders", Selects = new() { "Id" } }).TotalCount);
    }

    [Fact]
    public void A_padded_key_is_found_by_its_trimmed_name()
    {
        var (customers, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            [" Orders "] = orders.AsQueryable(),
            ["Customers"] = customers.AsQueryable()
        };

        Assert.Equal(4, sources.ToListDynamic(new Filter { From = "orders", Selects = new() { "Id" } }).TotalCount);
        Assert.Equal(4, sources.From<FromOrder>("ORDERS").Count());

        var handle = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());
        Assert.Equal(4, handle.ToListDynamic(new Filter { From = "Orders", Selects = new() { "Id" } }).TotalCount);

        // As a join target the key was found this way already; the root is found by the same rule.
        FilterResult<dynamic> joined = sources.ToListDynamic(new Filter
        {
            From = "customers",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "orders",
                    Alias = "o",
                    On = new() { new JoinCondition { LeftField = "Id", RightField = "CustomerId" } }
                }
            },
            Selects = new() { "Name", "o.Id" }
        });
        Assert.Equal(4, joined.TotalCount);

        // The sole key of a one-entry dictionary answers a request with no From, padded or not.
        IReadOnlyDictionary<string, IQueryable> single = new Dictionary<string, IQueryable>
        {
            [" Orders "] = orders.AsQueryable()
        };
        Assert.Equal(4, single.ToListDynamic(new Filter { Selects = new() { "Id" } }).TotalCount);
    }

    [Fact]
    public void A_name_longer_than_256_characters_is_no_name_at_all()
    {
        var (_, orders, _, _, _) = Seed();
        string longest = new('k', 256);
        string tooLong = new('k', 257);

        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            [longest] = orders.AsQueryable(),
            [tooLong] = orders.AsQueryable()
        };

        Assert.Equal(4, sources.ToListDynamic(new Filter { From = longest, Selects = new() { "Id" } }).TotalCount);
        Assert.Equal(4, sources.ToListDynamic(new Filter { From = "  " + longest + "  ", Selects = new() { "Id" } }).TotalCount);

        // Refused before it is looked up, though a key that long is there, so no answer carries it back.
        Assert.Equal(ErrorCode.InvalidFrom,
            Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = tooLong })).Message);
        Assert.Equal(ErrorCode.InvalidFrom,
            Assert.Throws<LogicException>(() => sources.From<FromOrder>(tooLong)).Message);

        var map = new Dictionary<string, Type> { [longest] = typeof(FromOrder), [tooLong] = typeof(FromOrder) };

        foreach (DwTier tier in new[] { DwTier.Strict, DwTier.Convenience })
        {
            var options = new DwPolicyOptions { Tier = tier };
            var handle = sources.ApplyPolicy(TenantContext(), options, AttrResolver());

            Assert.Equal(4, handle.ToListDynamic(new Filter { From = longest, Selects = new() { "Id" } }).TotalCount);
            Assert.Equal(ErrorCode.InvalidFrom,
                Assert.Throws<LogicException>(() => handle.ToListDynamic(new Filter { From = tooLong })).Message);
            Assert.Equal(ErrorCode.InvalidFrom,
                Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                    new Filter { From = tooLong }, map, TenantContext(), options, AttrResolver())).Message);
        }
    }

    [Fact]
    public void A_source_no_typed_query_can_be_made_of_is_refused_by_name()
    {
        var (_, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            // Rows cast to object declare no member to filter by and carry no policy to read.
            ["Boxed"] = orders.AsQueryable().Cast<object>(),
            // A wrapper that says its rows are orders and is no IQueryable of them.
            ["Wrapped"] = new Untyped(orders.AsQueryable()),
            ["Words"] = new[] { "a", "b" }.AsQueryable(),
            ["Numbers"] = new[] { 1, 2 }.AsQueryable()
        };

        Assert.Equal(typeof(object), sources["Boxed"].ElementType);
        Assert.Equal(typeof(FromOrder), sources["Wrapped"].ElementType);

        foreach (string name in sources.Keys)
        {
            string refused = ErrorCode.FromSourceMustBeClassType(name);

            Assert.Equal(refused,
                Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = name })).Message);
            Assert.Equal(refused,
                Assert.Throws<LogicException>(() => sources.FilterDynamic(new Filter { From = name })).Message);

            // Behind a policy that hides nothing, the same error by the same name.
            var open = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());

            Assert.Equal(refused,
                Assert.Throws<LogicException>(() => open.ToListDynamic(new Filter { From = name })).Message);

            // The strict tier hides whether a name is listed, so it answers a listed source it cannot run
            // exactly as it answers a name that matches nothing.
            var strict = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Strict }, AttrResolver());
            var hidden = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = name }));
            var unknown = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = "Missing" }));

            Assert.Equal(PolicyErrorCode.FromSourceDenied, hidden.ErrorCode);
            Assert.Equal("*", hidden.FieldPath);
            Assert.Null(hidden.SourceOrigin);
            Assert.Equal(unknown.Message, hidden.Message);
        }

        // Asked for by its row type, the wrapper is still not a query of that type.
        Assert.Equal(ErrorCode.FromSourceMustBeClassType("Wrapped"),
            Assert.Throws<LogicException>(() => sources.From<FromOrder>("Wrapped")).Message);
    }

    /// <summary>A query that states no row type at all.</summary>
    private sealed class Typeless : IQueryable
    {
        private readonly IQueryable _inner;

        public Typeless(IQueryable inner) => _inner = inner;

        public Type ElementType => null!;

        public Expression Expression => _inner.Expression;

        public IQueryProvider Provider => _inner.Provider;

        public IEnumerator GetEnumerator() => _inner.GetEnumerator();
    }

    [Fact]
    public void A_source_that_states_no_row_type_is_refused_alike_guarded_and_unguarded()
    {
        var (customers, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Orders"] = orders.AsQueryable(),
            ["Customers"] = customers.AsQueryable(),
            ["Typeless"] = new Typeless(orders.AsQueryable())
        };

        Assert.Null(sources["Typeless"].ElementType);

        string refused = ErrorCode.FromSourceMustBeClassType("Typeless");
        Summary Grouped() => new() { From = "Typeless", GroupBy = new GroupBy { Fields = new() { "Status" } } };

        // Unguarded: the error of a source no typed query can be made of, and no error of the runtime's own.
        Assert.Equal(refused, Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Typeless" })).Message);
        Assert.Equal(refused, Assert.Throws<LogicException>(() => sources.FilterDynamic(new Filter { From = "Typeless" })).Message);
        Assert.Equal(refused, Assert.Throws<LogicException>(() => sources.ToList(Grouped())).Message);

        // Guarded, where the tier hides nothing and in a dry run: the same error.
        var open = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());
        var dry = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Strict, DryRun = true }, AttrResolver());

        Assert.Equal(refused, Assert.Throws<LogicException>(() => open.ToListDynamic(new Filter { From = "Typeless" })).Message);
        Assert.Equal(refused, Assert.Throws<LogicException>(() => open.ToList(Grouped())).Message);
        Assert.Equal(refused, Assert.Throws<LogicException>(() => dry.ToListDynamic(new Filter { From = "Typeless" })).Message);

        // Under the strict tier it is refused as a name that matches nothing.
        var strict = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Strict }, AttrResolver());
        var hidden = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = "Typeless" }));

        Assert.Equal(PolicyErrorCode.FromSourceDenied, hidden.ErrorCode);
        Assert.Equal(
            Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = "Missing" })).Message, hidden.Message);

        // Asked for by a row type it is no source of that type, guarded or not.
        string notFound = ErrorCode.FromSourceNotFound("Typeless");

        Assert.Equal(notFound, Assert.Throws<LogicException>(() => sources.From<FromOrder>("Typeless")).Message);
        Assert.Equal(notFound, Assert.Throws<LogicException>(() => open.From<FromOrder>("Typeless")).Message);

        // The catalogue exposes it as nothing: refused as a root by the option's name, recorded by a dry run
        // that then meets the same error, and no join target among the exposed sources.
        DwPolicyOptions Catalogued(bool dryRun)
        {
            var options = new DwPolicyOptions { Tier = DwTier.Convenience, RequireCatalogForFrom = true, DryRun = dryRun };
            options.Entities.Expose<FromOrder>("Orders").Expose<FromCustomer>("Customers");
            return options;
        }

        var enforced = sources.ApplyPolicy(TenantContext(), Catalogued(dryRun: false), AttrResolver());
        var outside = Assert.Throws<PolicyException>(() => enforced.ToListDynamic(new Filter { From = "Typeless" }));

        Assert.Equal(PolicyErrorCode.FromSourceDenied, outside.ErrorCode);
        Assert.Equal("DwPolicyOptions.RequireCatalogForFrom", outside.SourceOrigin);

        var recording = sources.ApplyPolicy(TenantContext(), Catalogued(dryRun: true), AttrResolver());

        Assert.Equal(refused, Assert.Throws<LogicException>(() => recording.ToListDynamic(new Filter { From = "Typeless" })).Message);
        Assert.Contains("Typeless|None|Denied|DwPolicyOptions.RequireCatalogForFrom", Decisions(recording.LastTrace));

        Filter joined = new()
        {
            From = "Customers",
            Joins = new()
            {
                new JoinBy
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "Typeless",
                    Alias = "t",
                    On = new() { new JoinCondition { LeftField = "Id", RightField = "CustomerId" } }
                }
            },
            Selects = new() { "Name" }
        };

        Assert.Equal("JoinTarget[Typeless]NotFound", Assert.Throws<LogicException>(() => enforced.ToListDynamic(joined)).Message);
    }

    private static Filter JoinedTo(string target, string? from = null) => new()
    {
        From = from,
        Joins = new()
        {
            new JoinBy
            {
                Sort = 1,
                Type = JoinType.Inner,
                Target = target,
                Alias = "t",
                On = new() { new JoinCondition { LeftField = "Id", RightField = "CustomerId" } }
            }
        },
        Selects = new() { "Name" }
    };

    [Fact]
    public void An_unguarded_join_target_that_states_no_row_type_is_refused_with_the_library_error()
    {
        var (customers, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Customers"] = customers.AsQueryable(),
            ["Typeless"] = new Typeless(orders.AsQueryable())
        };

        string refused = ErrorCode.JoinSourceMustBeClassType("Typeless");

        // By name and typed: the error of a join source that holds no rows of a class, never a
        // NullReferenceException from the missing element type.
        Assert.Equal(refused, Assert.Throws<LogicException>(() => sources.ToListDynamic(JoinedTo("Typeless", "Customers"))).Message);
        Assert.Equal(refused, Assert.Throws<LogicException>(() => sources.FilterDynamic(JoinedTo("Typeless", "Customers"))).Message);
        Assert.Equal(refused, Assert.Throws<LogicException>(() => customers.AsQueryable().ToListDynamic(JoinedTo("Typeless"), sources)).Message);
    }

    [Fact]
    public void An_unguarded_unknown_join_target_is_named_bounded_and_escaped()
    {
        var (customers, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Customers"] = customers.AsQueryable(),
            ["Orders"] = orders.AsQueryable()
        };

        string Refusal(string target) =>
            Assert.Throws<LogicException>(() => sources.ToListDynamic(JoinedTo(target, "Customers"))).Message;

        // A name within the bound and with nothing hidden in it is answered as it always was.
        Assert.Equal("JoinTarget[Nowhere]NotFound", Refusal("Nowhere"));

        string longest = new string('a', 256);

        Assert.Equal($"JoinTarget[{longest}]NotFound", Refusal(longest));

        // Past the bound: its first 256 characters and the mark that it was cut.
        string bounded = Refusal(longest + new string('Z', 100_000));

        Assert.Equal($"JoinTarget[{longest}" + (char)0x2026 + "]NotFound", bounded);
        Assert.DoesNotContain('Z', bounded);

        // A line break or a NUL in the name cannot forge a second line where a host logs the message.
        string forged = Refusal("x" + (char)13 + (char)10 + "JoinTarget[Orders]NotFound" + (char)0);

        Assert.DoesNotContain((char)13, forged);
        Assert.DoesNotContain((char)10, forged);
        Assert.DoesNotContain((char)0, forged);
        Assert.StartsWith("JoinTarget[x", forged);
        Assert.EndsWith("]NotFound", forged);

        // The typed overload answers through the same text.
        Assert.Equal(forged, Assert.Throws<LogicException>(() => customers.AsQueryable().ToListDynamic(
            JoinedTo("x" + (char)13 + (char)10 + "JoinTarget[Orders]NotFound" + (char)0), sources)).Message);
    }

    [Theory]
    [InlineData(DwTier.Strict)]
    [InlineData(DwTier.Convenience)]
    public void A_guarded_join_target_the_query_cannot_use_is_refused_and_hidden_under_the_strict_tier(DwTier tier)
    {
        var (customers, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Customers"] = customers.AsQueryable(),
            ["Typeless"] = new Typeless(orders.AsQueryable()),
            ["Numbers"] = new[] { 1, 2, 3 }.AsQueryable()
        };

        var handle = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = tier }, AttrResolver());

        LogicException unknown = Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(JoinedTo("Nowhere", "Customers")));

        foreach (string target in new[] { "Typeless", "Numbers" })
        {
            // Never the runtime's own ArgumentNullException for the missing element type.
            LogicException refused = Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(JoinedTo(target, "Customers")));

            Assert.Contains($"*|Join|Denied|join target '{target}' holds no rows of a class", Decisions(handle.LastTrace));

            if (tier == DwTier.Strict)
            {
                // The answer a name that matches nothing gets, so a listed source cannot be told from one.
                PolicyException hidden = Assert.IsType<PolicyException>(refused);

                Assert.Equal(PolicyErrorCode.JoinTargetDenied, hidden.ErrorCode);
                Assert.Equal(unknown.Message, refused.Message);
            }
            else
            {
                Assert.Equal(ErrorCode.JoinSourceMustBeClassType(target), refused.Message);
            }
        }
    }

    [Theory]
    [InlineData(DwTier.Strict)]
    [InlineData(DwTier.Convenience)]
    public void A_guarded_unknown_join_target_is_escaped_in_the_trace_as_in_the_error(DwTier tier)
    {
        var (customers, orders, _, _, _) = Seed();
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Customers"] = customers.AsQueryable(),
            ["Orders"] = orders.AsQueryable()
        };

        var handle = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = tier }, AttrResolver());
        string forged = "x" + (char)13 + (char)10 + "join target 'Orders' allowed" + (char)0 + (char)0x2028;

        Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(JoinedTo(forged, "Customers")));

        string reason = Assert.Single(Decisions(handle.LastTrace), decision => decision.Contains("is not exposed to this query"));

        foreach (char hidden in new[] { (char)13, (char)10, (char)0, (char)0x2028 })
        {
            Assert.DoesNotContain(hidden, reason);
        }

        Assert.Contains("join target 'x", reason);
    }

    [Fact]
    public void A_name_a_caller_wrote_is_bounded_and_escaped_in_every_message_that_echoes_it()
    {
        string longest = new string('a', 256);
        string tooLong = longest + new string('Z', 100_000);
        string cut = longest + (char)0x2026;
        string broken = "x" + (char)13 + (char)10 + "y";

        (Func<string, string> Message, string Before, string After)[] echoes =
        {
            (ErrorCode.JoinTargetNotFound, "JoinTarget[", "]NotFound"),
            (ErrorCode.DuplicateJoinAlias, "JoinAlias[", "]MustBeUnique"),
            (ErrorCode.HavingFieldMustExistInAggregateByAlias, "HavingField[", "]MustExistInAggregateByAliases"),
            (ErrorCode.SummaryOrderFieldMustExistInGroupByOrAggregate, "SummaryOrderField[", "]MustExistInGroupByFieldsOrAggregateByAliases")
        };

        foreach (var (message, before, after) in echoes)
        {
            // A name within the bound with nothing hidden in it is answered exactly as it always was.
            Assert.Equal(before + "Total" + after, message("Total"));
            Assert.Equal(before + longest + after, message(longest));

            Assert.Equal(before + cut + after, message(tooLong));

            string escaped = message(broken);

            Assert.DoesNotContain((char)13, escaped);
            Assert.DoesNotContain((char)10, escaped);
            Assert.StartsWith(before + "x", escaped);
            Assert.EndsWith("y" + after, escaped);
        }

        // Half of a surrogate pair is no character: escaped, so a store that writes UTF-8 can keep the record.
        string lone = ErrorCode.JoinTargetNotFound("a" + (char)0xD83D + "b");

        Assert.DoesNotContain((char)0xD83D, lone);
        Assert.Equal("JoinTarget[a\\ud83db]NotFound", lone);

        // A whole pair is a character and stays as written.
        string pair = "a" + char.ConvertFromUtf32(0x1F600) + "b";

        Assert.Equal($"JoinTarget[{pair}]NotFound", ErrorCode.JoinTargetNotFound(pair));
    }

    [Fact]
    public void A_simulated_type_no_query_has_rows_of_is_refused_as_any_unusable_type()
    {
        var map = new Dictionary<string, Type>
        {
            ["Orders"] = typeof(FromOrder),
            ["Open"] = typeof(List<>),
            ["Pointer"] = typeof(int).MakePointerType(),
            ["ByRef"] = typeof(FromOrder).MakeByRefType()
        };

        var open = new DwPolicyOptions { Tier = DwTier.Convenience };
        var strict = new DwPolicyOptions { Tier = DwTier.Strict };

        PolicyException unknown = PolicySimulator.Simulate(
            new Filter { From = "Missing" }, map, TenantContext(), strict, AttrResolver()).Refusal!;

        foreach (string name in new[] { "Open", "Pointer", "ByRef" })
        {
            string refused = ErrorCode.FromSourceMustBeClassType(name);

            // Where the tier hides nothing: the error of a type that is no row type, for each shape.
            Assert.Equal(refused, Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                new Filter { From = name }, map, TenantContext(), open, AttrResolver())).Message);
            Assert.Equal(refused, Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                new Summary { From = name, GroupBy = new GroupBy { Fields = new() { "Id" } } }, map, TenantContext(), open, AttrResolver())).Message);
            Assert.Equal(refused, Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                NorthOrBob(name), map, TenantContext(), open, AttrResolver())).Message);

            // Under the strict tier: the refusal of a name that matches nothing.
            PolicySimulation<Filter> hidden = PolicySimulator.Simulate(
                new Filter { From = name }, map, TenantContext(), strict, AttrResolver());

            Assert.False(hidden.WouldRun);
            Assert.Equal(PolicyErrorCode.FromSourceDenied, hidden.Refusal!.ErrorCode);
            Assert.Equal(unknown.Message, hidden.Refusal.Message);
        }

        // A row type beside them is simulated as ever.
        Assert.True(PolicySimulator.Simulate(
            new Filter { From = "Orders", Selects = new() { "Id" } }, map, TenantContext(), open, AttrResolver()).WouldRun);
    }

    [Fact]
    public void A_blank_sole_key_names_no_source()
    {
        var (_, orders, _, _, _) = Seed();

        foreach (string blank in new[] { string.Empty, "   " })
        {
            IReadOnlyDictionary<string, IQueryable> single = new Dictionary<string, IQueryable>
            {
                [blank] = orders.AsQueryable()
            };

            // A request with no From falls back to the sole key, and a blank key is no name to fall back to:
            // taken as one, it would be read by a request that named nothing.
            Assert.Equal(ErrorCode.InvalidFrom,
                Assert.Throws<LogicException>(() => single.ToListDynamic(new Filter { Selects = new() { "Id" } })).Message);
            Assert.Equal(ErrorCode.InvalidFrom,
                Assert.Throws<LogicException>(() => single.From<FromOrder>()).Message);

            var handle = single.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());

            Assert.Equal(ErrorCode.InvalidFrom,
                Assert.Throws<LogicException>(() => handle.ToListDynamic(new Filter { Selects = new() { "Id" } })).Message);
        }
    }

    /// <summary>A character as the six characters of its escape, put together here so that no tool rewrites it.</summary>
    private static string Escape(char character) => "\\" + "u" + ((int)character).ToString("x4");

    [Fact]
    public async Task A_name_holding_control_characters_is_escaped_in_the_error_that_answers_with_it()
    {
        var (_, orders, _, _, _) = Seed();

        // A carriage return and a line feed that would start a line of their own in a log, a NUL, a line
        // separator and a right-to-left override.
        char separator = (char)0x2028;
        char reversal = (char)0x202E;
        string hostile = "aNope]NotFound\r\nFromSource[Orders" + "\0" + separator + reversal + "z";
        string shown = "aNope]NotFound" + Escape('\r') + Escape('\n') + "FromSource[Orders"
            + Escape('\0') + Escape(separator) + Escape(reversal) + "z";
        string expected = "FromSource[" + shown + "]NotFound";

        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Orders"] = orders.AsQueryable(),
            ["Num\nbers"] = new[] { 1, 2 }.AsQueryable()
        };

        var open = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());
        var map = new Dictionary<string, Type> { ["Orders"] = typeof(FromOrder) };

        // Unguarded, behind a policy that hides nothing, and simulated.
        string[] messages =
        {
            Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = hostile })).Message,
            Assert.Throws<LogicException>(() => sources.FilterDynamic(new Filter { From = hostile })).Message,
            Assert.Throws<LogicException>(() => sources.From<FromOrder>(hostile)).Message,
            Assert.Throws<LogicException>(() => sources.ToList(new Summary { From = hostile })).Message,
            (await Assert.ThrowsAsync<LogicException>(() => sources.ToListAsyncDynamic(new Filter { From = hostile }))).Message,
            (await Assert.ThrowsAsync<LogicException>(() => sources.ToListAsync(new Segment { From = hostile }))).Message,
            Assert.Throws<LogicException>(() => open.ToListDynamic(new Filter { From = hostile })).Message,
            Assert.Throws<LogicException>(() => open.From<FromOrder>(hostile)).Message,
            Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                new Filter { From = hostile }, map, TenantContext(), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver())).Message
        };

        foreach (string message in messages)
        {
            Assert.Equal(expected, message);
            Assert.False(message.Any(char.IsControl), message);
            Assert.DoesNotContain(separator, message);
            Assert.DoesNotContain(reversal, message);
        }

        // The other error that names a source, where the name is a key the host wrote.
        string numbers = "FromSource[Num" + Escape('\n') + "bers]ElementTypeMustBeReferenceType";

        Assert.Equal(numbers, Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Num\nbers" })).Message);
        Assert.Equal(numbers, Assert.Throws<LogicException>(() => open.ToListDynamic(new Filter { From = "Num\nbers" })).Message);

        // A name with nothing to escape is answered as it was sent.
        Assert.Equal("FromSource[Sales 2026 / Q1]NotFound",
            Assert.Throws<LogicException>(() => sources.ToListDynamic(new Filter { From = "Sales 2026 / Q1" })).Message);

        // The strict tier names nothing to the caller, and its audit records the name escaped the same way.
        var caller = TenantContext();
        var strict = sources.ApplyPolicy(caller, new DwPolicyOptions { Tier = DwTier.Strict, AuditRefusals = true }, AttrResolver());
        var hidden = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = hostile }));

        Assert.Equal("*", hidden.FieldPath);
        Assert.Equal(shown, Assert.Single(caller.TakeAuditEvents()).FieldPath);
    }

    // ------------------------------------------------------------------ 11. Async, tokens and SQL

    [Fact]
    public async Task Every_async_overload_hands_a_null_request_and_an_unknown_source_back_in_its_task()
    {
        IReadOnlyDictionary<string, IQueryable> sources = BuildSources();
        Summary Grouped() => new() { From = "Nope", GroupBy = new GroupBy { Fields = new() { "Status" } } };

        // Unguarded: the eight asynchronous overloads.
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsyncDynamic((Filter)null!));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsyncDynamic((Filter)null!, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsyncDynamic((Filter)null!, false, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsync((Summary)null!));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsync((Summary)null!, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsync((Summary)null!, false, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsync((Segment)null!));
        await FaultsAsync<ArgumentNullException>(() => sources.ToListAsync((Segment)null!, CancellationToken.None));

        string notFound = ErrorCode.FromSourceNotFound("Nope");

        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsyncDynamic(new Filter { From = "Nope" }))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsyncDynamic(new Filter { From = "Nope" }, CancellationToken.None))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsyncDynamic(new Filter { From = "Nope" }, false, CancellationToken.None))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsync(Grouped()))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsync(Grouped(), CancellationToken.None))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsync(Grouped(), false, CancellationToken.None))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsync(new Segment { From = "Nope" }))).Message);
        Assert.Equal(notFound, (await FaultsAsync<LogicException>(() => sources.ToListAsync(new Segment { From = "Nope" }, CancellationToken.None))).Message);

        // A null dictionary and a protected source fail in the task too.
        IReadOnlyDictionary<string, IQueryable> none = null!;
        await FaultsAsync<ArgumentNullException>(() => none.ToListAsyncDynamic(new Filter { From = "Orders" }));
        await FaultsAsync<PolicyException>(() => sources.ToListAsyncDynamic(new Filter { From = "Invoices" }));

        // Guarded: the same eight, and the refusal of a name the strict tier hides.
        PolicySources handle = sources.ApplyPolicy(TenantContext(), new DwPolicyOptions { Tier = DwTier.Strict }, AttrResolver());

        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsyncDynamic((Filter)null!));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsyncDynamic((Filter)null!, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsyncDynamic((Filter)null!, false, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsync((Summary)null!));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsync((Summary)null!, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsync((Summary)null!, false, CancellationToken.None));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsync((Segment)null!));
        await FaultsAsync<ArgumentNullException>(() => handle.ToListAsync((Segment)null!, CancellationToken.None));

        PolicyException[] refusals =
        {
            await FaultsAsync<PolicyException>(() => handle.ToListAsyncDynamic(new Filter { From = "Nope" })),
            await FaultsAsync<PolicyException>(() => handle.ToListAsyncDynamic(new Filter { From = "Nope" }, CancellationToken.None)),
            await FaultsAsync<PolicyException>(() => handle.ToListAsyncDynamic(new Filter { From = "Nope" }, false, CancellationToken.None)),
            await FaultsAsync<PolicyException>(() => handle.ToListAsync(Grouped())),
            await FaultsAsync<PolicyException>(() => handle.ToListAsync(Grouped(), CancellationToken.None)),
            await FaultsAsync<PolicyException>(() => handle.ToListAsync(Grouped(), false, CancellationToken.None)),
            await FaultsAsync<PolicyException>(() => handle.ToListAsync(new Segment { From = "Nope" })),
            await FaultsAsync<PolicyException>(() => handle.ToListAsync(new Segment { From = "Nope" }, CancellationToken.None))
        };

        Assert.All(refusals, refusal => Assert.Equal(PolicyErrorCode.FromSourceDenied, refusal.ErrorCode));
    }

    [Fact]
    public async Task A_cancelled_token_stops_every_overload_that_takes_one()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        CancellationToken cancelled = new(canceled: true);

        Filter Plain() => new() { From = "orders", Selects = new() { "Id" } };
        Filter Joined() => new() { From = "orders", Joins = new() { CustomersOf("CustomerId") }, Selects = new() { "Id", "c.Name" } };
        Summary Grouped(bool joined) => new()
        {
            From = "orders",
            Joins = joined ? new() { CustomersOf("CustomerId") } : null,
            GroupBy = new GroupBy
            {
                Fields = new() { joined ? "c.Name" : "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "Cnt" } }
            }
        };

        PolicySources handle = sources.ApplyPolicy(
            TenantContext("t1"), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());

        Func<Task>[] calls =
        {
            () => sources.ToListAsyncDynamic(Plain(), cancelled),
            () => sources.ToListAsyncDynamic(Plain(), false, cancelled),
            () => sources.ToListAsyncDynamic(Joined(), cancelled),
            () => sources.ToListAsyncDynamic(Joined(), false, cancelled),
            () => sources.ToListAsync(Grouped(joined: false), cancelled),
            () => sources.ToListAsync(Grouped(joined: false), false, cancelled),
            () => sources.ToListAsync(Grouped(joined: true), cancelled),
            () => sources.ToListAsync(Grouped(joined: true), false, cancelled),
            () => sources.ToListAsync(NorthOrBob("customers"), cancelled),
            () => handle.ToListAsyncDynamic(Plain(), cancelled),
            () => handle.ToListAsyncDynamic(Plain(), false, cancelled),
            () => handle.ToListAsyncDynamic(Joined(), cancelled),
            () => handle.ToListAsyncDynamic(Joined(), false, cancelled),
            () => handle.ToListAsync(Grouped(joined: false), cancelled),
            () => handle.ToListAsync(Grouped(joined: false), false, cancelled),
            () => handle.ToListAsync(Grouped(joined: true), cancelled),
            () => handle.ToListAsync(Grouped(joined: true), false, cancelled),
            () => handle.ToListAsync(NorthOrBob("customers"), cancelled)
        };

        for (int i = 0; i < calls.Length; i++)
        {
            Exception? thrown = await Record.ExceptionAsync(calls[i]);

            Assert.True(thrown is OperationCanceledException, $"Call {i} answered a cancelled token with {thrown?.GetType().Name ?? "a result"}.");
        }

        // The same requests with a live token run, so it is the token that stopped them.
        Assert.Equal(4, (await sources.ToListAsyncDynamic(Joined(), CancellationToken.None)).TotalCount);
        Assert.Equal(4, (await handle.ToListAsyncDynamic(Joined(), CancellationToken.None)).TotalCount);
        Assert.Equal(3, (await handle.ToListAsync(NorthOrBob("customers"), CancellationToken.None)).TotalCount);
    }

    [Fact]
    public async Task A_cancelled_token_stops_every_typed_root_join_ending()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        CancellationToken cancelled = new(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.Orders.AsNoTracking().ToListAsync(new Filter { Joins = new() { CustomersOf("CustomerId") } }, sources, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.Orders.AsNoTracking().ToListAsync(new Filter { Joins = new() { CustomersOf("CustomerId") } }, sources, false, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.Orders.AsNoTracking().ToListAsyncDynamic(
                new Filter { Joins = new() { CustomersOf("CustomerId") }, Selects = new() { "Id", "c.Name" } }, sources, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.Orders.AsNoTracking().ToListAsyncDynamic(
                new Filter { Joins = new() { CustomersOf("CustomerId") }, Selects = new() { "Id", "c.Name" } }, sources, false, cancelled));

        Summary ByCustomer() => new()
        {
            Joins = new() { CustomersOf("CustomerId") },
            GroupBy = new GroupBy
            {
                Fields = new() { "c.Name" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "N" } }
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.Orders.AsNoTracking().ToListAsync(ByCustomer(), sources, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.Orders.AsNoTracking().ToListAsync(ByCustomer(), sources, false, cancelled));
    }

    [Fact]
    public async Task The_generated_SQL_comes_back_only_when_it_is_asked_for()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        Filter Plain() => new() { From = "orders", Selects = new() { "Id" } };
        Filter Joined() => new() { From = "orders", Joins = new() { CustomersOf("CustomerId") }, Selects = new() { "Id", "c.Name" } };
        Summary Grouped(bool joined) => new()
        {
            From = "orders",
            Joins = joined ? new() { CustomersOf("CustomerId") } : null,
            GroupBy = new GroupBy
            {
                Fields = new() { joined ? "c.Name" : "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "Cnt" } }
            }
        };

        // Filter, plain and joined, synchronous and asynchronous.
        Assert.Contains("\"Orders\"", sources.ToListDynamic(Plain(), getQueryString: true).QueryString);
        Assert.Contains("JOIN \"Customers\"", sources.ToListDynamic(Joined(), getQueryString: true).QueryString);
        Assert.Null(sources.ToListDynamic(Plain()).QueryString);
        Assert.Null(sources.ToListDynamic(Joined(), getQueryString: false).QueryString);

        Assert.Contains("\"Orders\"", (await sources.ToListAsyncDynamic(Plain(), getQueryString: true)).QueryString);
        Assert.Contains("\"Orders\"", (await sources.ToListAsyncDynamic(Plain(), true, CancellationToken.None)).QueryString);
        Assert.Contains("JOIN \"Customers\"", (await sources.ToListAsyncDynamic(Joined(), true, CancellationToken.None)).QueryString);
        Assert.Null((await sources.ToListAsyncDynamic(Plain())).QueryString);
        Assert.Null((await sources.ToListAsyncDynamic(Plain(), CancellationToken.None)).QueryString);
        Assert.Null((await sources.ToListAsyncDynamic(Joined(), false, CancellationToken.None)).QueryString);

        // Summary, plain and joined, synchronous and asynchronous.
        Assert.Contains("GROUP BY", sources.ToList(Grouped(joined: false), getQueryString: true).QueryString);
        Assert.Contains("JOIN \"Customers\"", sources.ToList(Grouped(joined: true), getQueryString: true).QueryString);
        Assert.Null(sources.ToList(Grouped(joined: false)).QueryString);
        Assert.Null(sources.ToList(Grouped(joined: true), getQueryString: false).QueryString);

        Assert.Contains("GROUP BY", (await sources.ToListAsync(Grouped(joined: false), getQueryString: true)).QueryString);
        Assert.Contains("GROUP BY", (await sources.ToListAsync(Grouped(joined: false), true, CancellationToken.None)).QueryString);
        Assert.Contains("JOIN \"Customers\"", (await sources.ToListAsync(Grouped(joined: true), true, CancellationToken.None)).QueryString);
        Assert.Null((await sources.ToListAsync(Grouped(joined: false))).QueryString);
        Assert.Null((await sources.ToListAsync(Grouped(joined: false), CancellationToken.None)).QueryString);
        Assert.Null((await sources.ToListAsync(Grouped(joined: true), false, CancellationToken.None)).QueryString);

        // Behind a policy the convenience tier hands it back the same way.
        PolicySources handle = sources.ApplyPolicy(
            TenantContext("t1"), new DwPolicyOptions { Tier = DwTier.Convenience }, AttrResolver());

        Assert.Contains("\"Orders\"", handle.ToListDynamic(Plain(), getQueryString: true).QueryString);
        Assert.Contains("JOIN \"Customers\"", handle.ToListDynamic(Joined(), getQueryString: true).QueryString);
        Assert.Null(handle.ToListDynamic(Plain()).QueryString);
        Assert.Contains("\"Orders\"", (await handle.ToListAsyncDynamic(Plain(), getQueryString: true)).QueryString);
        Assert.Contains("JOIN \"Customers\"", (await handle.ToListAsyncDynamic(Joined(), true, CancellationToken.None)).QueryString);
        Assert.Null((await handle.ToListAsyncDynamic(Plain(), CancellationToken.None)).QueryString);
        Assert.Contains("GROUP BY", handle.ToList(Grouped(joined: false), getQueryString: true).QueryString);
        Assert.Contains("JOIN \"Customers\"", handle.ToList(Grouped(joined: true), getQueryString: true).QueryString);
        Assert.Null(handle.ToList(Grouped(joined: false)).QueryString);
        Assert.Contains("GROUP BY", (await handle.ToListAsync(Grouped(joined: false), getQueryString: true)).QueryString);
        Assert.Contains("JOIN \"Customers\"", (await handle.ToListAsync(Grouped(joined: true), true, CancellationToken.None)).QueryString);
        Assert.Null((await handle.ToListAsync(Grouped(joined: false), CancellationToken.None)).QueryString);
    }

    // ------------------------------------------------------------------ 12. Segment by name

    private static string[] Decisions(PolicyTrace? trace) =>
        trace is null
            ? Array.Empty<string>()
            : trace.Decisions.Select(d => $"{d.FieldPath}|{d.Feature}|{d.Action}|{d.Reason}").ToArray();

    private static void AssertSameSegment<T>(SegmentResult<T> typed, SegmentResult<dynamic> named) where T : class
    {
        Assert.Equal(typed.PageNumber, named.PageNumber);
        Assert.Equal(typed.PageSize, named.PageSize);
        Assert.Equal(typed.PageCount, named.PageCount);
        Assert.Equal(typed.TotalCount, named.TotalCount);
        Assert.Equal(typed.QueryString, named.QueryString);
        Assert.Equal(typed.Policy is null, named.Policy is null);
        Assert.Equal(Decisions(typed.Policy), Decisions(named.Policy));
        Assert.Equal(typed.Data.Count, named.Data.Count);

        for (int i = 0; i < typed.Data.Count; i++)
        {
            T row = Assert.IsType<T>((object)named.Data[i]);

            Assert.Equal(JsonSerializer.Serialize(typed.Data[i]), JsonSerializer.Serialize(row));
        }
    }

    [Fact]
    public async Task A_segment_by_name_is_the_typed_segment_in_every_field_and_row()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        Segment Request(string? from)
        {
            Segment segment = NorthOrBob(from);
            segment.Selects = new() { "Id", "Name" };
            segment.Page = new PageBy { PageNumber = 2, PageSize = 2 };
            return segment;
        }

        SegmentResult<FromCustomer> typed = await db.Customers.AsNoTracking().ToListAsync(Request(null));
        SegmentResult<dynamic> named = await sources.ToListAsync(Request("customers"));

        Assert.Equal((2, 2, 2, 3), (typed.PageNumber, typed.PageSize, typed.PageCount, typed.TotalCount));
        Assert.Equal("Charlie", Assert.Single(typed.Data).Name);
        AssertSameSegment(typed, named);

        // The rows are whole entities, so a member outside Selects is there and holds its default.
        Assert.Equal(string.Empty, ((FromCustomer)Assert.Single(named.Data)).Email);

        // Behind a policy: the same page, the same masked rows and the same record of what was decided.
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };

        Segment Northern(string? from) => new()
        {
            From = from,
            ConditionSets = new()
            {
                new ConditionSet
                {
                    Sort = 1,
                    Intersection = Intersection.Union,
                    ConditionGroup = new ConditionGroup
                    {
                        Conditions = new() { new Condition { Field = "Region", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "North" } } }
                    }
                }
            },
            Selects = new() { "Id", "SecretNote" },
            Orders = new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } },
            Page = new PageBy { PageNumber = 2, PageSize = 2 }
        };

        SegmentResult<ProtectedInvoice> typedGuarded = await db.Invoices.AsNoTracking()
            .ApplyPolicy(TenantContext("t1"), options, AttrResolver())
            .ToListAsync(Northern(null));
        SegmentResult<dynamic> namedGuarded = await sources
            .ApplyPolicy(TenantContext("t1"), options, AttrResolver())
            .ToListAsync(Northern("invoices"));

        Assert.Equal((2, 2, 3, 5), (typedGuarded.PageNumber, typedGuarded.PageSize, typedGuarded.PageCount, typedGuarded.TotalCount));
        Assert.Equal(new[] { 103, 104 }, typedGuarded.Data.Select(i => i.Id));
        Assert.Equal(new[] { "*****", "******" }, typedGuarded.Data.Select(i => i.SecretNote));
        Assert.NotEmpty(Decisions(typedGuarded.Policy));
        AssertSameSegment(typedGuarded, namedGuarded);
    }

    // ------------------------------------------------------------------ 13. Collectible row types

    /// <summary>
    /// Covers the runner table: the one table a call by name adds. What it proves of the other caches on the
    /// path is only that this request, on this provider, left the type collectible.
    /// </summary>
    /// <remarks>
    /// Judged against a control, a second such type no request named, and not by a count of rounds. A list of
    /// the loaded assemblies holds every collectible one for as long as it is kept, and the policy layer keeps
    /// one while it filters the list to index subtypes, which a test on another thread starts: counted, twenty
    /// rounds could end before that was done, the likely cause of a run that failed with no table at fault.
    /// Such a list holds the control as well, so the collector runs until the control is gone, and what still
    /// holds the row type then is something the request left behind.
    /// </remarks>
    [Fact]
    public void The_runner_table_does_not_keep_a_row_type_of_a_collectible_assembly_alive()
    {
        (WeakReference rowType, WeakReference control) = CallByNameOnACollectibleType();

        // Bounded by time alone, read between rounds, so a held control ends the run: its holder is not the library.
        Stopwatch waited = Stopwatch.StartNew();

        do
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        while (control.IsAlive && waited.Elapsed < TimeSpan.FromMinutes(1));

        Assert.False(control.IsAlive, "A collectible type no request named is still alive, so this run can say nothing of the runner table.");
        Assert.False(rowType.IsAlive, "Something the request used, the runner table first, still holds the row type, so its assembly can never unload.");
    }

    /// <summary>
    /// Builds two row types, each in an assembly of its own the runtime may unload, runs a request by name on
    /// the second, and lets go of both.
    /// </summary>
    /// <returns>The row type the request ran on, and the control it did not.</returns>
    /// <remarks>
    /// Not inlined, so nothing of it is on the stack of the test that then collects. The control is built
    /// first and held to the end, so no list of assemblies can hold the row type without it.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference RowType, WeakReference Control) CallByNameOnACollectibleType()
    {
        Type control = CollectibleRowType();
        Type row = CollectibleRowType();

        IQueryable source = (IQueryable)typeof(Queryable).GetMethods()
            .First(method => method.Name == nameof(Queryable.AsQueryable) && method.IsGenericMethod)
            .MakeGenericMethod(row)
            .Invoke(null, new object[] { Array.CreateInstance(row, 0) })!;

        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable> { ["rows"] = source };

        Assert.Equal(row, sources.FilterDynamic(new Filter { From = "rows" }).ElementType);

        (WeakReference, WeakReference) both = (new WeakReference(row), new WeakReference(control));

        GC.KeepAlive(control);

        return both;
    }

    /// <summary>Builds a row type with one property, <c>Id</c>, in a new assembly the runtime may unload.</summary>
    private static Type CollectibleRowType()
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("FromCollectible" + Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.RunAndCollect);
        TypeBuilder builder = assembly.DefineDynamicModule("rows").DefineType("Row", TypeAttributes.Public | TypeAttributes.Class);

        FieldBuilder field = builder.DefineField("_id", typeof(int), FieldAttributes.Private);
        PropertyBuilder property = builder.DefineProperty("Id", PropertyAttributes.None, typeof(int), null);
        MethodBuilder getter = builder.DefineMethod(
            "get_Id", MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig, typeof(int), Type.EmptyTypes);
        ILGenerator il = getter.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Ret);
        property.SetGetMethod(getter);
        builder.DefineDefaultConstructor(MethodAttributes.Public);

        return builder.CreateType()!;
    }
}
