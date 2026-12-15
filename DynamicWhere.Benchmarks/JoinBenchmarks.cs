using BenchmarkDotNet.Attributes;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Discovery;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;

namespace DynamicWhere.Benchmarks;

/// <summary>
/// Measures dynamic <c>JOIN</c> overhead across unguarded and policy-guarded pipelines:
/// zero-join fast path, single left join, multi-hop composite left join, typed root join filter,
/// joined summary aggregation, multi-entity policy gating/masking, and join simulation.
/// </summary>
[MemoryDiagnoser]
public class JoinBenchmarks
{
    private List<BenchPayment> _payments = null!;
    private List<BenchUpload> _uploads = null!;
    private List<BenchAccount> _accounts = null!;

    private IQueryable<BenchPayment> _paymentSource = null!;
    private IReadOnlyDictionary<string, IQueryable> _joinSources = null!;

    private DwPolicyContext _caller = null!;
    private DwPolicyOptions _options = null!;
    private PolicyResolver _resolver = null!;

    private Filter _noJoinFilter = null!;
    private Filter _singleLeftJoinFilter = null!;
    private Filter _multiHopJoinFilter = null!;
    private Filter _typedJoinFilter = null!;
    private Summary _joinedSummary = null!;

    [Params(100, 5_000)]
    public int RowCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        int uploadCount = Math.Max(10, RowCount / 5);
        int accountCount = Math.Max(5, uploadCount / 4);

        _accounts = new List<BenchAccount>(accountCount);
        for (int i = 1; i <= accountCount; i++)
        {
            _accounts.Add(new BenchAccount
            {
                Id = i,
                AccountNumber = $"IQ98RAFIDAIN{i:D6}",
                BankName = i % 2 == 0 ? "Rafidain" : "TBI"
            });
        }

        _uploads = new List<BenchUpload>(uploadCount);
        for (int i = 1; i <= uploadCount; i++)
        {
            _uploads.Add(new BenchUpload
            {
                Id = i,
                TenantId = 1,
                TenantCode = "T1",
                BatchSeq = i,
                FileName = $"payroll_batch_{i}.csv",
                TotalRecords = 20 + (i % 100),
                OperatorEmail = $"op{i}@bank.example.com",
                FundingAccountId = i % 5 == 0 ? null : (i % accountCount) + 1
            });
        }

        _payments = new List<BenchPayment>(RowCount);
        for (int i = 1; i <= RowCount; i++)
        {
            bool manual = i % 10 == 0;
            int uploadId = (i % uploadCount) + 1;

            _payments.Add(new BenchPayment
            {
                Id = i,
                ReferenceNumber = $"PAY-{i:D6}",
                NetAmount = 100m + (i % 50) * 25m,
                Status = i % 3 == 0 ? "Processing" : "Settled",
                TenantCode = "T1",
                PaymentUploadId = manual ? null : uploadId,
                BatchSeq = manual ? null : uploadId
            });
        }

        _paymentSource = _payments.AsQueryable();
        _joinSources = new Dictionary<string, IQueryable>
        {
            ["PaymentUploads"] = _uploads.AsQueryable(),
            ["FundingAccounts"] = _accounts.AsQueryable()
        };

        _options = new DwPolicyOptions { Tier = DwTier.Convenience };
        _options.Caps.MinGroupSize = 1;
        _options.Entities
            .Expose<BenchPayment>("Payments")
            .Expose<BenchUpload>("PaymentUploads")
            .Expose<BenchAccount>("FundingAccounts");

        _resolver = new PolicyResolver(new IDwPolicyProvider[] { new AttributePolicyProvider() });
        _caller = new DwPolicyContext()
            .WithSubject(DwSubjectKind.User, "bench-user")
            .WithValue("TenantId", 1);

        _noJoinFilter = new Filter
        {
            ConditionGroup = new ConditionGroup
            {
                Connector = Connector.And,
                Conditions =
                {
                    new Condition { Sort = 1, Field = "Status", DataType = DataType.Text, Operator = Operator.Equal, Values = { "Settled" } }
                }
            },
            Selects = new List<string> { "Id", "ReferenceNumber", "NetAmount" },
            Page = new PageBy { PageNumber = 1, PageSize = 50 }
        };

