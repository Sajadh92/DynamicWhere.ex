<!-- Generated from llms.txt section 12 (part 1 of 2, start with policy-setup.md) by build/skill/generate.mjs. Do not edit. -->

## 12. Policy lifecycle and configuration

Sections 12–26 are all in the core package `DynamicWhere.ex`; sections 27–29 are the companion packages.
A project with no policy attributes and no `ApplyPolicy` call behaves exactly as 2.x.

### Lifecycle

```csharp
using DynamicWhere.ex.Policies.Config;    // DwPolicy, DwPolicyOptions, AddDwPolicies
using DynamicWhere.ex.Policies.Context;   // DwPolicyContext
using DynamicWhere.ex.Policies.Enums;     // DwTier, DwSubjectKind
using DynamicWhere.ex.Policies.Source;    // ApplyPolicy
using DynamicWhere.ex.Policies.Tokens;    // InMemoryTokenVault

// 1. Startup, exactly once. Both forms end in DwPolicy.Configure, which freezes the options.
builder.Services.AddDwPolicies(
    builder.Configuration.GetSection("DynamicWhere:Policies"),
    options =>
    {
        options.Entities.Expose<Employee>("Employee");
        options.TokenVault = new InMemoryTokenVault();
    });

// or, without configuration:
DwPolicy.Configure(new DwPolicyOptions { Tier = DwTier.Strict, HashSalt = secret }, providers);

// 2. Once per request: build the whole caller, prepare, then query.
DwPolicyContext caller = await DwPolicy.PrepareAsync(
    new DwPolicyContext { Purpose = "support" }
        .WithSubject(DwSubjectKind.User, userId)
        .WithSubject(DwSubjectKind.Role, "Support")
        .WithSubject(DwSubjectKind.Tenant, tenantId)
        .WithValue("TenantId", tenantId));

// 3. Per query.
FilterResult<Employee> result = await db.Employees.ApplyPolicy(caller).ToListAsync(filter);

// 4. Once per request, after the queries, when any field carries [DwAudit] or AuditRefusals is on.
await DwPolicy.DrainAuditAsync(caller, sink);
```

What one guarded call does, in order:

```
Strict getQueryString check → clone the request → count caps → resolve names and aliases → MaxNavigationDepth
  → cost budget (Convenience, and any dry run) → gate each field → default order when no orders were sent
  (Filter, Segment) → cost budget (Strict outside dry run, 3.1.0) → inject forced predicates
  → check required filters → group floor (Summary) → unchanged core method over AsNoTracking()
  → transform materialized values → rename aliased columns (dynamic and Summary rows)
  → result.Policy = trace when IncludeTraceInResult allows it (by default: Convenience yes, Strict no)
a refusal at any step: PolicyException, also written to the audit buffer when AuditRefusals is on
```

- Nothing is mandatory.
  - Before `Configure`, `ApplyPolicy` still enforces attributes. It uses a frozen default `DwPolicyOptions`: `Convenience` tier, default caps, `MinGroupSize` 5, no store.
- Unguarded calls on `DynamicWhere.ex.Source.Extension` are never sanitized, capped, transformed, traced or given a `DefaultOrder`.
  - The only policy check they run is `[DwEntity(RequirePolicy = true)]`.
- The first failing check throws.
  - The count caps (`CapExceeded`) run before any name is resolved (3.1.0), so they win over everything after them, a name that matches nothing or is ambiguous included. `MaxNavigationDepth` runs once names are resolved.
  - In the Convenience tier and in dry run the cost budget (`QueryCostExceeded`) wins over field denials. Under `Strict`, outside dry run, the budget is checked after every field gate (3.1.0), so a field denial wins over it.
- A field path that names nothing on `T` throws `LogicException` from validation, before any policy decision: unguarded, in the Convenience tier, and in dry run. Under `ApplyPolicy` the count caps run first.
  - In the Strict tier (3.1.0), outside dry run, it is kept and gated as a field denied for every feature, after the caps, so it is refused exactly as a denied field is (section 17).
