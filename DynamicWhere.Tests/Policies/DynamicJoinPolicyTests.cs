using System.Data;
using System.Globalization;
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
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// Security, masking, scoping, anti-oracle, audit, group-floor, and simulation tests for dynamic
/// <c>JOIN</c> queries under <c>ApplyPolicy</c>.
/// </summary>
public sealed class DynamicJoinPolicyTests : IDisposable
{
    public class PlainInvoice
    {
        public long Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public long? BankUploadId { get; set; }
        public long? RegionLedgerId { get; set; }

        [DwNoJoin]
        public long? SecretJoinKey { get; set; }
    }

    [DwEntity(RequirePolicy = true)]
    public class GuardedBankUpload
    {
        public long Id { get; set; }

        [DwForceWhere(Operator.Equal, ContextValue = "TenantId")]
        [DwNoWhere]
        public int TenantId { get; set; }

        [DwAlias("upload_file")]
        public string FileName { get; set; } = string.Empty;

        [DwMask(MaskStrategy.Fixed, Text = "[REDACTED]")]
        [DwAudit]
        public string SecretIban { get; set; } = string.Empty;

        [DwGeneralize(GeneralizeMode.Round, Step = 100, AllowAggregate = true, MinGroupSize = 2)]
        public int Fee { get; set; }

        [DwNoSelect]
        [DwNoWhere]
        [DwNoOrder]
        [DwNoGroup]
        [DwNoAggregate]
        public string InternalNotes { get; set; } = string.Empty;

        [DwNoJoin]
        public long JoinRestrictedCode { get; set; }

        [DwCost(50)]
        public string ExpensivePayload { get; set; } = string.Empty;
    }

    public class RegionLedger
    {
        public long Id { get; set; }

        [DwRequireWhere]
        public string Region { get; set; } = string.Empty;

        public string LedgerName { get; set; } = string.Empty;
    }

    private sealed class JoinPolicyDbContext : DbContext
    {
        public JoinPolicyDbContext(DbContextOptions<JoinPolicyDbContext> options) : base(options) { }

        public DbSet<PlainInvoice> Invoices => Set<PlainInvoice>();
        public DbSet<GuardedBankUpload> BankUploads => Set<GuardedBankUpload>();
        public DbSet<RegionLedger> RegionLedgers => Set<RegionLedger>();
    }

    private readonly SqliteConnection _connection;
    private readonly JoinPolicyDbContext _db;

    public DynamicJoinPolicyTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var dbOptions = new DbContextOptionsBuilder<JoinPolicyDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new JoinPolicyDbContext(dbOptions);
        _db.Database.EnsureCreated();

        _db.BankUploads.AddRange(
            new GuardedBankUpload
            {
                Id = 10,
                TenantId = 1,
                FileName = "t1_alpha.csv",
                SecretIban = "IQ99RAFIDAIN0001",
                Fee = 110, // Rounds to 100
                InternalNotes = "top-secret-1",
                JoinRestrictedCode = 500,
                ExpensivePayload = "blob-1"
            },
            new GuardedBankUpload
            {
                Id = 11,
                TenantId = 1,
                FileName = "t1_beta.csv",
                SecretIban = "IQ99RAFIDAIN0002",
                Fee = 130, // Also rounds to 100 (for AmbiguousGroupKey test)
                InternalNotes = "top-secret-2",
                JoinRestrictedCode = 501,
                ExpensivePayload = "blob-2"
            },
            new GuardedBankUpload
            {
                Id = 20,
                TenantId = 2, // Cross-tenant record! Must NEVER leak to Tenant 1!
                FileName = "t2_foreign.csv",
                SecretIban = "IQ99FOREIGN9999",
                Fee = 900,
                InternalNotes = "foreign-secret",
                JoinRestrictedCode = 502,
                ExpensivePayload = "blob-3"
            });

        _db.RegionLedgers.AddRange(
            new RegionLedger { Id = 1, Region = "IQ", LedgerName = "Baghdad Main" },
            new RegionLedger { Id = 2, Region = "AE", LedgerName = "Dubai Branch" });

