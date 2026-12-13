using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Source;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DynamicWhere.Tests;

/// <summary>
/// End-to-end tests for JSON-driven dynamic <c>JOIN</c> (<c>Inner</c> and <c>Left</c>) across
/// <see cref="Filter"/> and <see cref="Summary"/> on both EF Core SQLite and in-memory <see cref="IQueryable{T}"/>.
/// </summary>
public sealed class DynamicJoinTests : IDisposable
{
    // Strongly-typed DDD value-object ID (struct) to test struct key unification and ValueConverter translation.
    public readonly record struct ExternalBatchKey(long Value);

    public class JoinPayment
    {
        public long Id { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public decimal NetAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public long? PaymentUploadId { get; set; }
        public string TenantCode { get; set; } = string.Empty;
        public int? BatchSeq { get; set; }
        public int CreatedByUserId { get; set; }
        public ExternalBatchKey? BatchKey { get; set; }
    }

    public class JoinPaymentUpload
    {
        public long Id { get; set; }
        public string FileName { get; set; } = string.Empty;
        public int TotalRecords { get; set; }
        public decimal DeclaredTotal { get; set; }
        public string Status { get; set; } = string.Empty;
        public long? FundingAccountId { get; set; }
        public string TenantCode { get; set; } = string.Empty;
        public int? BatchSeq { get; set; }
        public ExternalBatchKey BatchKey { get; set; }
        public List<JoinUploadTag> Tags { get; set; } = new();
    }

    public class JoinUploadTag
    {
        public long Id { get; set; }
        public long JoinPaymentUploadId { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    public class JoinFundingAccount
    {
        public long Id { get; set; }
        public string AccountNumber { get; set; } = string.Empty;
        public string BankName { get; set; } = string.Empty;
        public decimal Balance { get; set; }
    }

    public class JoinPortalUser
    {
        public int Id { get; set; }
        public long LegacyLongId { get; set; }
        public string Username { get; set; } = string.Empty;
        public int? ManagerId { get; set; }
    }

    public class UploadSummaryDto
    {
        public long UploadId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int RecordCount { get; set; }
    }

    private sealed class JoinDbContext : DbContext
    {
        public JoinDbContext(DbContextOptions<JoinDbContext> options) : base(options) { }

        public DbSet<JoinPayment> Payments => Set<JoinPayment>();
        public DbSet<JoinPaymentUpload> PaymentUploads => Set<JoinPaymentUpload>();
        public DbSet<JoinUploadTag> UploadTags => Set<JoinUploadTag>();
        public DbSet<JoinFundingAccount> FundingAccounts => Set<JoinFundingAccount>();
        public DbSet<JoinPortalUser> PortalUsers => Set<JoinPortalUser>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var keyConverter = new ValueConverter<ExternalBatchKey, long>(
                k => k.Value,
                v => new ExternalBatchKey(v));

            var nullableKeyConverter = new ValueConverter<ExternalBatchKey?, long?>(
                k => k.HasValue ? k.Value.Value : null,
                v => v.HasValue ? new ExternalBatchKey(v.Value) : null);

            modelBuilder.Entity<JoinPayment>(b =>
            {
                b.HasKey(x => x.Id);
                b.Property(x => x.NetAmount).HasConversion<double>();
                b.Property(x => x.BatchKey).HasConversion(nullableKeyConverter);
            });

            modelBuilder.Entity<JoinPaymentUpload>(b =>
            {
                b.HasKey(x => x.Id);
                b.Property(x => x.DeclaredTotal).HasConversion<double>();
                b.Property(x => x.BatchKey).HasConversion(keyConverter);
                b.HasMany(x => x.Tags)
                    .WithOne()
                    .HasForeignKey(t => t.JoinPaymentUploadId);
            });

            modelBuilder.Entity<JoinUploadTag>().HasKey(x => x.Id);
            modelBuilder.Entity<JoinFundingAccount>(b =>
            {
                b.HasKey(x => x.Id);
                b.Property(x => x.Balance).HasConversion<double>();
            });
            modelBuilder.Entity<JoinPortalUser>().HasKey(x => x.Id);
        }
    }