- The `Filter`, `Summary` or `Segment` passed in is never modified. Each guarded call works on a clone.
- `PrepareAsync` reads nothing unless a `StorePolicyProvider` is configured, but it always records that it ran:
  `DwPolicyContext.IsPrepared` (3.1.0).
  - Since 3.1.0 `ApplyPolicy(ctx)` — the overloads that read `DwPolicy` — refuse a context that never went through
    `PrepareAsync` with `PolicyContextNotPrepared` (18), store or no store. Before 3.1.0 only a store provider did,
    so an attributes-only deployment accepted an unprepared context and would start refusing the day it gained one.
  - The overload taking explicit `DwPolicyOptions` and `PolicyResolver` does not check: that host owns preparation,
    and a store it hands in still refuses an unprepared context itself.
  - A store provider's own two refusals sit behind that check: no attachment, and a `User` subject added after
    preparation.
  - The simulator's copy of a prepared context is prepared too.

### DwPolicy

```
DwPolicy                                                                    static class
  Options         : DwPolicyOptions                      frozen; a frozen default instance until Configure
  IsConfigured    : bool
  Resolver        : PolicyResolver                       AttributePolicyProvider + configured providers
  StoreProviders  : IReadOnlyList<StorePolicyProvider>   configured store providers, in the order supplied
  Configure(DwPolicyOptions options, params IDwPolicyProvider[] providers)                     -> void
  PrepareAsync(DwPolicyContext context, CancellationToken ct = default)                       -> ValueTask<DwPolicyContext>
  DrainAuditAsync(DwPolicyContext context, IDwAuditSink sink, CancellationToken ct = default)  -> ValueTask<int>
  ValidateModel(params Type[] types)                                                           -> PolicyModelReport
  ValidateModel(DwPolicyOptions? options, params Type[] types)                                 -> PolicyModelReport
```

`DwPolicy` has no `Reset`, `Explain` or `IsPrepared`. For isolation (tests, custom hosts), use the four-argument `ApplyPolicy`.

- `Configure` refuses only two things:
  - null `options` → `ArgumentNullException`;
  - a second call, including one made by `AddDwPolicies`, asking for a **different** posture → `InvalidOperationException`.
- A second call asking for the posture already in force is a no-op (3.3.0). It returns, `DwPolicy.Options` keeps
  pointing at the first call's instance, and the options passed to the second call are frozen. The check runs inside
  the lock that configures, so a caller needs no `IsConfigured` check of its own — that check is a check-then-act two
  hosts starting at once can both pass. This is what lets an integration suite start several
  `WebApplicationFactory<Program>` hosts over one composition root.
  - Compared: `Tier`, `DryRun`, `IncludeTraceInResult`, `AuditRefusals`, `DefaultOrderAsTiebreak` (3.5.0), `RequireFrom`,
    `RequireCatalogForFrom` and `DefaultFrom` (3.8.0; the name ignoring case), `HashSalt`, `StoreFailure`,
    `MaxSnapshotAge`, `RefreshInterval`, every `DwCaps` value and every purpose's page caps (3.4.0), the exposed
    catalogue — the same types under the same names, every name each type answers to, and the name each type is
    reported under — and the provider **types**, in the order supplied, with `AttributePolicyProvider` left out of
    both sides. `IsMinGroupSizeSet` is not compared: nothing in enforcement reads it, so writing `MinGroupSize = 5`
    and leaving it unset are the same posture. `IncludeTraceInResult` is compared by the value that applies, not by
    whether it was written down: it defaults to the tier's own answer, so writing that answer out is the same
    posture. A type exposed under two names is reported under the last one, so two catalogues resolving every name
    alike are still refused when the order differs.
  - Purposes (3.4.0) are compared by the caps that apply, over the names either side declares: for each name, the
    `MaxPageSize` and the `DefaultPageSize` that name runs under, a value left null reading as the deployment's
    own. A purpose whose caps equal the deployment's is the same posture as no entry; a purpose with any other page
    cap is a different posture and is refused.
  - Not compared, and not replaced: `TokenVault`, `Services`, and the provider **instances**. A second host builds
    its own and no two are ever the same reference, so they stay as the first call left them — a second host runs
    with the first host's vault, container and rule stores.