        _db.Invoices.AddRange(
            new PlainInvoice { Id = 1, Number = "INV-1", Amount = 1000m, BankUploadId = 10, RegionLedgerId = 1, SecretJoinKey = 10 },
            new PlainInvoice { Id = 2, Number = "INV-2", Amount = 2000m, BankUploadId = 10, RegionLedgerId = 1, SecretJoinKey = 10 },
            new PlainInvoice { Id = 3, Number = "INV-3", Amount = 500m, BankUploadId = 11, RegionLedgerId = 1, SecretJoinKey = 11 },
            new PlainInvoice { Id = 4, Number = "INV-CROSS", Amount = 750m, BankUploadId = 20, RegionLedgerId = 2 }, // Points to Tenant 2 upload!
            new PlainInvoice { Id = 5, Number = "INV-MANUAL", Amount = 300m, BankUploadId = null, RegionLedgerId = 1 });

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private IReadOnlyDictionary<string, IQueryable> Sources() =>
        new Dictionary<string, IQueryable>
        {
            ["BankUploads"] = _db.BankUploads,
            ["RegionLedgers"] = _db.RegionLedgers
        };

    private static DwPolicyContext Caller(int tenantId = 1) =>
        new DwPolicyContext()
            .WithSubject(DwSubjectKind.User, "u-1")
            .WithValue("TenantId", tenantId);

    private static DwPolicyOptions Options(DwTier tier = DwTier.Convenience)
    {
        var opts = new DwPolicyOptions
        {
            Tier = tier,
            IncludeTraceInResult = true
        };
        opts.Caps.MinGroupSize = 1;
        opts.Entities.Expose<PlainInvoice>("Invoices");
        opts.Entities.Expose<GuardedBankUpload>("BankUploads");
        opts.Entities.Expose<RegionLedger>("RegionLedgers");
        return opts;
    }

    private static PolicyResolver Resolver() =>
        new(new IDwPolicyProvider[] { new AttributePolicyProvider() });

    private T Stored<T>(string sql)
    {
        var connection = _db.Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
        {
            connection.Open();
        }

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        object? value = command.ExecuteScalar();
        return (T)Convert.ChangeType(value!, typeof(T), CultureInfo.InvariantCulture);
    }

    // =========================================================================
    // 1. RequirePolicy & Tracking-Corruption Protection on Joined Entities
    // =========================================================================