    private readonly SqliteConnection _connection;
    private readonly JoinDbContext _db;

    private readonly List<JoinPayment> _memPayments;
    private readonly List<JoinPaymentUpload> _memUploads;
    private readonly List<JoinFundingAccount> _memAccounts;
    private readonly List<JoinPortalUser> _memUsers;

    public DynamicJoinTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<JoinDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new JoinDbContext(options);
        _db.Database.EnsureCreated();

        _memAccounts = new List<JoinFundingAccount>
        {
            new() { Id = 100, AccountNumber = "IQ-001", BankName = "Rafidain", Balance = 50000m },
            new() { Id = 200, AccountNumber = "IQ-002", BankName = "TBI", Balance = 120000m }
        };

        _memUploads = new List<JoinPaymentUpload>
        {
            new()
            {
                Id = 10,
                FileName = "jan_payroll.csv",
                TotalRecords = 80,
                DeclaredTotal = 1500m,
                Status = "Approved",
                FundingAccountId = 100,
                TenantCode = "T1",
                BatchSeq = 1,
                BatchKey = new ExternalBatchKey(9001),
                Tags = new List<JoinUploadTag>
                {
                    new() { Id = 1, JoinPaymentUploadId = 10, Label = "urgent" },
                    new() { Id = 2, JoinPaymentUploadId = 10, Label = "payroll" }
                }
            },
            new()
            {
                Id = 20,
                FileName = "feb_vendors.csv",
                TotalRecords = 30,
                DeclaredTotal = 700m,
                Status = "PendingUpload",
                FundingAccountId = null, // No funding account (tests 2nd hop Left Join null)
                TenantCode = "T1",
                BatchSeq = 2,
                BatchKey = new ExternalBatchKey(9002),
                Tags = new List<JoinUploadTag>
                {
                    new() { Id = 3, JoinPaymentUploadId = 20, Label = "vendor" }
                }
            },
            new()
            {
                Id = 30,
                FileName = "null_seq_batch.csv",
                TotalRecords = 15,
                DeclaredTotal = 200m,
                Status = "Draft",
                FundingAccountId = 200,
                TenantCode = "T1",
                BatchSeq = null, // Null composite key part — must NEVER match null == null!
                BatchKey = new ExternalBatchKey(9003),
                Tags = new List<JoinUploadTag>()
            }
        };

        _memPayments = new List<JoinPayment>
        {
            new()
            {
                Id = 1,
                ReferenceNumber = "PAY-001",
                NetAmount = 1000m,
                Status = "Settled",
                PaymentUploadId = 10,
                TenantCode = "T1",
                BatchSeq = 1,
                CreatedByUserId = 2,
                BatchKey = new ExternalBatchKey(9001)
            },
            new()
            {
                Id = 2,
                ReferenceNumber = "PAY-002",
                NetAmount = 500m,
                Status = "Settled",
                PaymentUploadId = 10,
                TenantCode = "T1",
                BatchSeq = 1,
                CreatedByUserId = 3,
                BatchKey = new ExternalBatchKey(9001)
            },
            new()
            {
                Id = 3,
                ReferenceNumber = "PAY-003",
                NetAmount = 700m,
                Status = "Processing",
                PaymentUploadId = 20,
                TenantCode = "T1",
                BatchSeq = 2,
                CreatedByUserId = 2,
                BatchKey = new ExternalBatchKey(9002)
            },
            new()
            {
                Id = 4,
                ReferenceNumber = "PAY-MANUAL",
                NetAmount = 250m,
                Status = "Settled",
                PaymentUploadId = null, // Manual payment without upload (tests Left Join null)
                TenantCode = "T1",
                BatchSeq = null,
                CreatedByUserId = 1,
                BatchKey = null
            }
        };

