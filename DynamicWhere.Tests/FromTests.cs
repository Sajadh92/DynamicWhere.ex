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
            new() { Id = 101, CustomerId = 2, TenantId = "t1", SecretNote = "S2", InternalCode = "IC2", Amount = 20m, Region = "North" },
            new() { Id = 102, CustomerId = 3, TenantId = "t2", SecretNote = "S3", InternalCode = "IC3", Amount = 30m, Region = "South" },
            new() { Id = 103, CustomerId = 1, TenantId = "t1", SecretNote = "S4", InternalCode = "IC4", Amount = 40m, Region = "North" },
            new() { Id = 104, CustomerId = 2, TenantId = "t1", SecretNote = "S5", InternalCode = "IC5", Amount = 50m, Region = "North" },
            new() { Id = 105, CustomerId = 3, TenantId = "t1", SecretNote = "S6", InternalCode = "IC6", Amount = 60m, Region = "North" }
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
    public void TypedQueryable_IgnoresFrom()
    {
        var (customers, _, _, _, _) = Seed();
        var result = customers.AsQueryable().ToList(new Filter { From = "NonExistentTable" });
        Assert.Equal(3, result.TotalCount);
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
    public async Task Unguarded_ToListAsyncDynamic_WorksWithCancellation()
    {
        var (connection, db, sources) = await OpenSqliteAsync();
        await using var _c = connection;
        await using var _d = db;

        var result = await sources.ToListAsyncDynamic(new Filter { From = "Customers", Selects = new() { "Name" } }, CancellationToken.None);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(3, result.Data.Count);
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
        foreach (dynamic row in result.Data)
        {
            Assert.NotEqual("S1", (string)row.SecretNote); // masked
        }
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
        Assert.True(handle.LastTrace!.Decisions.Count(d => d.Action == PolicyAction.Denied) >= 2);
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

        // Value type in map throws LogicException
        var badMap = new Dictionary<string, Type> { ["Nums"] = typeof(int) };
        Assert.Equal(ErrorCode.FromSourceMustBeClassType("Nums"),
            Assert.Throws<LogicException>(() => PolicySimulator.Simulate(new Filter { From = "Nums" }, badMap, ctx, options, AttrResolver())).Message);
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

        IQueryable orders = sources.From("orders");
        Assert.Equal(typeof(FromOrder), orders.ElementType);
        Assert.Equal(4, orders.Cast<FromOrder>().Count());

        // RequirePolicy entity is refused on unguarded standalone From
        var exPolicy = Assert.Throws<PolicyException>(() => sources.From("Invoices"));
        Assert.Equal(PolicyErrorCode.PolicyRequired, exPolicy.ErrorCode);

        // Guarded standalone From respects RefuseFrom & returns query for allowed entity
        var options = new DwPolicyOptions { Tier = DwTier.Convenience };
        var handle = sources.ApplyPolicy(TenantContext("t1"), options, AttrResolver());
        Assert.Equal(typeof(ProtectedInvoice), handle.From("Invoices").ElementType);

        var exRefused = Assert.Throws<PolicyException>(() => handle.From("Lookups"));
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
        Assert.Equal(typeof(FromOrder), handle.From().ElementType);

        // Empty dictionary still throws InvalidFrom
        IReadOnlyDictionary<string, IQueryable> empty = new Dictionary<string, IQueryable>();
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => empty.From()).Message);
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
        Assert.Equal(ErrorCode.InvalidFrom, Assert.Throws<LogicException>(() => handleRequire.From()).Message);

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
}