    [Fact]
    public void RequirePolicy_on_joined_entity_blocks_unguarded_query_even_when_root_is_unprotected()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "upload.FileName" }
        };

        // PlainInvoice does NOT have RequirePolicy, so unguarded without joins works,
        // MUST throw PolicyRequired when joining GuardedBankUpload!
        PolicyException ex = Assert.Throws<PolicyException>(() => _db.Invoices.ToListDynamic(filter, Sources()));
        Assert.Equal(PolicyErrorCode.PolicyRequired, ex.ErrorCode);
    }

    [Fact]
    public async Task Masked_joined_entities_are_detached_with_AsNoTracking_and_never_corrupt_database()
    {
        // Select whole joined alias ("upload") so actual GuardedBankUpload instances are materialized when possible,
        // or narrowed when [DwNoSelect] synthesizes projection; test also with an entity that has ONLY [DwMask] and no [DwNoSelect].
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "upload.SecretIban" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> res = await _db.Invoices
            .ApplyPolicy(Caller(1), Options(), Resolver())
            .ToListAsyncDynamic(filter, Sources());

        Assert.Equal(3, res.TotalCount);
        Assert.Equal("[REDACTED]", (string)res.Data[0].upload.SecretIban);

        // Ensure NO GuardedBankUpload entity was attached to EF ChangeTracker!
        Assert.Empty(_db.ChangeTracker.Entries<GuardedBankUpload>());

        // Modify an unrelated tracked invoice and SaveChanges in the same DbContext.
        PlainInvoice tracked = _db.Invoices.Single(i => i.Id == 1);
        tracked.Amount = 1001m;
        _db.SaveChanges();

        // Verify raw SQLite value of SecretIban was NEVER overwritten by "[REDACTED]".
        string rawIban = Stored<string>("SELECT SecretIban FROM BankUploads WHERE Id = 10");
        Assert.Equal("IQ99RAFIDAIN0001", rawIban);
    }

    // =========================================================================
    // 2. [DwForceWhere] Scoping on Left Join Without Cross-Tenant Leakage
    // =========================================================================

    [Fact]
    public async Task ForcedPredicate_on_LeftJoin_scopes_inner_source_preserving_left_rows_and_hiding_foreign_tenant()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "upload.upload_file", "upload.SecretIban" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> res = await _db.Invoices
            .ApplyPolicy(Caller(tenantId: 1), Options(), Resolver())
            .ToListAsyncDynamic(filter, Sources());

        // All 5 invoices stay in the Left Join result!
        Assert.Equal(5, res.TotalCount);

        // INV-1 (Id 1) -> matched Tenant 1 upload, aliased as upload_file & masked SecretIban
        IDictionary<string, object?> upload0 = (IDictionary<string, object?>)res.Data[0].upload;
        Assert.Equal("t1_alpha.csv", (string)upload0["upload_file"]!);
        Assert.Equal("[REDACTED]", (string)upload0["SecretIban"]!);

        // INV-CROSS (Id 4, index 3) points to BankUploadId = 20 (Tenant 2!) -> MUST appear as upload == null!
        Assert.Equal("INV-CROSS", (string)res.Data[3].Number);
        Assert.Null((object?)res.Data[3].upload);

        // INV-MANUAL (Id 5, index 4) has BankUploadId = null -> upload == null
        Assert.Equal("INV-MANUAL", (string)res.Data[4].Number);
        Assert.Null((object?)res.Data[4].upload);
    }

    // =========================================================================
    // 3. [DwNoJoin], [DwNoSelect] Synthesis, [DwRequireWhere], Schema CanJoin
    // =========================================================================

    [Fact]
    public void DwNoJoin_denies_joining_on_restricted_left_or_right_field_and_schema_reports_CanJoin()
    {
        DwPolicyOptions opts = Options();
        PolicySchema schema = PolicySchemaBuilder.Describe(typeof(PlainInvoice), opts.Entities, Caller(), opts, Resolver());
        Assert.False(schema.Fields.Single(f => f.Path == "SecretJoinKey").CanJoin);
        Assert.True(schema.Fields.Single(f => f.Path == "BankUploadId").CanJoin);

        // Denied on root LeftField
        var leftDenied = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Target = "BankUploads",
                    Alias = "u",
                    On = new List<JoinCondition> { new() { LeftField = "SecretJoinKey", RightField = "Id" } }
                }
            }
        };

        PolicyException leftEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), Options(), Resolver()).ToListDynamic(leftDenied, Sources()));
        Assert.Equal(PolicyErrorCode.FieldDeniedForJoin, leftEx.ErrorCode);
        Assert.Equal("SecretJoinKey", leftEx.FieldPath);

        // Denied on joined RightField under Strict tier -> FieldPath is "*"
        var rightDenied = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Target = "BankUploads",
                    Alias = "u",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "JoinRestrictedCode" } }
                }
            }
        };

        PolicyException rightEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), Options(DwTier.Strict), Resolver()).ToListDynamic(rightDenied, Sources()));
        Assert.Equal(PolicyErrorCode.FieldDeniedForJoin, rightEx.ErrorCode);
        Assert.Equal("*", rightEx.FieldPath);
    }

    [Fact]
    public async Task Null_Selects_synthesizes_projection_withholding_denied_fields_from_joined_entity()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            // Selects intentionally null! GuardedBankUpload.InternalNotes has [DwNoSelect].
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> res = await _db.Invoices
            .ApplyPolicy(Caller(1), Options(), Resolver())
            .ToListAsyncDynamic(filter, Sources());

        Assert.Equal(3, res.TotalCount);
        IDictionary<string, object?> uploadDict = (IDictionary<string, object?>)res.Data[0].upload;

        // InternalNotes MUST NOT exist on the projected joined object!
        Assert.False(uploadDict.ContainsKey("InternalNotes"));
        // Allowed & aliased/masked fields DO exist and are transformed!
        Assert.Equal("t1_alpha.csv", (string)uploadDict["upload_file"]!);
        Assert.Equal("[REDACTED]", (string)uploadDict["SecretIban"]!);
        Assert.Equal(100, (int)uploadDict["Fee"]!);
    }

    [Fact]
    public void DwRequireWhere_on_joined_entity_is_enforced_and_satisfied_by_conjunctive_filter()
    {
        var missingReq = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "RegionLedgers",
                    Alias = "rl",
                    On = new List<JoinCondition> { new() { LeftField = "RegionLedgerId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "rl.LedgerName" }
        };

        PolicyException ex = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), Options(), Resolver()).ToListDynamic(missingReq, Sources()));
        Assert.Equal(PolicyErrorCode.RequiredFilterMissing, ex.ErrorCode);

        // Satisfied when conjunctive condition on rl.Region is supplied:
        Filter satisfied = missingReq.Clone();
        satisfied.ConditionGroup = new ConditionGroup
        {
            Connector = Connector.And,
            Conditions = new List<Condition>
            {
                new() { Sort = 1, Field = "rl.Region", DataType = DataType.Text, Operator = Operator.Equal, Values = { "IQ" } }
            }
        };

        FilterResult<dynamic> ok = _db.Invoices
            .ApplyPolicy(Caller(), Options(), Resolver())
            .ToListDynamic(satisfied, Sources());
        Assert.Equal(4, ok.TotalCount);
    }

    // =========================================================================
    // 4. Audit, Summary GroupFloor, AmbiguousGroupKey, Unmaterialized Guard
    // =========================================================================

    [Fact]
    public async Task DwAudit_on_joined_entity_records_audit_event_under_joined_entity_type_name()
    {
        DwPolicyContext caller = Caller(1);

        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "upload.SecretIban" }
        };

        await _db.Invoices.ApplyPolicy(caller, Options(), Resolver()).ToListAsyncDynamic(filter, Sources());

        IReadOnlyList<DwAuditEvent> events = caller.TakeAuditEvents();
        DwAuditEvent ibanAudit = Assert.Single(events, e => e.FieldPath == "SecretIban");
        Assert.Equal(typeof(GuardedBankUpload).FullName, ibanAudit.EntityType);
        Assert.Equal(PolicyFeature.Select, ibanAudit.Feature);
        Assert.Equal(PolicyEffect.Mask, ibanAudit.Effect);
    }

    [Fact]
    public async Task Summary_enforces_GroupFloor_transforms_joined_aggregates_renames_aliases_and_refuses_collisions()
    {
        // 1. Group by aliased joined field "upload.upload_file" and aggregate "upload.Fee" (which has MinGroupSize = 2 & Round Step = 100).
        // "t1_alpha.csv" names uploads 10 and 12, two fees (survives floor of 2; Sum(110, 110, 110) = 330 -> rounded to 300).
        // "t1_beta.csv" is upload 11 alone (suppressed by floor of 2!), and stays so with a second invoice on it:
        // two invoices carrying one fee are still one fee.
        _db.BankUploads.Add(new GuardedBankUpload { Id = 12, TenantId = 1, FileName = "t1_alpha.csv", Fee = 110 });
        _db.Invoices.AddRange(
            new PlainInvoice { Id = 6, Number = "INV-6", Amount = 1m, BankUploadId = 12 },
            new PlainInvoice { Id = 7, Number = "INV-7", Amount = 1m, BankUploadId = 11 });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        var summary = new Summary
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "upload.upload_file" },
                AggregateBy = new List<AggregateBy>
                {
                    new() { Alias = "Cnt", Aggregator = Aggregator.Count },
                    new() { Field = "upload.Fee", Alias = "TotalFee", Aggregator = Aggregator.Sumation }
                }
            }
        };

        SummaryResult res = await _db.Invoices
            .ApplyPolicy(Caller(1), Options(), Resolver())
            .ToListAsync(summary, Sources());

        Assert.Single(res.Data);
        IDictionary<string, object?> row = (IDictionary<string, object?>)res.Data[0];

        // Internal __dwGroupSize column MUST be stripped!
        Assert.False(row.ContainsKey("__dwGroupSize"));
        // Aliased joined grouping key emitted as "uploadupload_file"
        Assert.Equal("t1_alpha.csv", (string)row["uploadupload_file"]!);
        Assert.Equal(3, Convert.ToInt32(row["Cnt"]));
        // 110 + 110 + 110 = 330, generalized (Round Step = 100) -> 300!
        Assert.Equal(300, Convert.ToInt32(row["TotalFee"]));

        // 2. Grouping by upload.Fee where 110 and 130 are distinct SQL groups that both round to 100 -> AmbiguousGroupKey!
        var collidingSummary = new Summary
        {
            Joins = summary.Joins,
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "upload.Fee" },
                AggregateBy = new List<AggregateBy>
                {
                    new() { Alias = "Cnt", Aggregator = Aggregator.Count }
                }
            }
        };

        PolicyException collision = await Assert.ThrowsAsync<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(1), Options(), Resolver()).ToListAsync(collidingSummary, Sources()));
        Assert.Equal(PolicyErrorCode.AmbiguousGroupKey, collision.ErrorCode);
    }

    [Fact]
    public void Composable_FilterDynamic_and_Summary_refuse_unmaterialized_query_when_joined_entity_has_transforms()
    {
        // PlainInvoice has ZERO transforms, while GuardedBankUpload has [DwMask] & [DwGeneralize].
        // FilterDynamic / Summary MUST refuse to hand out an unmaterialized IQueryable!
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "upload.SecretIban" }
        };

        PolicyException ex = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(1), Options(), Resolver()).FilterDynamic(filter, Sources()));
        Assert.Equal(PolicyErrorCode.TransformRequiresMaterialization, ex.ErrorCode);
    }

    // =========================================================================
    // 5. Caps (MaxJoins, MaxQueryCost), Strict Anti-Oracle, and PolicySimulator
    // =========================================================================

    [Fact]
    public void MaxJoins_and_MaxQueryCost_caps_are_enforced_across_joined_entities()
    {
        DwPolicyOptions maxJoinOpts = Options();
        maxJoinOpts.Caps.MaxJoins = 1;

        var twoJoins = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "BankUploads", Alias = "u1", On = { new() { LeftField = "BankUploadId", RightField = "Id" } } },
                new() { Sort = 2, Target = "RegionLedgers", Alias = "r1", On = { new() { LeftField = "RegionLedgerId", RightField = "Id" } } }
            }
        };

        PolicyException capEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), maxJoinOpts, Resolver()).ToListDynamic(twoJoins, Sources()));
        Assert.Equal(PolicyErrorCode.CapExceeded, capEx.ErrorCode);

        // MaxQueryCost: GuardedBankUpload.ExpensivePayload has [DwCost(50)]
        DwPolicyOptions costOpts = Options();
        costOpts.Caps.MaxQueryCost = 40;

        var expensiveFilter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "BankUploads", Alias = "u", On = { new() { LeftField = "BankUploadId", RightField = "Id" } } }
            },
            Selects = new List<string> { "Number", "u.ExpensivePayload" }
        };

        PolicyException costEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), costOpts, Resolver()).ToListDynamic(expensiveFilter, Sources()));
        Assert.Equal(PolicyErrorCode.QueryCostExceeded, costEx.ErrorCode);
    }

    [Fact]
    public void Strict_tier_hides_existence_of_unknown_join_targets_and_unknown_or_denied_joined_fields()
    {
        DwPolicyOptions strict = Options(DwTier.Strict);

        // 1. Unknown join target -> PolicyException(JoinTargetDenied, "*") instead of LogicException!
        var unknownTarget = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "HiddenAdminTable", Alias = "h", On = { new() { LeftField = "Id", RightField = "Id" } } }
            }
        };

        PolicyException targetEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), strict, Resolver()).ToListDynamic(unknownTarget, Sources()));
        Assert.Equal(PolicyErrorCode.JoinTargetDenied, targetEx.ErrorCode);
        Assert.Equal("*", targetEx.FieldPath);

        // 2. Unknown joined field vs denied joined field -> indistinguishable FieldDeniedForSelect with "*"
        var unknownField = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "BankUploads", Alias = "u", On = { new() { LeftField = "BankUploadId", RightField = "Id" } } }
            },
            Selects = new List<string> { "u.NonExistentSecretColumn" }
        };

        var deniedField = new Filter
        {
            Joins = unknownField.Joins,
            Selects = new List<string> { "u.InternalNotes" }
        };

        PolicyException unkEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), strict, Resolver()).ToListDynamic(unknownField, Sources()));
        PolicyException denEx = Assert.Throws<PolicyException>(() =>
            _db.Invoices.ApplyPolicy(Caller(), strict, Resolver()).ToListDynamic(deniedField, Sources()));

        Assert.Equal(PolicyErrorCode.FieldDeniedForSelect, unkEx.ErrorCode);
        Assert.Equal(denEx.ErrorCode, unkEx.ErrorCode);
        Assert.Equal("*", unkEx.FieldPath);
        Assert.Equal(denEx.FieldPath, unkEx.FieldPath);
    }

    [Fact]
    public void PolicySimulator_simulates_joined_filters_and_summaries_via_DwEntityCatalog_without_auditing()
    {
        DwPolicyContext caller = Caller(1);
        DwPolicyOptions opts = Options(DwTier.Convenience);

        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "BankUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "BankUploadId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Number", "upload.upload_file", "upload.InternalNotes", "upload.SecretIban" }
        };

        PolicySimulation<Filter> sim = PolicySimulator.Simulate<PlainInvoice>(filter, caller, opts, Resolver());

        Assert.True(sim.WouldRun);
        Assert.NotNull(sim.Clause);
        // Canonicalized upload_file -> FileName, kept SecretIban, and dropped denied InternalNotes!
        Assert.Contains("upload.FileName", sim.Clause!.Selects!);
        Assert.Contains("upload.SecretIban", sim.Clause.Selects!);
        Assert.DoesNotContain("upload.InternalNotes", sim.Clause.Selects!);

        // Simulation MUST NOT write to the caller's real audit log!
        Assert.Empty(caller.TakeAuditEvents());
    }
}