        _singleLeftJoinFilter = new Filter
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
                Conditions =
                {
                    new Condition { Sort = 1, Field = "upload.TotalRecords", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = { 40 } }
                }
            },
            Selects = new List<string> { "ReferenceNumber", "NetAmount", "upload.FileName", "upload.OperatorEmail" },
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "Id", Direction = Direction.Ascending } },
            Page = new PageBy { PageNumber = 1, PageSize = 50 }
        };

        _multiHopJoinFilter = new Filter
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
            Selects = new List<string> { "ReferenceNumber", "NetAmount", "upload.FileName", "fa.AccountNumber" },
            Page = new PageBy { PageNumber = 1, PageSize = 50 }
        };

        _typedJoinFilter = new Filter
        {
            Joins = _singleLeftJoinFilter.Joins,
            ConditionGroup = _singleLeftJoinFilter.ConditionGroup,
            Orders = new List<OrderBy> { new() { Sort = 1, Field = "NetAmount", Direction = Direction.Descending } },
            Page = new PageBy { PageNumber = 1, PageSize = 50 }
        };

        _joinedSummary = new Summary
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
                Fields = new List<string> { "Status", "upload.FileName" },
                AggregateBy = new List<AggregateBy>
                {
                    new() { Alias = "PaymentsCount", Aggregator = Aggregator.Count },
                    new() { Field = "NetAmount", Alias = "TotalNet", Aggregator = Aggregator.Sumation }
                }
            },
            Page = new PageBy { PageNumber = 1, PageSize = 25 }
        };
    }

    /// <summary>Fast-path baseline: joinSources passed with empty/null Joins.</summary>
    [Benchmark(Baseline = true)]
    public int FastPathNoJoins() =>
        _paymentSource.ToListDynamic(_noJoinFilter, _joinSources).Data.Count;

    /// <summary>Unguarded single Left Join with joined Where, Order, Page, and dynamic projection.</summary>
    [Benchmark]
    public int UnguardedSingleLeftJoin() =>
        _paymentSource.ToListDynamic(_singleLeftJoinFilter, _joinSources).Data.Count;

    /// <summary>Unguarded two-hop Left Join with composite key on hop 1 and nullable FK on hop 2.</summary>
    [Benchmark]
    public int UnguardedMultiHopCompositeJoin() =>
        _paymentSource.ToListDynamic(_multiHopJoinFilter, _joinSources).Data.Count;

    /// <summary>Unguarded strongly-typed FilterResult&lt;T&gt; filtering on a joined table.</summary>
    [Benchmark]
    public int UnguardedTypedJoinFilter() =>
        _paymentSource.ToList(_typedJoinFilter, _joinSources).Data.Count;

    /// <summary>Unguarded Summary grouping and aggregating across root and joined tables.</summary>
    [Benchmark]
    public int UnguardedJoinedSummary() =>
        _paymentSource.ToList(_joinedSummary, _joinSources).Data.Count;

    /// <summary>Policy-guarded Left Join with inner [DwForceWhere], outbound email masking, and [DwAlias] rename.</summary>
    [Benchmark]
    public int GuardedSingleLeftJoinMasked() =>
        _paymentSource.ApplyPolicy(_caller, _options, _resolver).ToListDynamic(_singleLeftJoinFilter, _joinSources).Data.Count;

    /// <summary>Dry policy simulation of a multi-hop joined filter via DwEntityCatalog.</summary>
    [Benchmark]
    public PolicySimulation<Filter> SimulateMultiHopJoin() =>
        PolicySimulator.Simulate<BenchPayment>(_multiHopJoinFilter, _caller, _options, _resolver);
}

public class BenchPayment
{
    public long Id { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public decimal NetAmount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string TenantCode { get; set; } = string.Empty;
    public long? PaymentUploadId { get; set; }
    public int? BatchSeq { get; set; }
}

public class BenchUpload
{
    public long Id { get; set; }

    [DwForceWhere(Operator.Equal, ContextValue = "TenantId")]
    public int TenantId { get; set; }

    public string TenantCode { get; set; } = string.Empty;
    public int? BatchSeq { get; set; }

    [DwAlias("batch_file")]
    public string FileName { get; set; } = string.Empty;

    public int TotalRecords { get; set; }

    [DwMask(MaskStrategy.Email)]
    [DwNoOrder]
    public string OperatorEmail { get; set; } = string.Empty;

    public long? FundingAccountId { get; set; }
}

public class BenchAccount
{
    public long Id { get; set; }

    [DwMask(MaskStrategy.Partial, KeepEnd = 4)]
    [DwNoOrder]
    public string AccountNumber { get; set; } = string.Empty;

    public string BankName { get; set; } = string.Empty;
}
