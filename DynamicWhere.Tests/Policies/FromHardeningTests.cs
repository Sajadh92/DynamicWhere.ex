using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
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

namespace DynamicWhere.Tests.Policies;

/// <summary>
/// What a request run by <c>From</c> must not reach, disclose or skip. Each test is a request that did, before
/// the fix it names: a guarded handle that handed back the bare table, a source closed as a root and read
/// through a join, a strict refusal that said which of three reasons refused, and a simulation that disagreed
/// with the call it simulates.
/// </summary>
public sealed class FromHardeningTests : IDisposable
{
    private sealed class Customer
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class Order
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public int Quantity { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    [DwEntity(RequirePolicy = true)]
    private sealed class Invoice
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }

        [DwForceWhere(Operator.Equal, ContextValue = "tenant")]
        public string TenantId { get; set; } = string.Empty;

        [DwMask(MaskStrategy.Full)]
        public string SecretNote { get; set; } = string.Empty;

        public double Amount { get; set; }
        public string Region { get; set; } = string.Empty;
    }

    /// <summary>Joined to, never read as a root.</summary>
    [DwEntity(RequirePolicy = true, RefuseFrom = true)]
    private sealed class Lookup
    {
        public int Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    /// <summary>In the host's dictionary and in no catalogue.</summary>
    private sealed class Internal
    {
        public int Id { get; set; }
        public string Secret { get; set; } = string.Empty;
    }

    private sealed class Db : DbContext
    {
        public Db(DbContextOptions<Db> options) : base(options) { }

        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<Order> Orders => Set<Order>();
        public DbSet<Invoice> Invoices => Set<Invoice>();
        public DbSet<Lookup> Lookups => Set<Lookup>();
        public DbSet<Internal> Internals => Set<Internal>();
    }

    private static readonly Dictionary<int, string> Secrets = new()
    {
        [100] = "S1", [101] = "S22", [102] = "S333", [103] = "S4444", [104] = "S55555", [105] = "S666666"
    };

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    private readonly Db _db;

    public FromHardeningTests()
    {
        _connection.Open();
        _db = new Db(new DbContextOptionsBuilder<Db>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _db.Customers.AddRange(
            new Customer { Id = 1, Name = "Alice" },
            new Customer { Id = 2, Name = "Bob" },
            new Customer { Id = 3, Name = "Charlie" });

        _db.Orders.AddRange(
            new Order { Id = 10, CustomerId = 1, Quantity = 1, Status = "Paid" },
            new Order { Id = 11, CustomerId = 1, Quantity = 2, Status = "Pending" },
            new Order { Id = 12, CustomerId = 2, Quantity = 3, Status = "Paid" },
            new Order { Id = 13, CustomerId = 3, Quantity = 4, Status = "Paid" });

        _db.Invoices.AddRange(
            new Invoice { Id = 100, CustomerId = 1, TenantId = "t1", SecretNote = Secrets[100], Amount = 10, Region = "North" },
            new Invoice { Id = 101, CustomerId = 2, TenantId = "t1", SecretNote = Secrets[101], Amount = 20, Region = "North" },
            new Invoice { Id = 102, CustomerId = 3, TenantId = "t2", SecretNote = Secrets[102], Amount = 30, Region = "South" },
            new Invoice { Id = 103, CustomerId = 1, TenantId = "t1", SecretNote = Secrets[103], Amount = 40, Region = "North" },
            new Invoice { Id = 104, CustomerId = 2, TenantId = "t1", SecretNote = Secrets[104], Amount = 50, Region = "North" },
            new Invoice { Id = 105, CustomerId = 3, TenantId = "t1", SecretNote = Secrets[105], Amount = 60, Region = "North" });

        _db.Lookups.AddRange(
            new Lookup { Id = 1, Label = "VIP" },
            new Lookup { Id = 2, Label = "Standard" });

        _db.Internals.AddRange(
            new Internal { Id = 1, Secret = "INT-1" },
            new Internal { Id = 2, Secret = "INT-2" },
            new Internal { Id = 3, Secret = "INT-3" });

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    public static TheoryData<DwTier> Tiers => new() { DwTier.Strict, DwTier.Convenience };

    /// <summary>Everything the host lists, the source no catalogue exposes among it.</summary>
    private IReadOnlyDictionary<string, IQueryable> Sources(bool withInternals = true)
    {
        Dictionary<string, IQueryable> sources = new()
        {
            ["Customers"] = _db.Customers.AsNoTracking(),
            ["Orders"] = _db.Orders.AsNoTracking(),
            ["Invoices"] = _db.Invoices.AsNoTracking(),
            ["Lookups"] = _db.Lookups.AsNoTracking()
        };

        if (withInternals)
        {
            sources["Internals"] = _db.Internals.AsNoTracking();
        }

        return sources;
    }

    private static Dictionary<string, Type> Types(IReadOnlyDictionary<string, IQueryable> sources) =>
        sources.ToDictionary(entry => entry.Key, entry => entry.Value.ElementType);

    private static DwPolicyContext Caller(string tenant = "t1", bool dryRun = false)
    {
        DwPolicyContext caller = new DwPolicyContext { DryRun = dryRun }.WithValue("tenant", tenant);

        caller.MarkPrepared();

        return caller;
    }

    private static PolicyResolver Attributes() => new(new IDwPolicyProvider[] { new AttributePolicyProvider() });

    /// <summary>A posture that audits refusals; with <paramref name="catalogue"/>, one that exposes all but <c>Internals</c>.</summary>
    private static DwPolicyOptions Options(DwTier tier, bool catalogue = false, bool dryRun = false)
    {
        DwPolicyOptions options = new()
        {
            Tier = tier,
            DryRun = dryRun,
            AuditRefusals = true,
            RequireCatalogForFrom = catalogue,
            Caps = { MinGroupSize = 1 }
        };

        if (catalogue)
        {
            options.Entities
                .Expose<Customer>("Customers")
                .Expose<Order>("Orders")
                .Expose<Invoice>("Invoices")
                .Expose<Lookup>("Lookups");
        }

        return options;
    }

    private static JoinBy Join(string target, string alias, string leftField, string rightField = "Id") => new()
    {
        Sort = 1,
        Type = JoinType.Inner,
        Target = target,
        Alias = alias,
        On = new() { new JoinCondition { LeftField = leftField, RightField = rightField } }
    };

    private static List<OrderBy> ById() => new() { new OrderBy { Sort = 1, Field = "Id", Direction = Direction.Ascending } };

    private static Summary ByRegion(string? from) => new()
    {
        From = from,
        GroupBy = new GroupBy
        {
            Fields = new() { "Region" },
            AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Sumation, Field = "Amount", Alias = "TotalAmount" } }
        }
    };

    private static Segment Northern(string? from) => new()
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
        Orders = ById()
    };

    private static string[] Decisions(PolicyTrace? trace) =>
        (trace?.Decisions ?? Array.Empty<PolicyDecision>())
            .Select(decision => $"{decision.FieldPath}|{decision.Feature}|{decision.Action}|{decision.Reason}")
            .ToArray();

    private static string[] Events(DwPolicyContext caller) =>
        caller.TakeAuditEvents()
            .Select(audit => $"{audit.EntityType}|{audit.FieldPath}|{audit.Feature}|{audit.Effect}|{audit.ErrorCode}")
            .ToArray();

    /// <summary>
    /// Every public member of an exception, by name, so a member added later is compared without this test
    /// hearing of it. The stack and the method that threw are left out: they say where in the library the
    /// refusal was raised, to nobody but a host that prints stack traces to its callers.
    /// </summary>
    private static string PublicMembers(Exception thrown) =>
        thrown.GetType().FullName + ": " + string.Join("; ", thrown.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name is not (nameof(Exception.StackTrace) or nameof(Exception.TargetSite)))
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => property.Name == nameof(Exception.Data)
                ? $"Data={thrown.Data.Count}"
                : $"{property.Name}={property.GetValue(thrown) ?? "(null)"}"));

    private static readonly JsonSerializerOptions Cyclic = new()
    {
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
    };

    private static string Json(object? value) => JsonSerializer.Serialize(value, Cyclic);

    /// <summary>A result as text: a query as its SQL and rows, anything else as JSON.</summary>
    private static string Shown(object? result) => result is IQueryable query
        ? query.ToQueryString() + "\n" + Json(Rows(query))
        : Json(result);

    private static List<dynamic> Rows(IQueryable query) =>
        System.Linq.Dynamic.Core.DynamicEnumerableExtensions.ToDynamicList(query);

    /// <summary>What a call answered, a refusal included, and what its handle recorded.</summary>
    private static async Task<string> ObserveAsync(Func<Task<object?>> call, Func<PolicyTrace?> trace)
    {
        string result;

        try
        {
            result = Shown(await call());
        }
        catch (LogicException refusal)
        {
            result = PublicMembers(refusal);
        }

        return result + "\n-- " + string.Join("\n-- ", Decisions(trace()));
    }

    // ------------------------------------------------------------- 1. From<T> is a guarded handle

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_source_taken_by_name_and_type_is_a_guarded_handle(DwTier tier)
    {
        PolicySources handle = Sources().ApplyPolicy(Caller("t1"), Options(tier), Attributes());

        PolicyQueryable<Invoice> invoices = handle.From<Invoice>("invoices");

        // The tenant's rows and no other's, each with its own secret masked.
        FilterResult<Invoice> page = await invoices.ToListAsync(new Filter { Orders = ById() });

        Assert.Equal(new[] { 100, 101, 103, 104, 105 }, page.Data.Select(invoice => invoice.Id));
        Assert.All(page.Data, invoice => Assert.Equal("t1", invoice.TenantId));
        Assert.All(page.Data, invoice => Assert.Equal(new string('*', Secrets[invoice.Id].Length), invoice.SecretNote));

        // Composed on, it is still the handle.
        FilterResult<dynamic> composed = handle.From<Invoice>("Invoices")
            .Where(new Condition { Field = "Amount", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = new() { 25 } })
            .ToListDynamic(new Filter { Selects = new() { "Id", "SecretNote" }, Orders = ById() });

        Assert.Equal(new[] { 103, 104, 105 }, composed.Data.Select(row => (int)row.Id));
        Assert.All(composed.Data, row => Assert.Equal(new string('*', Secrets[(int)row.Id].Length), (string)row.SecretNote));

        // Another caller's handle reads that caller's rows.
        FilterResult<Invoice> other = Sources().ApplyPolicy(Caller("t2"), Options(tier), Attributes())
            .From<Invoice>("Invoices")
            .ToList(new Filter());

        Assert.Equal(102, Assert.Single(other.Data).Id);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_source_taken_by_name_and_type_passes_the_gate_first(DwTier tier)
    {
        DwPolicyContext caller = Caller();
        PolicySources handle = Sources().ApplyPolicy(caller, Options(tier, catalogue: true), Attributes());
        bool strict = tier == DwTier.Strict;

        // Closed as a root.
        PolicyException closed = Assert.Throws<PolicyException>(() => handle.From<Lookup>("Lookups"));
        Assert.Equal(PolicyErrorCode.FromSourceDenied, closed.ErrorCode);
        Assert.Equal(strict ? "*" : "Lookups", closed.FieldPath);

        // Outside the catalogue.
        PolicyException unlisted = Assert.Throws<PolicyException>(() => handle.From<Internal>("Internals"));
        Assert.Equal(PolicyErrorCode.FromSourceDenied, unlisted.ErrorCode);
        Assert.Equal(strict ? "*" : "Internals", unlisted.FieldPath);

        // Asked for as another type than the name holds: a base type, an unrelated one. To the caller the
        // source asked for is not there, and the policy of the type asked for is never put on other rows.
        if (strict)
        {
            Assert.Equal("*", Assert.Throws<PolicyException>(() => handle.From<Customer>("Invoices")).FieldPath);
            Assert.Equal("*", Assert.Throws<PolicyException>(() => handle.From<object>("Invoices")).FieldPath);
        }
        else
        {
            Assert.Equal(ErrorCode.FromSourceNotFound("Invoices"),
                Assert.Throws<LogicException>(() => handle.From<Customer>("Invoices")).Message);
            Assert.Equal(ErrorCode.FromSourceNotFound("Invoices"),
                Assert.Throws<LogicException>(() => handle.From<object>("Invoices")).Message);
        }

        // Each refusal is in the audit under the name that was sent.
        Assert.Equal(
            strict
                ? new[] { "Lookups", "Internals", "Invoices", "Invoices" }
                : new[] { "Lookups", "Internals" },
            caller.TakeAuditEvents().Select(audit => audit.FieldPath));

        // What passes the gate carries the record of it.
        Assert.Equal(4, handle.From<Order>("orders").ToList(new Filter()).TotalCount);
    }

    [Fact]
    public void The_guarded_handle_hands_no_source_back_as_a_plain_query()
    {
        MethodInfo[] methods = typeof(PolicySources)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        // A method that takes a name and returns a query would be the bare table under a guarded name. The
        // two queries it does return are built from a whole request, by the typed handle, already guarded.
        Assert.DoesNotContain(methods, method =>
            typeof(IQueryable).IsAssignableFrom(method.ReturnType)
            && method.GetParameters().Any(parameter => parameter.ParameterType == typeof(string)));

        MethodInfo from = Assert.Single(methods, method => method.Name == "From");

        Assert.True(from.IsGenericMethodDefinition);
        Assert.Equal(typeof(PolicyQueryable<>), from.ReturnType.GetGenericTypeDefinition());

        // The one way out is the typed handle's, by the name a reviewer searches for.
        Assert.NotNull(typeof(PolicyQueryable<Order>).GetMethod(nameof(PolicyQueryable<Order>.AsUnguardedQueryable)));
    }

    // ------------------------------------------------------------- 2. The catalogue and the joins

    /// <summary>The six entry points that take joins, each run on the same joined request.</summary>
    private static IEnumerable<(string Name, Func<PolicySources, Task<object?>> Run)> JoinedCalls(string target, string field)
    {
        Filter Rows() => new()
        {
            From = "Orders",
            Joins = new() { Join(target, "x", "CustomerId") },
            Selects = new() { "Id", "x." + field },
            Orders = ById()
        };

        Summary Groups() => new()
        {
            From = "Orders",
            Joins = new() { Join(target, "x", "CustomerId") },
            GroupBy = new GroupBy
            {
                Fields = new() { "x." + field },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Count, Alias = "Cnt" } }
            }
        };

        yield return ("FilterDynamic", handle => Task.FromResult<object?>(handle.FilterDynamic(Rows())));
        yield return ("ToListDynamic", handle => Task.FromResult<object?>(handle.ToListDynamic(Rows())));
        yield return ("ToListAsyncDynamic", async handle => await handle.ToListAsyncDynamic(Rows()));
        yield return ("Summary", handle => Task.FromResult<object?>(handle.Summary(Groups())));
        yield return ("ToList", handle => Task.FromResult<object?>(handle.ToList(Groups())));
        yield return ("ToListAsync", async handle => await handle.ToListAsync(Groups()));
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_join_target_outside_the_catalogue_is_refused_as_one_the_host_never_listed(DwTier tier)
    {
        foreach ((string name, Func<PolicySources, Task<object?>> run) in JoinedCalls("Internals", "Secret"))
        {
            // Without the option the join reads the source: this is what the option closes.
            DwPolicyContext open = Caller();
            PolicySources unrestricted = Sources().ApplyPolicy(open, Options(tier), Attributes());
            Assert.Contains("INT-1", Shown(await run(unrestricted)));

            // With it, a source the host listed and the catalogue leaves out, on a handle that has already
            // answered a request with no join: what it worked out then must not stand for the joined one.
            DwPolicyContext outsideCaller = Caller();
            PolicySources outside = Sources().ApplyPolicy(outsideCaller, Options(tier, catalogue: true), Attributes());
            Assert.Equal(4, outside.ToListDynamic(new Filter { From = "Orders", Selects = new() { "Id" } }).TotalCount);
            LogicException refused = await Assert.ThrowsAnyAsync<LogicException>(() => run(outside));

            // ...and one the host never listed at all.
            DwPolicyContext absentCaller = Caller();
            PolicySources absent = Sources(withInternals: false).ApplyPolicy(absentCaller, Options(tier, catalogue: true), Attributes());
            Assert.Equal(4, absent.ToListDynamic(new Filter { From = "Orders", Selects = new() { "Id" } }).TotalCount);
            LogicException missing = await Assert.ThrowsAnyAsync<LogicException>(() => run(absent));

            // Alike member by member, internal audit path included, with the same trace and the same audit.
            Assert.Equal(PublicMembers(missing), PublicMembers(refused));
            Assert.Equal((missing as PolicyException)?.AuditPath, (refused as PolicyException)?.AuditPath);
            Assert.Equal(Decisions(absent.LastTrace), Decisions(outside.LastTrace));
            Assert.Equal(Events(absentCaller), Events(outsideCaller));

            if (tier == DwTier.Strict)
            {
                PolicyException hidden = Assert.IsType<PolicyException>(refused);

                Assert.True(hidden.ErrorCode == PolicyErrorCode.JoinTargetDenied, name);
                Assert.Equal("*", hidden.FieldPath);
                Assert.Null(hidden.SourceOrigin);
            }
            else
            {
                Assert.True(refused.Message == "JoinTarget[Internals]NotFound", $"{name}: {refused.Message}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task An_exposed_join_target_still_joins_under_the_catalogue(DwTier tier)
    {
        foreach ((string name, Func<PolicySources, Task<object?>> run) in JoinedCalls("customers", "Name"))
        {
            PolicySources handle = Sources().ApplyPolicy(Caller(), Options(tier, catalogue: true), Attributes());

            string shown = Shown(await run(handle));

            Assert.True(shown.Contains("Alice") && shown.Contains("Charlie"), $"{name}: {shown}");

            // The same handle, a second joined request: the exposed sources are worked out again and still right.
            Assert.Contains("Bob", Shown(await run(handle)));
        }

        // A closed root stays reachable as a join target, which RefuseFrom alone never closed.
        PolicySources invoices = Sources().ApplyPolicy(Caller(), Options(tier, catalogue: true), Attributes());

        FilterResult<dynamic> labelled = invoices.ToListDynamic(new Filter
        {
            From = "Invoices",
            Joins = new() { Join("Lookups", "lk", "CustomerId") },
            Selects = new() { "Id", "lk.Label" },
            Orders = ById()
        });

        Assert.Equal(new[] { 100, 101, 103, 104 }, labelled.Data.Select(row => (int)row.Id));
    }

    [Fact]
    public async Task A_dry_run_reads_a_join_target_outside_the_catalogue_and_records_it()
    {
        foreach ((string name, Func<PolicySources, Task<object?>> run) in JoinedCalls("Internals", "Secret"))
        {
            PolicySources handle = Sources().ApplyPolicy(
                Caller(), Options(DwTier.Strict, catalogue: true, dryRun: true), Attributes());

            string shown = Shown(await run(handle));

            Assert.True(shown.Contains("INT-1"), $"{name}: {shown}");
            Assert.Contains(
                "*|Join|Denied|join target 'Internals': DwPolicyOptions.RequireCatalogForFrom",
                Decisions(handle.LastTrace));
        }

        // A target the catalogue exposes records nothing.
        PolicySources exposed = Sources().ApplyPolicy(
            Caller(), Options(DwTier.Strict, catalogue: true, dryRun: true), Attributes());

        exposed.ToListDynamic(new Filter
        {
            From = "Orders", Joins = new() { Join("Customers", "x", "CustomerId") }, Selects = new() { "Id", "x.Name" }
        });

        Assert.DoesNotContain(Decisions(exposed.LastTrace), decision => decision.Contains("RequireCatalogForFrom"));
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void The_simulator_limits_join_targets_to_the_catalogue_as_the_call_does(DwTier tier)
    {
        DwPolicyOptions options = Options(tier, catalogue: true);
        IReadOnlyDictionary<string, IQueryable> sources = Sources();

        Filter Request(string target, string field) => new()
        {
            From = "Orders",
            Joins = new() { Join(target, "x", "CustomerId") },
            Selects = new() { "Id", "x." + field }
        };

        Summary Groups(string target, string field) => new()
        {
            From = "Orders",
            Joins = new() { Join(target, "x", "CustomerId") },
            GroupBy = new GroupBy { Fields = new() { "x." + field } }
        };

        // Exposed: it would run, and it does.
        Assert.True(PolicySimulator.Simulate(Request("Customers", "Name"), Types(sources), Caller(), options, Attributes()).WouldRun);
        Assert.True(PolicySimulator.Simulate(Groups("Customers", "Name"), Types(sources), Caller(), options, Attributes()).WouldRun);

        // Outside the catalogue: the answer the call gives.
        PolicySources handle = sources.ApplyPolicy(Caller(), options, Attributes());
        LogicException enforced = Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(Request("Internals", "Secret")));
        LogicException enforcedGroups = Assert.ThrowsAny<LogicException>(() => handle.ToList(Groups("Internals", "Secret")));

        if (tier == DwTier.Strict)
        {
            PolicySimulation<Filter> simulated = PolicySimulator.Simulate(
                Request("Internals", "Secret"), Types(sources), Caller(), options, Attributes());
            PolicySimulation<Summary> simulatedGroups = PolicySimulator.Simulate(
                Groups("Internals", "Secret"), Types(sources), Caller(), options, Attributes());

            Assert.False(simulated.WouldRun);
            Assert.Equal(PolicyErrorCode.JoinTargetDenied, simulated.Refusal!.ErrorCode);
            Assert.Equal(PublicMembers(enforced), PublicMembers(simulated.Refusal));
            Assert.Equal(PublicMembers(enforcedGroups), PublicMembers(simulatedGroups.Refusal!));
        }
        else
        {
            Assert.Equal(enforced.Message, Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                Request("Internals", "Secret"), Types(sources), Caller(), options, Attributes())).Message);
            Assert.Equal(enforcedGroups.Message, Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                Groups("Internals", "Secret"), Types(sources), Caller(), options, Attributes())).Message);
        }

        // A dry run of the simulation reads it and says so, as a dry run of the call does.
        PolicySimulation<Filter> dry = PolicySimulator.Simulate(
            Request("Internals", "Secret"), Types(sources), Caller(), Options(tier, catalogue: true, dryRun: true), Attributes());

        Assert.True(dry.WouldRun);
        Assert.Contains(
            "*|Join|Denied|join target 'Internals': DwPolicyOptions.RequireCatalogForFrom", Decisions(dry.Trace));
    }

    // ------------------------------------------------------------- 3. Refusals that look alike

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

    /// <summary>
    /// Everything the host lists, and under <c>Wrapped</c> a source the catalogue exposes and no request can
    /// be run on: it states orders as its rows and is no typed query of them.
    /// </summary>
    private IReadOnlyDictionary<string, IQueryable> SourcesWithOneUnusable() =>
        new Dictionary<string, IQueryable>(Sources()) { ["Wrapped"] = new Untyped(_db.Orders.AsNoTracking()) };

    /// <summary>The strict posture with the catalogue required, <c>Wrapped</c> exposed in it as orders.</summary>
    private static DwPolicyOptions StrictWithOneUnusable()
    {
        DwPolicyOptions options = Options(DwTier.Strict, catalogue: true);

        options.Entities.Expose<Order>("Wrapped");

        return options;
    }

    /// <summary>The five ways a source is refused, each through every entry point that can raise it.</summary>
    private static IEnumerable<(string Reason, string Name, Func<PolicySources, Task> Run)> RefusedCalls()
    {
        (string Reason, string Name)[] byName =
        {
            ("unknown", "Nope"),
            ("outside the catalogue", "Internals"),
            ("RefuseFrom", "Lookups"),
            ("not a typed query", "Wrapped")
        };

        foreach ((string reason, string name) in byName)
        {
            yield return (reason, name, handle => Task.FromResult(handle.FilterDynamic(new Filter { From = name })));
            yield return (reason, name, handle => Task.FromResult(handle.ToListDynamic(new Filter { From = name })));
            yield return (reason, name, handle => handle.ToListAsyncDynamic(new Filter { From = name }));
            yield return (reason, name, handle => Task.FromResult(handle.Summary(ByRegion(name))));
            yield return (reason, name, handle => Task.FromResult(handle.ToList(ByRegion(name))));
            yield return (reason, name, handle => handle.ToListAsync(ByRegion(name)));
        }

        yield return ("unknown", "Nope", handle => Task.FromResult(handle.From<Order>("Nope")));
        yield return ("outside the catalogue", "Internals", handle => Task.FromResult(handle.From<Internal>("Internals")));
        yield return ("RefuseFrom", "Lookups", handle => Task.FromResult(handle.From<Lookup>("Lookups")));
        yield return ("another type", "Orders", handle => Task.FromResult(handle.From<Customer>("Orders")));
        yield return ("not a typed query", "Wrapped", handle => Task.FromResult(handle.From<Order>("Wrapped")));
    }

    [Fact]
    public async Task Strict_refusals_of_a_source_are_alike_in_every_public_member()
    {
        List<string> seen = new();

        foreach ((string reason, string name, Func<PolicySources, Task> run) in RefusedCalls())
        {
            DwPolicyContext caller = Caller();
            PolicySources handle = SourcesWithOneUnusable().ApplyPolicy(caller, StrictWithOneUnusable(), Attributes());

            PolicyException refusal = await Assert.ThrowsAsync<PolicyException>(() => run(handle));

            Assert.Equal(PolicyErrorCode.FromSourceDenied, refusal.ErrorCode);
            Assert.Equal("*", refusal.FieldPath);
            Assert.Null(refusal.SourceOrigin);
            Assert.DoesNotContain(name, refusal.Message);
            seen.Add(PublicMembers(refusal));

            // The audit and the trace are the host's, and say which name and why. One event for one refusal.
            DwAuditEvent audit = Assert.Single(caller.TakeAuditEvents());

            Assert.Equal(name, audit.FieldPath);
            Assert.Equal(PolicyErrorCode.FromSourceDenied, audit.ErrorCode);

            string recorded = Assert.Single(Decisions(handle.LastTrace));

            Assert.StartsWith(name + "|None|Denied|", recorded);
            Assert.EndsWith(
                reason switch
                {
                    "outside the catalogue" => "DwPolicyOptions.RequireCatalogForFrom",
                    "RefuseFrom" => "DwEntityAttribute(RefuseFrom = true)",
                    "not a typed query" => "From source is not a typed query of a class",
                    _ => "Unlisted From source"
                },
                recorded);
        }

        Assert.Equal(29, seen.Count);
        Assert.Single(seen.Distinct());
    }

    [Fact]
    public async Task Strict_segment_refusals_of_a_source_are_alike_and_name_the_segment_feature()
    {
        List<string> seen = new();

        foreach (string name in new[] { "Nope", "Internals", "Lookups", "Wrapped" })
        {
            PolicySources handle = SourcesWithOneUnusable().ApplyPolicy(Caller(), StrictWithOneUnusable(), Attributes());

            PolicyException plain = await Assert.ThrowsAsync<PolicyException>(() => handle.ToListAsync(Northern(name)));
            PolicyException token = await Assert.ThrowsAsync<PolicyException>(
                () => handle.ToListAsync(Northern(name), CancellationToken.None));

            Assert.Equal(PolicyFeature.Segment, plain.Feature);
            seen.Add(PublicMembers(plain));
            seen.Add(PublicMembers(token));
        }

        Assert.Equal(8, seen.Count);
        Assert.Single(seen.Distinct());
    }

    [Fact]
    public void Outside_the_strict_tier_a_refusal_names_the_source_and_what_refused_it()
    {
        PolicySources handle = Sources().ApplyPolicy(Caller(), Options(DwTier.Convenience, catalogue: true), Attributes());

        PolicyException closed = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "lookups" }));
        Assert.Equal("lookups", closed.FieldPath);
        Assert.Equal("DwEntityAttribute(RefuseFrom = true)", closed.SourceOrigin);

        PolicyException unlisted = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "Internals" }));
        Assert.Equal("Internals", unlisted.FieldPath);
        Assert.Equal("DwPolicyOptions.RequireCatalogForFrom", unlisted.SourceOrigin);

        Assert.Equal(ErrorCode.FromSourceNotFound("Nope"),
            Assert.Throws<LogicException>(() => handle.ToListDynamic(new Filter { From = "Nope" })).Message);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_simulated_refusal_of_a_source_is_the_one_the_call_raises(DwTier tier)
    {
        DwPolicyOptions options = Options(tier, catalogue: true);
        IReadOnlyDictionary<string, IQueryable> sources = Sources();

        foreach (string name in new[] { "Nope", "Internals", "Lookups" })
        {
            PolicySources handle = sources.ApplyPolicy(Caller(), options, Attributes());

            // Filter, summary and segment, each against the call it simulates.
            (Func<PolicySimulation<object>> Simulate, Func<Task> Enforce)[] pairs =
            {
                (
                    () => Simulation(PolicySimulator.Simulate(new Filter { From = name }, Types(sources), Caller(), options, Attributes())),
                    () => handle.ToListAsyncDynamic(new Filter { From = name })
                ),
                (
                    () => Simulation(PolicySimulator.Simulate(ByRegion(name), Types(sources), Caller(), options, Attributes())),
                    () => handle.ToListAsync(ByRegion(name))
                ),
                (
                    () => Simulation(PolicySimulator.Simulate(Northern(name), Types(sources), Caller(), options, Attributes())),
                    () => handle.ToListAsync(Northern(name))
                )
            };

            for (int i = 0; i < pairs.Length; i++)
            {
                LogicException enforced = await Assert.ThrowsAnyAsync<LogicException>(pairs[i].Enforce);
                string[] recorded = Decisions(handle.LastTrace);

                if (enforced is PolicyException refusal)
                {
                    PolicySimulation<object> simulated = pairs[i].Simulate();

                    Assert.False(simulated.WouldRun);
                    Assert.Null(simulated.Clause);
                    Assert.Equal(PublicMembers(refusal), PublicMembers(simulated.Refusal!));
                    Assert.Equal(refusal.AuditPath, simulated.Refusal!.AuditPath);
                    Assert.Equal(i == 2 ? PolicyFeature.Segment : PolicyFeature.None, simulated.Refusal.Feature);
                    Assert.Equal(recorded, Decisions(simulated.Trace));
                }
                else
                {
                    // A name that matches nothing, where the tier does not hide it, is the same plain error.
                    Assert.Equal("Nope", name);
                    Assert.Equal(enforced.Message, Assert.Throws<LogicException>(() => pairs[i].Simulate()).Message);
                }
            }
        }

        // A simulation records no audit event, refused or not.
        DwPolicyContext simulating = Caller();

        Assert.False(PolicySimulator.Simulate(new Filter { From = "Lookups" }, Types(sources), simulating, options, Attributes()).WouldRun);
        Assert.Empty(simulating.TakeAuditEvents());
    }

    private static PolicySimulation<object> Simulation<TClause>(PolicySimulation<TClause> simulation) where TClause : class =>
        new(simulation.Clause, simulation.Trace, simulation.Refusal);

    [Fact]
    public void The_simulator_applies_the_catalogue_gate()
    {
        Dictionary<string, Type> map = new() { ["Orders"] = typeof(Order), ["Customers"] = typeof(Customer) };

        DwPolicyOptions options = new() { Tier = DwTier.Strict, RequireCatalogForFrom = true };
        options.Entities.Expose<Order>("Orders");
        options.Freeze();

        Assert.True(PolicySimulator.Simulate(new Filter { From = "Orders", Selects = new() { "Id" } }, map, Caller(), options, Attributes()).WouldRun);

        PolicySimulation<Filter> denied = PolicySimulator.Simulate(
            new Filter { From = "Customers", Selects = new() { "Id" } }, map, Caller(), options, Attributes());

        Assert.False(denied.WouldRun);
        Assert.Equal(PolicyErrorCode.FromSourceDenied, denied.Refusal!.ErrorCode);
        Assert.Equal("*", denied.Refusal.FieldPath);
        Assert.Equal(new[] { "Customers|None|Denied|DwPolicyOptions.RequireCatalogForFrom" }, Decisions(denied.Trace));

        PolicySimulation<Filter> unknown = PolicySimulator.Simulate(new Filter { From = "Nope" }, map, Caller(), options, Attributes());

        Assert.False(unknown.WouldRun);
        Assert.Equal(PolicyErrorCode.FromSourceDenied, unknown.Refusal!.ErrorCode);
        Assert.Equal("*", unknown.Refusal.FieldPath);
        Assert.Equal(new[] { "Nope|None|Denied|Unlisted From source" }, Decisions(unknown.Trace));
    }

    // ------------------------------------------------------------- 4. Dry run

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_strict_dry_run_answers_a_name_that_matches_nothing_with_the_plain_error(bool byPosture, bool byCaller)
    {
        DwPolicyContext caller = Caller(dryRun: byCaller);
        DwPolicyOptions options = Options(DwTier.Strict, catalogue: true, dryRun: byPosture);
        PolicySources handle = Sources().ApplyPolicy(caller, options, Attributes());

        // A dry run hides nothing, as for a join target, and there is no source to run the query on.
        Assert.Equal(ErrorCode.FromSourceNotFound("Nope"),
            Assert.Throws<LogicException>(() => handle.ToListDynamic(new Filter { From = "Nope" })).Message);
        Assert.Equal(ErrorCode.FromSourceNotFound("Orders"),
            Assert.Throws<LogicException>(() => handle.From<Customer>("Orders")).Message);
        Assert.Equal(ErrorCode.FromSourceNotFound("Nope"),
            Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                new Filter { From = "Nope" }, Types(Sources()), caller, options, Attributes())).Message);
        Assert.Empty(caller.TakeAuditEvents());

        // What the gate would refuse it records and reads: outside the catalogue, and closed as a root.
        FilterResult<dynamic> unlisted = handle.ToListDynamic(new Filter { From = "Internals", Selects = new() { "Id" } });

        Assert.Equal(3, unlisted.TotalCount);
        Assert.Equal(
            new[] { "Internals|None|Denied|DwPolicyOptions.RequireCatalogForFrom" },
            Decisions(handle.LastTrace).Where(decision => decision.Contains("|Denied|")));

        FilterResult<dynamic> closed = handle.ToListDynamic(new Filter { From = "Lookups", Selects = new() { "Id" } });

        Assert.Equal(2, closed.TotalCount);
        Assert.Equal(
            new[] { "Lookups|None|Denied|DwEntityAttribute(RefuseFrom = true)" },
            Decisions(handle.LastTrace).Where(decision => decision.Contains("|Denied|")));

        // The typed handle carries the gate's record into its own.
        PolicyQueryable<Lookup> lookups = handle.From<Lookup>("Lookups");

        lookups.ToList(new Filter());

        Assert.Contains("Lookups|None|Denied|DwEntityAttribute(RefuseFrom = true)", Decisions(lookups.LastTrace));
    }

    [Fact]
    public void A_caller_switched_to_dry_run_reads_what_the_same_handle_refused_before()
    {
        DwPolicyContext caller = Caller();
        PolicySources handle = Sources().ApplyPolicy(caller, Options(DwTier.Strict, catalogue: true), Attributes());

        Filter Joined() => new()
        {
            From = "Orders",
            Joins = new() { Join("Internals", "x", "CustomerId") },
            Selects = new() { "Id", "x.Secret" }
        };

        // Enforced, the join target is outside the catalogue. The handle has now worked out what is exposed.
        Assert.Equal(PolicyErrorCode.JoinTargetDenied, Assert.Throws<PolicyException>(() => handle.ToListDynamic(Joined())).ErrorCode);

        // A canary caller is one switch on the context, and what was worked out for enforcement must not
        // stand for the dry run: it reads every source and records the one the catalogue leaves out.
        caller.DryRun = true;

        Assert.Contains("INT-1", Json(handle.ToListDynamic(Joined()).Data));
        Assert.Contains(
            "*|Join|Denied|join target 'Internals': DwPolicyOptions.RequireCatalogForFrom", Decisions(handle.LastTrace));

        // And back.
        caller.DryRun = false;

        Assert.Equal(PolicyErrorCode.JoinTargetDenied, Assert.Throws<PolicyException>(() => handle.ToListDynamic(Joined())).ErrorCode);
    }

    // ------------------------------------------------------------- 5. The catalogue, defaults and fallbacks

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_catalogue_name_exposed_for_another_type_is_refused(DwTier tier)
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["sales"] = _db.Customers.AsNoTracking()
        };

        DwPolicyOptions options = new() { Tier = tier, RequireCatalogForFrom = true };
        options.Entities.Expose<Order>("sales");
        options.Freeze();

        PolicySources handle = sources.ApplyPolicy(Caller(), options, Attributes());

        // The catalogue exposes orders under the name; what the host put there is customers.
        PolicyException refusal = Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "sales" }));

        Assert.Equal(PolicyErrorCode.FromSourceDenied, refusal.ErrorCode);
        Assert.Equal(PolicyErrorCode.FromSourceDenied,
            Assert.Throws<PolicyException>(() => handle.From<Customer>("sales")).ErrorCode);

        // The same for a join target: a name the catalogue exposes, holding rows of another type, is not
        // among the sources a join may name.
        IReadOnlyDictionary<string, IQueryable> mixed = new Dictionary<string, IQueryable>
        {
            ["Orders"] = _db.Orders.AsNoTracking(),
            ["Lookups"] = _db.Internals.AsNoTracking()
        };

        Filter joined = new()
        {
            From = "Orders",
            Joins = new() { Join("Lookups", "x", "CustomerId") },
            Selects = new() { "Id", "x.Secret" }
        };

        Assert.Contains("INT-1", Json(mixed.ApplyPolicy(Caller(), Options(tier), Attributes()).ToListDynamic(joined).Data));

        LogicException closed = Assert.ThrowsAny<LogicException>(
            () => mixed.ApplyPolicy(Caller(), Options(tier, catalogue: true), Attributes()).ToListDynamic(joined));

        Assert.Equal(
            tier == DwTier.Strict ? "JoinTargetDenied: field '*', feature 'Join', tier 'Strict'." : "JoinTarget[Lookups]NotFound",
            closed.Message);
    }

    [Fact]
    public void The_catalogue_name_is_matched_whatever_its_casing()
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["sales"] = _db.Orders.AsNoTracking()
        };

        DwPolicyOptions options = new() { Tier = DwTier.Strict, RequireCatalogForFrom = true };
        options.Entities.Expose<Order>("Sales");
        options.Freeze();

        PolicySources handle = sources.ApplyPolicy(Caller(), options, Attributes());

        Assert.Equal(4, handle.ToListDynamic(new Filter { From = " SALES ", Selects = new() { "Id" } }).TotalCount);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_sole_source_and_a_default_source_pass_the_gate_like_a_name_that_was_sent(DwTier tier)
    {
        // The sole source of a one-entry dictionary, closed as a root.
        IReadOnlyDictionary<string, IQueryable> single = new Dictionary<string, IQueryable>
        {
            ["Lookups"] = _db.Lookups.AsNoTracking()
        };

        PolicySources sole = single.ApplyPolicy(Caller(), Options(tier), Attributes());

        Assert.Equal(PolicyErrorCode.FromSourceDenied,
            Assert.Throws<PolicyException>(() => sole.ToListDynamic(new Filter())).ErrorCode);
        Assert.Equal(PolicyErrorCode.FromSourceDenied,
            Assert.Throws<PolicyException>(() => sole.From<Lookup>()).ErrorCode);

        // A default that names a closed source.
        DwPolicyOptions closedDefault = Options(tier);
        closedDefault.DefaultFrom = "Lookups";

        Assert.Equal(PolicyErrorCode.FromSourceDenied,
            Assert.Throws<PolicyException>(
                () => Sources().ApplyPolicy(Caller(), closedDefault, Attributes()).ToListDynamic(new Filter())).ErrorCode);

        // A default outside the catalogue.
        DwPolicyOptions unlistedDefault = Options(tier, catalogue: true);
        unlistedDefault.DefaultFrom = "Internals";

        PolicyException unlisted = Assert.Throws<PolicyException>(
            () => Sources().ApplyPolicy(Caller(), unlistedDefault, Attributes()).ToListDynamic(new Filter()));

        Assert.Equal(PolicyErrorCode.FromSourceDenied, unlisted.ErrorCode);
        Assert.Equal(tier == DwTier.Strict ? "*" : "Internals", unlisted.FieldPath);

        // A default that is good is read.
        DwPolicyOptions sound = Options(tier, catalogue: true);
        sound.DefaultFrom = "orders";

        Assert.Equal(4, Sources().ApplyPolicy(Caller(), sound, Attributes()).ToListDynamic(new Filter { Selects = new() { "Id" } }).TotalCount);
    }

    [Fact]
    public void A_source_the_host_left_null_is_one_it_never_listed()
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Nothing"] = null!,
            ["Orders"] = _db.Orders.AsNoTracking()
        };

        PolicySources convenience = sources.ApplyPolicy(Caller(), Options(DwTier.Convenience), Attributes());

        Assert.Equal(ErrorCode.FromSourceNotFound("Nothing"),
            Assert.Throws<LogicException>(() => convenience.ToListDynamic(new Filter { From = "Nothing" })).Message);

        PolicySources strict = sources.ApplyPolicy(Caller(), Options(DwTier.Strict), Attributes());
        PolicyException hidden = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = "Nothing" }));
        PolicyException unknown = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = "Nope" }));

        Assert.Equal("*", hidden.FieldPath);
        Assert.Equal(PublicMembers(unknown), PublicMembers(hidden));

        // Under the catalogue a null entry is no join target either, and does not stop the request.
        DwPolicyOptions catalogued = Options(DwTier.Strict, catalogue: true);

        Assert.Equal(4, sources.ApplyPolicy(Caller(), catalogued, Attributes()).ToListDynamic(new Filter
        {
            From = "Orders", Joins = new() { Join("Orders", "o", "Id") }, Selects = new() { "Id", "o.Status" }
        }).TotalCount);
    }

    // ------------------------------------------------------------- 6. The startup check

    [Fact]
    public void The_model_check_reports_a_default_source_no_request_could_be_answered_from()
    {
        // Outside the catalogue while the catalogue is required.
        DwPolicyOptions unlisted = Options(DwTier.Strict, catalogue: true);
        unlisted.DefaultFrom = "Internals";

        PolicyModelReport first = PolicyModelValidator.Inspect(Array.Empty<Type>(), unlisted);

        string notExposed = Assert.Single(first.Errors);
        Assert.Contains("'Internals'", notExposed);
        Assert.Contains("RequireCatalogForFrom", notExposed);
        Assert.Empty(first.Warnings);
        Assert.Throws<InvalidOperationException>(() => DwPolicy.ValidateModel(unlisted));

        // Naming a type closed as a root, with or without the catalogue required.
        foreach (bool required in new[] { true, false })
        {
            DwPolicyOptions closed = Options(DwTier.Convenience, catalogue: true);
            closed.RequireCatalogForFrom = required;
            closed.DefaultFrom = "lookups";

            PolicyModelReport second = PolicyModelValidator.Inspect(Array.Empty<Type>(), closed);

            string refused = Assert.Single(second.Errors);
            Assert.Contains("'lookups'", refused);
            Assert.Contains("RefuseFrom", refused);
            Assert.Empty(second.Warnings);
        }

        // Never read, because From is required: nothing fails, so a warning.
        DwPolicyOptions unread = Options(DwTier.Strict, catalogue: true);
        unread.DefaultFrom = "Orders";
        unread.RequireFrom = true;

        PolicyModelReport third = PolicyModelValidator.Inspect(Array.Empty<Type>(), unread);

        Assert.Empty(third.Errors);
        string neverRead = Assert.Single(third.Warnings);
        Assert.Contains("'Orders'", neverRead);
        Assert.Contains("RequireFrom", neverRead);
    }

    [Fact]
    public void The_model_check_says_nothing_of_a_sound_default_source()
    {
        DwPolicyOptions sound = Options(DwTier.Strict, catalogue: true);
        sound.DefaultFrom = "Orders";

        DwPolicyOptions uncatalogued = Options(DwTier.Strict);
        uncatalogued.DefaultFrom = "Internals";

        DwPolicyOptions required = Options(DwTier.Strict, catalogue: true);
        required.RequireFrom = true;

        foreach (DwPolicyOptions? options in new[] { sound, uncatalogued, required, Options(DwTier.Convenience), null })
        {
            PolicyModelReport report = PolicyModelValidator.Inspect(Array.Empty<Type>(), options);

            Assert.Empty(report.Errors);
            Assert.Empty(report.Warnings);
        }

        Assert.True(DwPolicy.ValidateModel(sound).IsValid);
    }

    // ------------------------------------------------------------- 7. Each method is the typed guarded call

    /// <summary>
    /// A request by name on the guarded dictionary beside the same request on the typed handle a host would
    /// have opened itself: the answer and the record must be the same.
    /// </summary>
    private async Task AlikeAsync<TRoot>(
        DwTier tier,
        string name,
        IQueryable<TRoot> root,
        Func<PolicySources, Task<object?>> byName,
        Func<PolicyQueryable<TRoot>, Task<object?>> typed)
        where TRoot : class
    {
        PolicySources sources = Sources().ApplyPolicy(Caller(), Options(tier), Attributes());
        PolicyQueryable<TRoot> handle = root.ApplyPolicy(Caller(), Options(tier), Attributes());

        string expected = await ObserveAsync(() => typed(handle), () => handle.LastTrace);
        string actual = await ObserveAsync(() => byName(sources), () => sources.LastTrace);

        Assert.True(expected == actual, $"{name} ({tier})\n--- typed ---\n{expected}\n--- by name ---\n{actual}");
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task Every_method_of_the_guarded_dictionary_is_the_typed_guarded_call(DwTier tier)
    {
        IReadOnlyDictionary<string, IQueryable> joinSources = Sources();
        IQueryable<Invoice> invoices = _db.Invoices.AsNoTracking();
        IQueryable<Order> orders = _db.Orders.AsNoTracking();

        Filter Masked(string? from) => new()
        {
            From = from,
            Selects = new() { "Id", "SecretNote", "Amount" },
            Orders = ById(),
            Page = new PageBy { PageNumber = 1, PageSize = 3 }
        };

        Filter Joined(string? from) => new()
        {
            From = from,
            Joins = new() { Join("Customers", "c", "CustomerId") },
            Selects = new() { "Id", "c.Name" },
            Orders = ById()
        };

        Summary JoinedGroups(string? from) => new()
        {
            From = from,
            Joins = new() { Join("Customers", "c", "CustomerId") },
            GroupBy = new GroupBy
            {
                Fields = new() { "c.Name" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Sumation, Field = "Quantity", Alias = "Units" } }
            }
        };

        Summary Groups(string? from) => new()
        {
            From = from,
            GroupBy = new GroupBy
            {
                Fields = new() { "Status" },
                AggregateBy = new() { new AggregateBy { Aggregator = Aggregator.Sumation, Field = "Quantity", Alias = "Units" } }
            }
        };

        Segment Paid(string? from) => new()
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
                        Conditions = new() { new Condition { Field = "Status", Operator = Operator.Equal, DataType = DataType.Text, Values = new() { "Paid" } } }
                    }
                }
            },
            Orders = ById()
        };

        // Filter: a scoped and masked root, and a joined one.
        await AlikeAsync(tier, "ToListDynamic", invoices,
            s => Task.FromResult<object?>(s.ToListDynamic(Masked("invoices"))),
            h => Task.FromResult<object?>(h.ToListDynamic(Masked(null))));
        await AlikeAsync(tier, "ToListAsyncDynamic", invoices,
            async s => await s.ToListAsyncDynamic(Masked("invoices")),
            async h => await h.ToListAsyncDynamic(Masked(null)));
        await AlikeAsync(tier, "ToListAsyncDynamic token", invoices,
            async s => await s.ToListAsyncDynamic(Masked("invoices"), CancellationToken.None),
            async h => await h.ToListAsyncDynamic(Masked(null), CancellationToken.None));
        await AlikeAsync(tier, "ToListAsyncDynamic sql token", invoices,
            async s => await s.ToListAsyncDynamic(Masked("invoices"), false, CancellationToken.None),
            async h => await h.ToListAsyncDynamic(Masked(null), false, CancellationToken.None));
        await AlikeAsync(tier, "ToListDynamic joined", orders,
            s => Task.FromResult<object?>(s.ToListDynamic(Joined("orders"))),
            h => Task.FromResult<object?>(h.ToListDynamic(Joined(null), joinSources)));
        await AlikeAsync(tier, "ToListAsyncDynamic joined", orders,
            async s => await s.ToListAsyncDynamic(Joined("orders"), false, CancellationToken.None),
            async h => await h.ToListAsyncDynamic(Joined(null), joinSources, false, CancellationToken.None));

        // The composable two: a query where the type has no transform, the typed handle's refusal where it has.
        await AlikeAsync(tier, "FilterDynamic", orders,
            s => Task.FromResult<object?>(s.FilterDynamic(new Filter { From = "orders", Selects = new() { "Id", "Status" }, Orders = ById() })),
            h => Task.FromResult<object?>(h.FilterDynamic(new Filter { Selects = new() { "Id", "Status" }, Orders = ById() })));
        await AlikeAsync(tier, "FilterDynamic joined", orders,
            s => Task.FromResult<object?>(s.FilterDynamic(Joined("orders"))),
            h => Task.FromResult<object?>(h.FilterDynamic(Joined(null), joinSources)));
        await AlikeAsync(tier, "FilterDynamic masked", invoices,
            s => Task.FromResult<object?>(s.FilterDynamic(Masked("invoices"))),
            h => Task.FromResult<object?>(h.FilterDynamic(Masked(null))));
        await AlikeAsync(tier, "Summary", orders,
            s => Task.FromResult<object?>(s.Summary(Groups("orders"))),
            h => Task.FromResult<object?>(h.Summary(Groups(null))));
        await AlikeAsync(tier, "Summary joined", orders,
            s => Task.FromResult<object?>(s.Summary(JoinedGroups("orders"))),
            h => Task.FromResult<object?>(h.Summary(JoinedGroups(null), joinSources)));
        await AlikeAsync(tier, "Summary masked", invoices,
            s => Task.FromResult<object?>(s.Summary(ByRegion("invoices"))),
            h => Task.FromResult<object?>(h.Summary(ByRegion(null))));

        // Summary, materialized.
        await AlikeAsync(tier, "ToList", invoices,
            s => Task.FromResult<object?>(s.ToList(ByRegion("invoices"))),
            h => Task.FromResult<object?>(h.ToList(ByRegion(null))));
        await AlikeAsync(tier, "ToListAsync", invoices,
            async s => await s.ToListAsync(ByRegion("invoices")),
            async h => await h.ToListAsync(ByRegion(null)));
        await AlikeAsync(tier, "ToListAsync token", invoices,
            async s => await s.ToListAsync(ByRegion("invoices"), CancellationToken.None),
            async h => await h.ToListAsync(ByRegion(null), CancellationToken.None));
        await AlikeAsync(tier, "ToListAsync sql token", invoices,
            async s => await s.ToListAsync(ByRegion("invoices"), false, CancellationToken.None),
            async h => await h.ToListAsync(ByRegion(null), false, CancellationToken.None));
        await AlikeAsync(tier, "ToList joined", orders,
            s => Task.FromResult<object?>(s.ToList(JoinedGroups("orders"))),
            h => Task.FromResult<object?>(h.ToList(JoinedGroups(null), joinSources)));
        await AlikeAsync(tier, "ToListAsync joined", orders,
            async s => await s.ToListAsync(JoinedGroups("orders"), false, CancellationToken.None),
            async h => await h.ToListAsync(JoinedGroups(null), joinSources, false, CancellationToken.None));

        // Segment.
        await AlikeAsync(tier, "ToListAsync segment", invoices,
            async s => await s.ToListAsync(Northern("invoices")),
            async h => await h.ToListAsync(Northern(null)));
        await AlikeAsync(tier, "ToListAsync segment token", orders,
            async s => await s.ToListAsync(Paid("orders"), CancellationToken.None),
            async h => await h.ToListAsync(Paid(null), CancellationToken.None));
    }

    [Fact]
    public async Task The_guarded_dictionary_scopes_masks_and_pages_what_From_names()
    {
        // The values themselves, so the comparison above is not two wrong answers agreeing.
        PolicySources handle = Sources().ApplyPolicy(Caller("t1"), Options(DwTier.Convenience), Attributes());

        FilterResult<dynamic> page = await handle.ToListAsyncDynamic(
            new Filter
            {
                From = "INVOICES",
                Selects = new() { "Id", "SecretNote" },
                Orders = ById(),
                Page = new PageBy { PageNumber = 1, PageSize = 2 }
            },
            getQueryString: false,
            CancellationToken.None);

        Assert.Equal((5, 3), (page.TotalCount, page.PageCount));
        Assert.Equal(new[] { 100, 101 }, page.Data.Select(row => (int)row.Id));
        Assert.Equal(new[] { "**", "***" }, page.Data.Select(row => (string)row.SecretNote));
        Assert.Contains(handle.LastTrace!.Decisions, decision => decision.FieldPath == "TenantId");

        // A joined request keeps the root scoped.
        FilterResult<dynamic> joined = await handle.ToListAsyncDynamic(
            new Filter
            {
                From = "invoices",
                Joins = new() { Join("customers", "c", "CustomerId") },
                Selects = new() { "Id", "c.Name" },
                Orders = ById()
            },
            CancellationToken.None);

        Assert.Equal(new[] { 100, 101, 103, 104, 105 }, joined.Data.Select(row => (int)row.Id));
        Assert.Equal("Alice", (string)joined.Data[0].c.Name);

        // A summary groups the caller's rows only.
        SummaryResult groups = await handle.ToListAsync(ByRegion("invoices"), getQueryString: false, CancellationToken.None);

        Assert.Equal(180d, (double)Assert.Single(groups.Data).TotalAmount);
        Assert.Equal(180d, (double)Assert.Single(handle.ToList(ByRegion("invoices")).Data).TotalAmount);

        // A type with a transform cannot leave as an unmaterialized query: the mask runs on rows.
        Assert.Equal(PolicyErrorCode.TransformRequiresMaterialization,
            Assert.Throws<PolicyException>(() => handle.FilterDynamic(new Filter { From = "Invoices", Selects = new() { "Id" } })).ErrorCode);
        Assert.Equal(PolicyErrorCode.TransformRequiresMaterialization,
            Assert.Throws<PolicyException>(() => handle.Summary(ByRegion("Invoices"))).ErrorCode);

        // One without a transform can.
        Assert.Equal(4, Rows(handle.FilterDynamic(new Filter { From = "Orders", Selects = new() { "Id" } })).Count);
        Assert.Equal(2, Rows(handle.Summary(new Summary { From = "Orders", GroupBy = new GroupBy { Fields = new() { "Status" } } })).Count);

        // Another tenant, another answer.
        PolicySources other = Sources().ApplyPolicy(Caller("t2"), Options(DwTier.Convenience), Attributes());

        Assert.Equal(102, (int)Assert.Single((await other.ToListAsyncDynamic(new Filter { From = "invoices", Selects = new() { "Id" } })).Data).Id);
    }

    // ------------------------------------------------------------- 8. An unguarded call has no posture

    [Fact]
    public async Task An_unguarded_call_reads_nothing_of_the_configured_posture()
    {
        // The posture this assembly configures requires From, which a guarded call obeys...
        PolicyBootstrap.Ensure();

        Assert.True(DwPolicy.Options.RequireFrom);

        IReadOnlyDictionary<string, IQueryable> single = new Dictionary<string, IQueryable>
        {
            ["Orders"] = _db.Orders.AsNoTracking()
        };

        DwPolicyContext prepared = await DwPolicy.PrepareAsync(new DwPolicyContext());

        Assert.Equal(ErrorCode.InvalidFrom,
            Assert.Throws<LogicException>(() => single.ApplyPolicy(prepared).ToListDynamic(new Filter())).Message);

        // ...and an unguarded call never reads: with no From it runs on the sole source.
        Assert.Equal(4, single.ToListDynamic(new Filter { Selects = new() { "Id" } }).TotalCount);
        Assert.Equal(4, Rows(single.FilterDynamic(new Filter { Selects = new() { "Id" } })).Count);
        Assert.Equal(4, single.From<Order>().Count());
        Assert.Equal(2, single.ToList(new Summary { GroupBy = new GroupBy { Fields = new() { "Status" } } }).TotalCount);
    }

    // ------------------------------------------------------------- 9. A handle follows the host's dictionary

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_key_the_host_removes_is_gone_from_the_joins_of_the_next_request_on_the_same_handle(DwTier tier)
    {
        foreach ((string name, Func<PolicySources, Task<object?>> run) in JoinedCalls("Customers", "Name"))
        {
            Dictionary<string, IQueryable> sources = new(Sources());
            PolicySources handle = sources.ApplyPolicy(Caller(), Options(tier, catalogue: true), Attributes());

            // Listed and exposed: the join reads it, and the handle has now answered a joined request.
            Assert.True(Shown(await run(handle)).Contains("Alice"), name);

            // The host takes the key out. As a root it is gone at once...
            sources.Remove("Customers");

            LogicException root = Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(new Filter { From = "Customers" }));

            // ...and as a join target of the same handle it is gone with it: nothing worked out for the
            // first request stands for the second.
            LogicException joined = await Assert.ThrowsAnyAsync<LogicException>(() => run(handle));

            if (tier == DwTier.Strict)
            {
                Assert.Equal(PolicyErrorCode.FromSourceDenied, Assert.IsType<PolicyException>(root).ErrorCode);

                PolicyException hidden = Assert.IsType<PolicyException>(joined);

                Assert.True(hidden.ErrorCode == PolicyErrorCode.JoinTargetDenied, name);
                Assert.Equal("*", hidden.FieldPath);
            }
            else
            {
                Assert.Equal(ErrorCode.FromSourceNotFound("Customers"), root.Message);
                Assert.True(joined.Message == "JoinTarget[Customers]NotFound", $"{name}: {joined.Message}");
            }

            // A key the host puts back is read by the next request, for the same reason.
            sources["Customers"] = _db.Customers.AsNoTracking();

            Assert.True(Shown(await run(handle)).Contains("Charlie"), name);
        }
    }

    // ------------------------------------------------------------- 10. A listed source no request can run on

    [Fact]
    public async Task Without_the_catalogue_a_listed_source_no_request_can_run_on_is_refused_as_one_never_listed()
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>(Sources())
        {
            ["Numbers"] = new[] { 1, 2 }.AsQueryable(),
            ["Words"] = new[] { "a", "b" }.AsQueryable(),
            ["Boxed"] = _db.Orders.AsNoTracking().Cast<object>(),
            ["Wrapped"] = new Untyped(_db.Orders.AsNoTracking())
        };

        (string Name, Type Rows)[] unusable =
        {
            ("Numbers", typeof(int)), ("Words", typeof(string)), ("Boxed", typeof(object)), ("Wrapped", typeof(Order))
        };

        (string Entry, Func<PolicySources, string, Task> Run)[] entries =
        {
            ("FilterDynamic", (handle, name) => Task.FromResult(handle.FilterDynamic(new Filter { From = name }))),
            ("ToListDynamic", (handle, name) => Task.FromResult(handle.ToListDynamic(new Filter { From = name }))),
            ("ToListAsyncDynamic", (handle, name) => handle.ToListAsyncDynamic(new Filter { From = name })),
            ("Summary", (handle, name) => Task.FromResult(handle.Summary(ByRegion(name)))),
            ("ToList", (handle, name) => Task.FromResult(handle.ToList(ByRegion(name)))),
            ("ToListAsync", (handle, name) => handle.ToListAsync(ByRegion(name))),
            ("Segment", (handle, name) => handle.ToListAsync(Northern(name)))
        };

        foreach ((string entry, Func<PolicySources, string, Task> run) in entries)
        {
            // What a caller is told of a name the host never listed.
            PolicySources never = sources.ApplyPolicy(Caller(), Options(DwTier.Strict), Attributes());
            string unknown = PublicMembers(await Assert.ThrowsAsync<PolicyException>(() => run(never, "Nope")));

            foreach ((string name, Type rows) in unusable)
            {
                DwPolicyContext caller = Caller();
                PolicySources strict = sources.ApplyPolicy(caller, Options(DwTier.Strict), Attributes());

                // An answer of its own would say the name is listed, which is what the tier hides.
                PolicyException hidden = await Assert.ThrowsAsync<PolicyException>(() => run(strict, name));

                Assert.True(unknown == PublicMembers(hidden), $"{entry} {name}: {PublicMembers(hidden)}");
                Assert.Equal(PolicyErrorCode.FromSourceDenied, hidden.ErrorCode);
                Assert.Equal("*", hidden.FieldPath);
                Assert.Null(hidden.SourceOrigin);

                // The trace and the audit are the host's, and say which name, what it holds and why.
                string feature = entry == "Segment" ? "Segment" : "None";

                Assert.Equal(
                    new[] { $"{name}|{feature}|Denied|From source is not a typed query of a class" },
                    Decisions(strict.LastTrace));

                DwAuditEvent audit = Assert.Single(caller.TakeAuditEvents());

                Assert.Equal((name, rows.FullName), (audit.FieldPath, audit.EntityType));

                // Where the tier hides nothing, and in a dry run, the plain error.
                PolicySources open = sources.ApplyPolicy(Caller(), Options(DwTier.Convenience), Attributes());
                PolicySources dry = sources.ApplyPolicy(Caller(), Options(DwTier.Strict, dryRun: true), Attributes());

                Assert.Equal(ErrorCode.FromSourceMustBeClassType(name),
                    (await Assert.ThrowsAsync<LogicException>(() => run(open, name))).Message);
                Assert.Equal(ErrorCode.FromSourceMustBeClassType(name),
                    (await Assert.ThrowsAsync<LogicException>(() => run(dry, name))).Message);
            }
        }

        // Asked for by its row type, the wrapper is still no query of that type.
        PolicySources typed = sources.ApplyPolicy(Caller(), Options(DwTier.Strict), Attributes());

        Assert.Equal(
            PublicMembers(Assert.Throws<PolicyException>(() => typed.From<Order>("Nope"))),
            PublicMembers(Assert.Throws<PolicyException>(() => typed.From<Order>("Wrapped"))));
        Assert.Equal(ErrorCode.FromSourceMustBeClassType("Wrapped"),
            Assert.Throws<LogicException>(
                () => sources.ApplyPolicy(Caller(), Options(DwTier.Convenience), Attributes()).From<Order>("Wrapped")).Message);

        // A simulation is handed types, and answers for each as the call does.
        Dictionary<string, Type> map = new()
        {
            ["Orders"] = typeof(Order), ["Numbers"] = typeof(int), ["Words"] = typeof(string), ["Boxed"] = typeof(object)
        };

        foreach (string name in new[] { "Numbers", "Words", "Boxed" })
        {
            PolicySources strict = sources.ApplyPolicy(Caller(), Options(DwTier.Strict), Attributes());
            PolicyException enforced = Assert.Throws<PolicyException>(() => strict.ToListDynamic(new Filter { From = name }));
            PolicySimulation<Filter> simulated = PolicySimulator.Simulate(
                new Filter { From = name }, map, Caller(), Options(DwTier.Strict), Attributes());

            Assert.False(simulated.WouldRun);
            Assert.Equal(PublicMembers(enforced), PublicMembers(simulated.Refusal!));
            Assert.Equal(Decisions(strict.LastTrace), Decisions(simulated.Trace));

            Assert.Equal(ErrorCode.FromSourceMustBeClassType(name),
                Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                    new Filter { From = name }, map, Caller(), Options(DwTier.Convenience), Attributes())).Message);
        }
    }

    [Fact]
    public void The_audit_of_a_hidden_refusal_names_the_type_the_source_holds()
    {
        DwPolicyContext caller = Caller();
        PolicySources handle = Sources().ApplyPolicy(caller, Options(DwTier.Strict), Attributes());

        // Asked for as customers, the source holds orders. The caller is told nothing; the audit is told
        // the type that is there, which is what whoever reads it needs to find the probe.
        Assert.Equal("*", Assert.Throws<PolicyException>(() => handle.From<Customer>("Orders")).FieldPath);

        DwAuditEvent wrongType = Assert.Single(caller.TakeAuditEvents());

        Assert.Equal(typeof(Order).FullName, wrongType.EntityType);
        Assert.Equal("Orders", wrongType.FieldPath);
        Assert.Equal(PolicyErrorCode.FromSourceDenied, wrongType.ErrorCode);

        // A name that matches nothing has no type to name.
        Assert.Throws<PolicyException>(() => handle.ToListDynamic(new Filter { From = "Nope" }));

        Assert.Equal(typeof(object).FullName, Assert.Single(caller.TakeAuditEvents()).EntityType);
    }

    // ------------------------------------------------------------- 11. RefuseFrom and inheritance

    /// <summary>Closed as a root, and open to inheritance.</summary>
    [DwEntity(RefuseFrom = true)]
    private class ClosedBase
    {
        public int Id { get; set; }
    }

    /// <summary>Declares nothing of its own, so it is closed as its base is.</summary>
    private sealed class InheritsClosed : ClosedBase
    {
    }

    /// <summary>Declares a <c>[DwEntity]</c> of its own without <c>RefuseFrom</c>, which stands in place of the base's.</summary>
    [DwEntity]
    private sealed class Reopened : ClosedBase
    {
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void RefuseFrom_is_inherited_until_a_derived_type_declares_its_own(DwTier tier)
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Base"] = new List<ClosedBase> { new() { Id = 1 } }.AsQueryable(),
            ["Inherited"] = new List<InheritsClosed> { new() { Id = 1 }, new() { Id = 2 } }.AsQueryable(),
            ["Reopened"] = new List<Reopened> { new() { Id = 1 }, new() { Id = 2 }, new() { Id = 3 } }.AsQueryable()
        };

        Dictionary<string, Type> map = Types(sources);
        PolicySources handle = sources.ApplyPolicy(Caller(), Options(tier), Attributes());

        // The type that declares it, and one that inherits the declaration and writes none of its own.
        foreach (string closed in new[] { "Base", "Inherited" })
        {
            PolicyException refusal = Assert.Throws<PolicyException>(
                () => handle.ToListDynamic(new Filter { From = closed, Selects = new() { "Id" } }));

            Assert.Equal(PolicyErrorCode.FromSourceDenied, refusal.ErrorCode);
            Assert.Equal(new[] { closed + "|None|Denied|DwEntityAttribute(RefuseFrom = true)" }, Decisions(handle.LastTrace));

            PolicySimulation<Filter> simulated = PolicySimulator.Simulate(
                new Filter { From = closed, Selects = new() { "Id" } }, map, Caller(), Options(tier), Attributes());

            Assert.False(simulated.WouldRun);
            Assert.Equal(PublicMembers(refusal), PublicMembers(simulated.Refusal!));
        }

        Assert.Equal(PolicyErrorCode.FromSourceDenied,
            Assert.Throws<PolicyException>(() => handle.From<InheritsClosed>("Inherited")).ErrorCode);

        // A derived type's own [DwEntity] is the one read, and it does not say RefuseFrom.
        Assert.Equal(3, handle.ToListDynamic(new Filter { From = "Reopened", Selects = new() { "Id" } }).TotalCount);
        Assert.Equal(3, handle.From<Reopened>("Reopened").ToList(new Filter()).TotalCount);
        Assert.True(PolicySimulator.Simulate(
            new Filter { From = "Reopened", Selects = new() { "Id" } }, map, Caller(), Options(tier), Attributes()).WouldRun);
    }

    // ------------------------------------------------------------- 12. Join targets reached by name

    [Fact]
    public void A_dry_run_records_a_join_target_the_catalogue_exposes_as_another_type()
    {
        // The catalogue exposes lookups under the name; what the host put there is the internal table.
        IReadOnlyDictionary<string, IQueryable> mixed = new Dictionary<string, IQueryable>
        {
            ["Orders"] = _db.Orders.AsNoTracking(),
            ["Lookups"] = _db.Internals.AsNoTracking()
        };

        Filter Joined() => new()
        {
            From = "Orders",
            Joins = new() { Join("Lookups", "x", "CustomerId") },
            Selects = new() { "Id", "x.Secret" }
        };

        DwPolicyOptions dry = Options(DwTier.Strict, catalogue: true, dryRun: true);
        PolicySources handle = mixed.ApplyPolicy(Caller(), dry, Attributes());

        // Enforced, the join is refused. A dry run reads it and says what enforcement would have done.
        Assert.Contains("INT-1", Json(handle.ToListDynamic(Joined()).Data));
        Assert.Contains(
            "*|Join|Denied|join target 'Lookups': DwPolicyOptions.RequireCatalogForFrom", Decisions(handle.LastTrace));

        PolicySimulation<Filter> simulated = PolicySimulator.Simulate(Joined(), Types(mixed), Caller(), dry, Attributes());

        Assert.True(simulated.WouldRun);
        Assert.Contains(
            "*|Join|Denied|join target 'Lookups': DwPolicyOptions.RequireCatalogForFrom", Decisions(simulated.Trace));
    }

    [Fact]
    public void An_unguarded_join_to_a_protected_type_is_refused_by_the_target_the_request_wrote()
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Orders"] = _db.Orders.AsNoTracking(),
            ["Billing"] = _db.Invoices.AsNoTracking()
        };

        Filter Rows() => new()
        {
            From = "orders",
            Joins = new() { Join("  billing ", "b", "CustomerId") },
            Selects = new() { "Id", "b.Amount" }
        };

        Summary Groups() => new()
        {
            From = "orders",
            Joins = new() { Join("BILLING", "b", "CustomerId") },
            GroupBy = new GroupBy { Fields = new() { "b.Region" } }
        };

        // The caller chose a key and never saw the CLR type behind it, as for the root of the request.
        (string Spoken, Func<object> Run)[] calls =
        {
            ("billing", () => sources.ToListDynamic(Rows())),
            ("billing", () => sources.FilterDynamic(Rows())),
            ("billing", () => _db.Orders.AsNoTracking().ToListDynamic(Rows(), sources)),
            ("BILLING", () => sources.ToList(Groups())),
            ("BILLING", () => _db.Orders.AsNoTracking().Summary(Groups(), sources))
        };

        foreach ((string spoken, Func<object> run) in calls)
        {
            PolicyException refused = Assert.Throws<PolicyException>(run);

            Assert.Equal(PolicyErrorCode.PolicyRequired, refused.ErrorCode);
            Assert.Equal(spoken, refused.FieldPath);
            Assert.DoesNotContain(nameof(Invoice), refused.Message);
            Assert.Equal("DwEntityAttribute(RequirePolicy = true)", refused.SourceOrigin);
        }

        // Behind a policy the same join is read: every order, beside no invoice of that key.
        Filter guarded = Rows();
        guarded.Joins![0].Type = JoinType.Left;

        Assert.Equal(4, sources.ApplyPolicy(Caller(), Options(DwTier.Convenience), Attributes()).ToListDynamic(guarded).TotalCount);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public async Task A_join_target_that_is_no_typed_query_is_refused_as_a_target_and_not_by_a_CLR_error(DwTier tier)
    {
        IReadOnlyDictionary<string, IQueryable> sources = new Dictionary<string, IQueryable>
        {
            ["Orders"] = _db.Orders.AsNoTracking(),
            ["Customers"] = new Untyped(_db.Customers.AsNoTracking())
        };

        IReadOnlyDictionary<string, IQueryable> without = new Dictionary<string, IQueryable>
        {
            ["Orders"] = _db.Orders.AsNoTracking()
        };

        Assert.Equal(typeof(Customer), sources["Customers"].ElementType);

        foreach ((string name, Func<PolicySources, Task<object?>> run) in JoinedCalls("Customers", "Name"))
        {
            DwPolicyContext caller = Caller();
            PolicySources handle = sources.ApplyPolicy(caller, Options(tier), Attributes());

            LogicException refused = await Assert.ThrowsAnyAsync<LogicException>(() => run(handle));

            Assert.Contains(
                "*|Join|Denied|join target 'Customers' is not a typed query of its row type", Decisions(handle.LastTrace));

            if (tier == DwTier.Strict)
            {
                // Exactly as a target the host never listed.
                DwPolicyContext absentCaller = Caller();
                PolicySources absent = without.ApplyPolicy(absentCaller, Options(tier), Attributes());
                LogicException missing = await Assert.ThrowsAnyAsync<LogicException>(() => run(absent));

                PolicyException hidden = Assert.IsType<PolicyException>(refused);

                Assert.True(hidden.ErrorCode == PolicyErrorCode.JoinTargetDenied, name);
                Assert.Equal("*", hidden.FieldPath);
                Assert.Null(hidden.SourceOrigin);
                Assert.Equal(PublicMembers(missing), PublicMembers(refused));
                Assert.Equal(Events(absentCaller), Events(caller));
            }
            else
            {
                Assert.True(refused.Message == "JoinSource[Customers]ElementTypeMustBeReferenceType", $"{name}: {refused.Message}");
                Assert.IsNotType<PolicyException>(refused);
            }
        }

        // The typed handle resolves its targets through the same place.
        Filter joined = new()
        {
            Joins = new() { Join("Customers", "x", "CustomerId") },
            Selects = new() { "Id", "x.Name" }
        };

        LogicException typed = Assert.ThrowsAny<LogicException>(
            () => _db.Orders.AsNoTracking().ApplyPolicy(Caller(), Options(tier), Attributes()).ToListDynamic(joined, sources));

        Assert.Equal(
            tier == DwTier.Strict
                ? "JoinTargetDenied: field '*', feature 'Join', tier 'Strict'."
                : "JoinSource[Customers]ElementTypeMustBeReferenceType",
            typed.Message);
    }

    [Theory]
    [MemberData(nameof(Tiers))]
    public void A_join_target_that_matches_nothing_is_named_by_no_more_than_256_characters(DwTier tier)
    {
        string longest = new('t', 256);
        string tooLong = longest + new string('Z', 4000);
        string cut = longest + (char)0x2026;

        Filter Joined(string target) => new()
        {
            From = "Orders",
            Joins = new() { Join(target, "x", "CustomerId") },
            Selects = new() { "Id" }
        };

        DwPolicyContext caller = Caller();
        PolicySources handle = Sources().ApplyPolicy(caller, Options(tier), Attributes());

        // At the bound a name is answered whole.
        LogicException whole = Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(Joined(longest)));

        Assert.Contains($"*|Join|Denied|join target '{longest}' is not exposed to this query", Decisions(handle.LastTrace));

        // Past it, by its first 256 characters and a mark that it was cut, in the error and in the trace.
        LogicException bounded = Assert.ThrowsAny<LogicException>(() => handle.ToListDynamic(Joined(tooLong)));
        string[] recorded = Decisions(handle.LastTrace);

        Assert.Contains($"*|Join|Denied|join target '{cut}' is not exposed to this query", recorded);
        Assert.DoesNotContain(recorded, decision => decision.Contains('Z'));
        Assert.DoesNotContain('Z', bounded.Message);

        if (tier == DwTier.Strict)
        {
            // The same refusal as ever, and the audit keeps its own bound.
            Assert.Equal(PublicMembers(whole), PublicMembers(bounded));
            Assert.Equal(PolicyErrorCode.JoinTargetDenied, Assert.IsType<PolicyException>(bounded).ErrorCode);
            Assert.Equal(new[] { longest, cut }, caller.TakeAuditEvents().Select(audit => audit.FieldPath));
        }
        else
        {
            // The code an unknown target has always had.
            Assert.Equal($"JoinTarget[{longest}]NotFound", whole.Message);
            Assert.Equal($"JoinTarget[{cut}]NotFound", bounded.Message);
        }

        // The simulator answers through the same place.
        if (tier == DwTier.Convenience)
        {
            Assert.Equal($"JoinTarget[{cut}]NotFound",
                Assert.Throws<LogicException>(() => PolicySimulator.Simulate(
                    Joined(tooLong), Types(Sources()), Caller(), Options(tier), Attributes())).Message);
        }

        // A key that long which the host did list is still joined: the bound is on what is answered, and
        // nothing that ran before is refused now.
        IReadOnlyDictionary<string, IQueryable> listed = new Dictionary<string, IQueryable>(Sources())
        {
            [tooLong] = _db.Customers.AsNoTracking()
        };

        Filter named = Joined(tooLong);
        named.Selects = new() { "Id", "x.Name" };

        Assert.Equal(4, listed.ApplyPolicy(Caller(), Options(tier), Attributes()).ToListDynamic(named).TotalCount);
    }
}
