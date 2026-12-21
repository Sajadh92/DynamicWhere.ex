using BenchmarkDotNet.Attributes;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;

namespace DynamicWhere.Benchmarks;

/// <summary>
/// Measures <c>From</c> dynamic root-source dispatch overhead against direct typed <c>ToListDynamic</c>
/// calls across unguarded, policy-guarded, and joined queries.
/// </summary>
[MemoryDiagnoser]
public class FromBenchmarks
{
    private List<FromBenchOrder> _orders = null!;
    private List<FromBenchCustomer> _customers = null!;
    private IQueryable<FromBenchOrder> _orderQuery = null!;
    private IReadOnlyDictionary<string, IQueryable> _sources = null!;

    private Filter _directFilter = null!;
    private Filter _fromFilter = null!;
    private Filter _fromJoinFilter = null!;

    private DwPolicyContext _context = null!;
    private DwPolicyOptions _options = null!;
    private PolicyResolver _resolver = null!;

    [Params(100, 5_000)]
    public int RowCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        int customerCount = Math.Max(10, RowCount / 10);
        _customers = Enumerable.Range(1, customerCount)
            .Select(i => new FromBenchCustomer { Id = i, Name = $"Customer {i}", Secret = $"S{i}" })
            .ToList();

        _orders = Enumerable.Range(1, RowCount)
            .Select(i => new FromBenchOrder
            {
                Id = i,
                CustomerId = (i % customerCount) + 1,
                Total = i * 1.5m,
                Status = i % 2 == 0 ? "Paid" : "Pending"
            })
            .ToList();

        _orderQuery = _orders.AsQueryable();
        _sources = new Dictionary<string, IQueryable>(StringComparer.OrdinalIgnoreCase)
        {
            ["Orders"] = _orders.AsQueryable(),
            ["Customers"] = _customers.AsQueryable()
        };

        _directFilter = new Filter
        {
            ConditionGroup = new ConditionGroup
            {
                Conditions = new()
                {
                    new Condition { Field = "Status", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "Paid" } }
                }
            },
            Selects = new() { "Id", "Total" },
            Page = new PageBy { PageNumber = 1, PageSize = 25 }
        };

        _fromFilter = _directFilter.Clone();
        _fromFilter.From = "Orders";

        _fromJoinFilter = new Filter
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
            Page = new PageBy { PageNumber = 1, PageSize = 25 }
        };

        _context = new DwPolicyContext();

        _options = new DwPolicyOptions { Tier = DwTier.Strict, RequireCatalogForFrom = true };
        _options.Entities.Expose<FromBenchOrder>("Orders").Expose<FromBenchCustomer>("Customers");
        _options.Freeze();

        _resolver = new PolicyResolver(new IDwPolicyProvider[] { new AttributePolicyProvider() });
    }

    [Benchmark(Baseline = true)]
    public int Direct_ToListDynamic() =>
        _orderQuery.ToListDynamic(_directFilter).Data.Count;

    [Benchmark]
    public int From_ToListDynamic() =>
        _sources.ToListDynamic(_fromFilter).Data.Count;

    [Benchmark]
    public int Direct_Policy_ToListDynamic() =>
        _orderQuery.ApplyPolicy(_context, _options, _resolver).ToListDynamic(_directFilter).Data.Count;

    [Benchmark]
    public int From_Policy_ToListDynamic() =>
        _sources.ApplyPolicy(_context, _options, _resolver).ToListDynamic(_fromFilter).Data.Count;

    [Benchmark]
    public int From_Policy_WithJoin_ToListDynamic() =>
        _sources.ApplyPolicy(_context, _options, _resolver).ToListDynamic(_fromJoinFilter).Data.Count;

    public sealed class FromBenchOrder
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public decimal Total { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    [DwEntity(RequirePolicy = true)]
    public sealed class FromBenchCustomer
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        [DwMask(MaskStrategy.Full)]
        public string Secret { get; set; } = string.Empty;
    }
}