        _memUsers = new List<JoinPortalUser>
        {
            new() { Id = 1, LegacyLongId = 1L, Username = "ceo", ManagerId = null },
            new() { Id = 2, LegacyLongId = 2L, Username = "lead", ManagerId = 1 },
            new() { Id = 3, LegacyLongId = 3L, Username = "analyst", ManagerId = 2 }
        };

        _db.FundingAccounts.AddRange(_memAccounts);
        _db.PaymentUploads.AddRange(_memUploads);
        _db.Payments.AddRange(_memPayments);
        _db.PortalUsers.AddRange(_memUsers);
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private IReadOnlyDictionary<string, IQueryable> EfSources() =>
        new Dictionary<string, IQueryable>
        {
            ["PaymentUploads"] = _db.PaymentUploads,
            ["FundingAccounts"] = _db.FundingAccounts,
            ["PortalUsers"] = _db.PortalUsers
        };

    private IReadOnlyDictionary<string, IQueryable> MemSources() =>
        new Dictionary<string, IQueryable>
        {
            ["PaymentUploads"] = _memUploads.AsQueryable(),
            ["FundingAccounts"] = _memAccounts.AsQueryable(),
            ["PortalUsers"] = _memUsers.AsQueryable()
        };

    // =========================================================================
    // 1. Inner Join & Multi-hop Left Join (EF Core SQLite + In-Memory Parity)
    // =========================================================================