- `Configure` freezes `options`, `options.Caps` and `options.Entities`. Any setter or `Expose` after that → `InvalidOperationException`.
- `Configure` does not validate the model.
  - Invalid values were already refused by the setters.
  - A missing `HashSalt` or `TokenVault` only surfaces at query time (`MissingHashSalt` 21 / `MissingTokenVault` 22), unless `ValidateModel(options, types)` ran first.
- `AttributePolicyProvider` is always added first. Passing one yourself is ignored, null elements are skipped, and a null array means none.
- `DwPolicy.Options` is already frozen before `Configure`. Build a new `DwPolicyOptions`; never mutate `DwPolicy.Options`.
- `PrepareAsync`:
  - null → `ArgumentNullException`;
  - for each store provider, in order, it pins that provider's current snapshot to the context and loads the rules for every `User` subject;
  - a load failure propagates;
  - it returns the same instance.
- `DrainAuditAsync`:
  - null context or sink → `ArgumentNullException`;
  - it removes every buffered event, writes them in order, and returns how many were written;
  - if the sink throws, the failing event and everything after it go back to the front of the buffer and the exception is rethrown;
  - there is no retry.
- `ValidateModel` runs `PolicyModelValidator.Inspect`.
  - Any error → `InvalidOperationException` whose message lists every error.
  - Otherwise it returns the report, warnings included.
  - Pass the options you will `Configure` with, or the salt and vault checks are skipped.

### AddDwPolicies and Bind

```
DwPolicyConfiguration                                                       static class
  AddDwPolicies(this IServiceCollection services, IConfiguration section,
                Action<DwPolicyOptions>? configure = null,
                params IDwPolicyProvider[] providers)                       -> IServiceCollection
  Bind(this DwPolicyOptions options, IConfiguration section)                -> DwPolicyOptions   same instance
```

`AddDwPolicies` does exactly this: `new DwPolicyOptions().Bind(section)` → `configure?.Invoke(options)` → `DwPolicy.Configure(options, providers)` → `services.AddSingleton(DwPolicy.Options)`.

Since 3.3.0 the singleton registered is the posture **in force**, not the instance this call built. On the first call
they are the same object. On a later call asking for the same posture the first one's is registered, so whatever
resolves `DwPolicyOptions` reads what the query path reads. A later call asking for a different posture still throws.

- There is one overload, and `section` is required (null → `ArgumentNullException`).
  - `"DynamicWhere:Policies"` is a convention; any section works.
  - For configuration from code only, call `DwPolicy.Configure`.
- Configuration binds first and `configure` runs second, so code wins over the file.
- It configures the static `DwPolicy` immediately, during service registration. Anything set in `configure` (`Services` included) must already exist at that point.
- It registers only the frozen `DwPolicyOptions` singleton — the one in force. No resolver, sink, vault, catalogue or provider is registered.
- Calling it a second time with the same posture is safe (3.3.0), which is what an integration suite starting several hosts needs.
- A `StorePolicyProvider` reads `StoreFailure`, `MaxSnapshotAge` and `RefreshInterval` from the options instance passed to `StorePolicyProvider.CreateAsync`.
  - `AddDwPolicies` creates its options internally, so a provider cannot share them. With a store, bind by hand:

```csharp
DwPolicyOptions options = new DwPolicyOptions().Bind(builder.Configuration.GetSection("DynamicWhere:Policies"));
options.Entities.Expose<Employee>("Employee");
StorePolicyProvider store = await StorePolicyProvider.CreateAsync(policyStore, options);
DwPolicy.Configure(options, store);
builder.Services.AddSingleton(options);
```