    [Fact]
    public async Task InnerJoin_excludes_unmatched_rows_and_generates_sql_join()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "PaymentUploadId", RightField = "Id" }
                    }
                }
            },
            Selects = new List<string> { "ReferenceNumber", "NetAmount", "upload.FileName", "upload.TotalRecords" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efResult = await _db.Payments.ToListAsyncDynamic(filter, EfSources(), getQueryString: true);
        FilterResult<dynamic> memResult = _memPayments.AsQueryable().ToListDynamic(filter, MemSources());

        Assert.Equal(3, efResult.TotalCount);
        Assert.Equal(3, memResult.TotalCount);
        Assert.NotNull(efResult.QueryString);
        Assert.Contains("JOIN", efResult.QueryString!, StringComparison.OrdinalIgnoreCase);

        Assert.Equal("PAY-001", (string)efResult.Data[0].ReferenceNumber);
        Assert.Equal("jan_payroll.csv", (string)efResult.Data[0].upload.FileName);
        Assert.Equal(80, (int)efResult.Data[0].upload.TotalRecords);

        Assert.Equal("PAY-003", (string)memResult.Data[2].ReferenceNumber);
        Assert.Equal("feb_vendors.csv", (string)memResult.Data[2].upload.FileName);
    }

    [Fact]
    public async Task MultiHop_LeftJoin_preserves_unmatched_rows_and_null_nested_objects()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "PaymentUploadId", RightField = "Id" }
                    }
                },
                new()
                {
                    Sort = 2,
                    Type = JoinType.Left,
                    Target = "FundingAccounts",
                    Alias = "fa",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "upload.FundingAccountId", RightField = "Id" }
                    }
                }
            },
            Selects = new List<string>
            {
                "ReferenceNumber",
                "upload.FileName",
                "upload.TotalRecords", // Non-nullable int on joined entity!
                "fa.AccountNumber",
                "fa.Balance"           // Non-nullable decimal on 2nd-hop joined entity!
            },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efResult = await _db.Payments.ToListAsyncDynamic(filter, EfSources(), getQueryString: true);
        FilterResult<dynamic> memResult = _memPayments.AsQueryable().ToListDynamic(filter, MemSources());

        Assert.Contains("LEFT JOIN", efResult.QueryString!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(4, efResult.TotalCount);
        Assert.Equal(4, memResult.TotalCount);

        foreach (FilterResult<dynamic> res in new[] { efResult, memResult })
        {
            // Row 0 (PAY-001): matched upload AND matched funding account
            Assert.Equal("PAY-001", (string)res.Data[0].ReferenceNumber);
            Assert.Equal("jan_payroll.csv", (string)res.Data[0].upload.FileName);
            Assert.Equal(80, (int)res.Data[0].upload.TotalRecords);
            Assert.Equal("IQ-001", (string)res.Data[0].fa.AccountNumber);
            Assert.Equal(50000m, (decimal)res.Data[0].fa.Balance);

            // Row 2 (PAY-003): matched upload, NO funding account (fa == null)
            Assert.Equal("PAY-003", (string)res.Data[2].ReferenceNumber);
            Assert.Equal("feb_vendors.csv", (string)res.Data[2].upload.FileName);
            Assert.Null((object?)res.Data[2].fa);

            // Row 3 (PAY-MANUAL): NO upload, NO funding account (both null)
            Assert.Equal("PAY-MANUAL", (string)res.Data[3].ReferenceNumber);
            Assert.Null((object?)res.Data[3].upload);
            Assert.Null((object?)res.Data[3].fa);
        }
    }

    [Fact]
    public async Task LeftJoin_with_Where_Order_and_Paging_on_joined_fields_handles_nulls_cleanly()
    {
        // Filter where upload.FileName IsNull -> returns ONLY PAY-MANUAL!
        var unmatchedFilter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            },
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions = new List<Condition>
                {
                    new() { Sort = 1, Field = "upload.FileName", DataType = DataType.Text, Operator = Operator.IsNull }
                }
            },
            Selects = new List<string> { "ReferenceNumber", "upload.FileName" }
        };

        FilterResult<dynamic> efUnmatched = await _db.Payments.ToListAsyncDynamic(unmatchedFilter, EfSources());
        FilterResult<dynamic> memUnmatched = _memPayments.AsQueryable().ToListDynamic(unmatchedFilter, MemSources());

        Assert.Single(efUnmatched.Data);
        Assert.Single(memUnmatched.Data);
        Assert.Equal("PAY-MANUAL", (string)efUnmatched.Data[0].ReferenceNumber);
        Assert.Equal("PAY-MANUAL", (string)memUnmatched.Data[0].ReferenceNumber);

        // Order all 4 rows by non-nullable upload.TotalRecords Descending with PageSize = 2
        var orderedPaged = new Filter
        {
            Joins = unmatchedFilter.Joins,
            Selects = new List<string> { "ReferenceNumber", "upload.TotalRecords" },
            Orders = new List<OrderBy>
            {
                new() { Sort = 1, Field = "upload.TotalRecords", Direction = Direction.Descending },
                new() { Sort = 2, Field = "Id", Direction = Direction.Ascending }
            },
            Page = new PageBy { PageNumber = 1, PageSize = 2 }
        };

        FilterResult<dynamic> efOrdered = await _db.Payments.ToListAsyncDynamic(orderedPaged, EfSources());
        FilterResult<dynamic> memOrdered = _memPayments.AsQueryable().ToListDynamic(orderedPaged, MemSources());

        Assert.Equal(4, efOrdered.TotalCount);
        Assert.Equal(2, efOrdered.PageCount);
        Assert.Equal(2, efOrdered.Data.Count);
        Assert.Equal("PAY-001", (string)efOrdered.Data[0].ReferenceNumber);
        Assert.Equal("PAY-002", (string)efOrdered.Data[1].ReferenceNumber);
        Assert.Equal("PAY-001", (string)memOrdered.Data[0].ReferenceNumber);
    }

    [Fact]
    public async Task Joined_entity_collection_navigation_works_in_Where_clause()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            },
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions = new List<Condition>
                {
                    new()
                    {
                        Sort = 1,
                        Field = "upload.Tags.Label",
                        DataType = DataType.Text,
                        Operator = Operator.Equal,
                        Values = new List<object> { "urgent" }
                    }
                }
            },
            Selects = new List<string> { "ReferenceNumber" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efRes = await _db.Payments.ToListAsyncDynamic(filter, EfSources());
        FilterResult<dynamic> memRes = _memPayments.AsQueryable().ToListDynamic(filter, MemSources());

        Assert.Equal(2, efRes.TotalCount);
        Assert.Equal(2, memRes.TotalCount);
        Assert.Equal("PAY-001", (string)efRes.Data[0].ReferenceNumber);
        Assert.Equal("PAY-002", (string)efRes.Data[1].ReferenceNumber);
    }

    // =========================================================================
    // 2. Key Coercion, Composite Keys, Null-Rejection Parity, Struct IDs
    // =========================================================================

    [Fact]
    public async Task Composite_On_keys_match_multi_column_and_never_match_null_with_null()
    {
        // PAY-MANUAL has (TenantCode = "T1", BatchSeq = null), and Upload 30 ALSO has (TenantCode = "T1", BatchSeq = null).
        // Under SQL semantics (and our SqlNullRejectingComparer in memory), NULL == NULL MUST NOT MATCH!
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "TenantCode", RightField = "TenantCode" },
                        new() { LeftField = "BatchSeq", RightField = "BatchSeq" }
                    }
                }
            },
            Selects = new List<string> { "ReferenceNumber", "upload.FileName" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efRes = await _db.Payments.ToListAsyncDynamic(filter, EfSources());
        FilterResult<dynamic> memRes = _memPayments.AsQueryable().ToListDynamic(filter, MemSources());

        Assert.Equal(4, efRes.TotalCount);
        Assert.Equal(4, memRes.TotalCount);

        // PAY-MANUAL (index 3) MUST have upload == null in BOTH EF Core SQLite AND in-memory!
        Assert.Null((object?)efRes.Data[3].upload);
        Assert.Null((object?)memRes.Data[3].upload);
        Assert.Equal("jan_payroll.csv", (string)efRes.Data[0].upload.FileName);
        Assert.Equal("jan_payroll.csv", (string)memRes.Data[0].upload.FileName);
    }

    [Fact]
    public async Task Numeric_widening_and_StronglyTyped_struct_keys_unify_across_joins()
    {
        // 1. Numeric widening: Payment.CreatedByUserId (int) <-> PortalUser.LegacyLongId (long)
        // 2. DDD Strongly-typed struct ID: Payment.BatchKey (ExternalBatchKey?) <-> PaymentUpload.BatchKey (ExternalBatchKey)
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "PortalUsers",
                    Alias = "creator",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "CreatedByUserId", RightField = "LegacyLongId" }
                    }
                },
                new()
                {
                    Sort = 2,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition>
                    {
                        new() { LeftField = "BatchKey", RightField = "BatchKey" }
                    }
                }
            },
            Selects = new List<string> { "ReferenceNumber", "creator.Username", "upload.FileName" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efRes = await _db.Payments.ToListAsyncDynamic(filter, EfSources());
        FilterResult<dynamic> memRes = _memPayments.AsQueryable().ToListDynamic(filter, MemSources());

        Assert.Equal(4, efRes.TotalCount);
        Assert.Equal(4, memRes.TotalCount);

        Assert.Equal("lead", (string)efRes.Data[0].creator.Username);
        Assert.Equal("jan_payroll.csv", (string)efRes.Data[0].upload.FileName);
        Assert.Equal("ceo", (string)efRes.Data[3].creator.Username);
        Assert.Null((object?)efRes.Data[3].upload);

        Assert.Equal("lead", (string)memRes.Data[0].creator.Username);
        Assert.Equal("jan_payroll.csv", (string)memRes.Data[0].upload.FileName);
        Assert.Null((object?)memRes.Data[3].upload);
    }

    // =========================================================================
    // 3. Self-Join, Projected DTO Target, >8 Joins Fallback, Typed Filter<T>
    // =========================================================================

    [Fact]
    public async Task SelfJoin_multi_hop_joins_same_table_under_distinct_aliases()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PortalUsers",
                    Alias = "mgr",
                    On = new List<JoinCondition> { new() { LeftField = "ManagerId", RightField = "Id" } }
                },
                new()
                {
                    Sort = 2,
                    Type = JoinType.Left,
                    Target = "PortalUsers",
                    Alias = "skipMgr",
                    On = new List<JoinCondition> { new() { LeftField = "mgr.ManagerId", RightField = "Id" } }
                }
            },
            Selects = new List<string> { "Username", "mgr.Username", "skipMgr.Username" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efRes = await _db.PortalUsers.ToListAsyncDynamic(filter, EfSources());

        Assert.Equal(3, efRes.TotalCount);
        // ceo -> null, null
        Assert.Equal("ceo", (string)efRes.Data[0].Username);
        Assert.Null((object?)efRes.Data[0].mgr);
        // analyst -> lead -> ceo
        Assert.Equal("analyst", (string)efRes.Data[2].Username);
        Assert.Equal("lead", (string)efRes.Data[2].mgr.Username);
        Assert.Equal("ceo", (string)efRes.Data[2].skipMgr.Username);
    }

    [Fact]
    public async Task LeftJoin_against_projected_DTO_queryable_translates_cleanly()
    {
        IQueryable<UploadSummaryDto> projectedUploads = _db.PaymentUploads.Select(u => new UploadSummaryDto
        {
            UploadId = u.Id,
            Title = u.FileName,
            RecordCount = u.TotalRecords
        });

        var sources = new Dictionary<string, IQueryable> { ["UploadDtos"] = projectedUploads };

        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "UploadDtos",
                    Alias = "dto",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "UploadId" } }
                }
            },
            Selects = new List<string> { "ReferenceNumber", "dto.Title", "dto.RecordCount" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> res = await _db.Payments.ToListAsyncDynamic(filter, sources);
        Assert.Equal(4, res.TotalCount);
        Assert.Equal("jan_payroll.csv", (string)res.Data[0].dto.Title);
        Assert.Equal(80, (int)res.Data[0].dto.RecordCount);
        Assert.Null((object?)res.Data[3].dto.Title);
        Assert.Null((object?)res.Data[3].dto.RecordCount);
    }

    [Fact]
    public async Task Nine_joins_use_recursive_DwJoinNode_fallback_carrier_cleanly()
    {
        var joins = Enumerable.Range(1, 9)
            .Select(i => new JoinBy
            {
                Sort = i,
                Type = JoinType.Left,
                Target = "PortalUsers",
                Alias = $"u{i}",
                On = new List<JoinCondition> { new() { LeftField = "CreatedByUserId", RightField = "Id" } }
            })
            .ToList();

        var filter = new Filter
        {
            Joins = joins,
            Selects = new List<string> { "ReferenceNumber", "u1.Username", "u9.Username" },
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions = new List<Condition>
                {
                    new() { Sort = 1, Field = "u9.Username", DataType = DataType.Text, Operator = Operator.Equal, Values = { "lead" } }
                }
            },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> efRes = await _db.Payments.ToListAsyncDynamic(filter, EfSources());
        FilterResult<dynamic> memRes = _memPayments.AsQueryable().ToListDynamic(filter, MemSources());

        Assert.Equal(2, efRes.TotalCount);
        Assert.Equal(2, memRes.TotalCount);
        Assert.Equal("lead", (string)efRes.Data[0].u9.Username);
        Assert.Equal("lead", (string)memRes.Data[0].u9.Username);
    }

    [Fact]
    public async Task StronglyTyped_ToListAsync_filters_and_orders_by_joined_tables_returning_TRoot()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            },
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions = new List<Condition>
                {
                    new() { Sort = 1, Field = "upload.TotalRecords", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = { 50 } }
                }
            },
            Selects = new List<string> { "Id", "ReferenceNumber", "NetAmount" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "NetAmount", Direction = Direction.Descending } }
        };

        FilterResult<JoinPayment> typed = await _db.Payments.ToListAsync(filter, EfSources());
        Assert.Equal(2, typed.TotalCount);
        Assert.Equal("PAY-001", typed.Data[0].ReferenceNumber);
        Assert.Equal("PAY-002", typed.Data[1].ReferenceNumber);
    }

    [Fact]
    public async Task Default_null_Selects_and_whole_alias_Selects_project_cleanly()
    {
        var nullSelectsFilter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } }
        };

        FilterResult<dynamic> res = await _db.Payments.ToListAsyncDynamic(nullSelectsFilter, EfSources());
        Assert.Equal(4, res.TotalCount);
        Assert.Equal("PAY-001", (string)res.Data[0].ReferenceNumber);
        Assert.Equal("jan_payroll.csv", ((JoinPaymentUpload)res.Data[0].upload).FileName);
        Assert.Null((object?)res.Data[3].upload);
    }

    // =========================================================================
    // 4. Summary (GroupBy + AggregateBy + Having + Orders + Colliding Names)
    // =========================================================================

    [Fact]
    public async Task Summary_across_LeftJoin_aggregates_root_and_joined_fields_and_avoids_key_collisions()
    {
        // Both JoinPayment and JoinPaymentUpload have a property named "Status"!
        // Grouping by ["Status", "upload.Status"] must not collide internally and must emit Status & uploadStatus.
        var summary = new Summary
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Left,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            },
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "Status", "upload.Status" },
                AggregateBy = new List<AggregateBy>
                {
                    new() { Alias = "PaymentsCount", Aggregator = Aggregator.Count },
                    new() { Field = "NetAmount", Alias = "TotalNet", Aggregator = Aggregator.Sumation },
                    new() { Field = "upload.TotalRecords", Alias = "MaxUploadRecords", Aggregator = Aggregator.Maximum }
                }
            },
            Orders = new List<OrderBy>
            {
                new() { Sort = 1, Field = "TotalNet", Direction = Direction.Descending }
            }
        };

        SummaryResult efSum = await _db.Payments.ToListAsync(summary, EfSources(), getQueryString: true);
        SummaryResult memSum = _memPayments.AsQueryable().ToList(summary, MemSources());

        Assert.Equal(3, efSum.TotalCount);
        Assert.Equal(3, memSum.TotalCount);
        Assert.NotNull(efSum.QueryString);

        // Top group: Status = "Settled", uploadStatus = "Approved", Count = 2, TotalNet = 1500, MaxUploadRecords = 80
        Assert.Equal("Settled", (string)efSum.Data[0].Status);
        Assert.Equal("Approved", (string)efSum.Data[0].uploadStatus);
        Assert.Equal(2, (int)efSum.Data[0].PaymentsCount);
        Assert.Equal(1500m, Convert.ToDecimal((object)efSum.Data[0].TotalNet));
        Assert.Equal(80, Convert.ToInt32((object)efSum.Data[0].MaxUploadRecords));

        // Unmatched Left Join group: Status = "Settled", uploadStatus = null, Count = 1, TotalNet = 250
        Assert.Equal("Settled", (string)efSum.Data[2].Status);
        Assert.Null((object?)efSum.Data[2].uploadStatus);
        Assert.Equal(250m, Convert.ToDecimal((object)efSum.Data[2].TotalNet));
    }

    [Fact]
    public async Task Summary_Having_filters_on_joined_group_key_and_aggregate_alias()
    {
        var summary = new Summary
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Type = JoinType.Inner,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            },
            GroupBy = new GroupBy
            {
                Fields = new List<string> { "upload.FileName" },
                AggregateBy = new List<AggregateBy>
                {
                    new() { Alias = "PaymentsCount", Aggregator = Aggregator.Count },
                    new() { Field = "NetAmount", Alias = "TotalNetAmount", Aggregator = Aggregator.Sumation }
                }
            },
            Having = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions = new List<Condition>
                {
                    new() { Sort = 1, Field = "PaymentsCount", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = { 1 } }
                }
            }
        };

        SummaryResult efSum = await _db.Payments.ToListAsync(summary, EfSources());
        Assert.Equal(1, efSum.TotalCount);
        Assert.Equal("jan_payroll.csv", (string)efSum.Data[0].uploadFileName);
        Assert.Equal(2, (int)efSum.Data[0].PaymentsCount);
    }

    // =========================================================================
    // 5. Validation & Error Codes (LogicException)
    // =========================================================================

    [Fact]
    public void Passing_non_empty_Joins_without_joinSources_is_refused()
    {
        var filter = new Filter
        {
            Joins = new List<JoinBy>
            {
                new()
                {
                    Sort = 1,
                    Target = "PaymentUploads",
                    Alias = "upload",
                    On = new List<JoinCondition> { new() { LeftField = "PaymentUploadId", RightField = "Id" } }
                }
            }
        };

        LogicException ex = Assert.Throws<LogicException>(() => _db.Payments.ToList(filter));
        Assert.Equal(ErrorCode.JoinSourcesRequired, ex.Message);
    }

    [Fact]
    public void Malformed_duplicate_reserved_colliding_and_forward_joins_throw_deterministic_ErrorCodes()
    {
        // 1. Null JoinBy entry
        var nullJoin = new Filter { Joins = new List<JoinBy> { null! } };
        Assert.Equal(ErrorCode.NullEntry("Joins"), Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(nullJoin, EfSources())).Message);

        // 2. Duplicate Sort
        var dupSort = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "PaymentUploads", Alias = "u1", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } },
                new() { Sort = 1, Target = "PaymentUploads", Alias = "u2", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            }
        };
        Assert.Equal(ErrorCode.JoinsUniqueSort, Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(dupSort, EfSources())).Message);

        // 3. Reserved word as alias ("np")
        var reservedAlias = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "PaymentUploads", Alias = "np", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            }
        };
        Assert.Equal(ErrorCode.InvalidJoinAlias, Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(reservedAlias, EfSources())).Message);

        // 4. Alias colliding with root property ("Status")
        var collidingAlias = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "PaymentUploads", Alias = "Status", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            }
        };
        Assert.Equal(ErrorCode.JoinAliasCollidesWithRootMember("Status"),
            Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(collidingAlias, EfSources())).Message);

        // 5. Forward alias reference (Sort 1 references alias declared at Sort 2)
        var forwardRef = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "FundingAccounts", Alias = "fa", On = { new() { LeftField = "upload.FundingAccountId", RightField = "Id" } } },
                new() { Sort = 2, Target = "PaymentUploads", Alias = "upload", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            }
        };
        Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(forwardRef, EfSources()));

        // 6. Unknown target
        var unknownTarget = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "NonExistentTable", Alias = "x", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            }
        };
        Assert.Equal(ErrorCode.JoinTargetNotFound("NonExistentTable"),
            Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(unknownTarget, EfSources())).Message);

        // 7. Provider mismatch (EF root + in-memory join source)
        var mismatch = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "PaymentUploads", Alias = "u", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            }
        };
        Assert.Equal(ErrorCode.JoinProviderMismatch("PaymentUploads"),
            Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(mismatch, MemSources())).Message);

        // 8. Incompatible key types (string ReferenceNumber vs long Id)
        var badKeys = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "PaymentUploads", Alias = "u", On = { new() { LeftField = "ReferenceNumber", RightField = "Id" } } }
            }
        };
        Assert.Equal(ErrorCode.IncompatibleJoinKeyTypes("ReferenceNumber", "String", "Id", "Int64"),
            Assert.Throws<LogicException>(() => _db.Payments.ToListDynamic(badKeys, EfSources())).Message);

        // 9. Typed ToList<T> attempting to project a joined field in Selects
        var typedBadSelect = new Filter
        {
            Joins = new List<JoinBy>
            {
                new() { Sort = 1, Target = "PaymentUploads", Alias = "u", On = { new() { LeftField = "PaymentUploadId", RightField = "Id" } } }
            },
            Selects = new List<string> { "ReferenceNumber", "u.FileName" }
        };
        Assert.Equal(ErrorCode.TypedSelectCannotProjectJoinedField("u.FileName"),
            Assert.Throws<LogicException>(() => _db.Payments.ToList(typedBadSelect, EfSources())).Message);
    }
}