- `options.Bind(section)` is the DynamicWhere extension and binds with `ErrorOnUnknownConfiguration = true`.
  - `section.Bind(options)` is Microsoft's binder and silently ignores unknown keys. Do not use it.
- A key that no property answers to (`Caps:MinGropSize`, `Teir`) → `InvalidOperationException` at bind time.
  - Inside a purpose (3.4.0) only `MaxPageSize` and `DefaultPageSize` answer: a misspelt key there, or any other
    cap (`Caps:Purposes:excel:MaxConditions`, which no purpose replaces), refuses to start the same way.
- A value its setter refuses also fails the bind, as `InvalidOperationException` (3.4.0):
  - a cap below its minimum, a purpose's page cap below 1 included (3.4.0);
  - a `HashSalt` of 1–15 characters;
  - a non-positive `MaxSnapshotAge` or `RefreshInterval`.
  - The message starts `A configured policy value was refused:` and `InnerException` is the setter's own
    exception (`ArgumentOutOfRangeException`, `ArgumentException`), however deep the binder wrapped it: a
    purpose's page cap is bound inside a dictionary, where Microsoft.Extensions.Configuration.Binder 8 adds an
    `InvalidOperationException` of its own, and is reported the same way. Until 3.4.0 it arrived as the
    binder's `TargetInvocationException`.
- Binding onto frozen options fails.
- An empty or missing section leaves every default in place, and `Caps.IsMinGroupSizeSet` stays false.
- `TokenVault`, `Services` and `Entities` are objects, not values. They cannot come from configuration; set them in `configure`.

### Configuration keys

```
Tier                    "Convenience" | "Strict"
DryRun                  true | false
IncludeTraceInResult    true | false; leave it out to follow the tier (3.1.0)
AuditRefusals           true | false (3.1.0)
DefaultOrderAsTiebreak  true | false (3.5.0)
RequireFrom             true | false (3.8.0)
DefaultFrom             string: the source a request with no From reads (3.8.0)
RequireCatalogForFrom   true | false (3.8.0)
HashSalt                string; supply via user secrets, an environment variable or a vault, never a committed file
StoreFailure            "LastKnownGood" | "FailClosed" | "StaticOnly"
MaxSnapshotAge          TimeSpan "hh:mm:ss", e.g. "00:15:00"
RefreshInterval         TimeSpan "hh:mm:ss", e.g. "00:00:30"
Caps:MaxPageSize  Caps:DefaultPageSize  Caps:MaxConditions  Caps:MaxConditionDepth  Caps:MaxConditionSets
Caps:MaxConditionValues  Caps:MaxAggregates  Caps:MaxOrderFields  Caps:MaxNavigationDepth  Caps:MaxQueryCost
Caps:DefaultFieldCost  Caps:MaxAuditEvents  Caps:MinGroupSize  Caps:SchemaDepth  Caps:SchemaCycleLimit
Caps:MaxSchemaFields  Caps:MaxJoins (3.6.0)                                                  integers
Caps:AllowManyToManyJoins   true | false (3.6.0)
Caps:Purposes:<name>:MaxPageSize  Caps:Purposes:<name>:DefaultPageSize   3.4.0; integers >= 1; <name> is any purpose
```

```jsonc
{
  "DynamicWhere": {
    "Policies": {
      "Tier": "Strict",
      "DryRun": false,
      "StoreFailure": "LastKnownGood",
      "MaxSnapshotAge": "00:15:00",
      "RefreshInterval": "00:00:30",
      "Caps": { "MaxPageSize": 200, "SchemaDepth": 2, "MaxSchemaFields": 2000 }
    }
  }
}
```

Leave `Caps:MinGroupSize` out unless you mean it. Writing any value, even 5, sets `IsMinGroupSizeSet`.

