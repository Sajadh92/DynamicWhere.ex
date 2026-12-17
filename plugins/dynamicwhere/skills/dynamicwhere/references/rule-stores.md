<!-- Generated from llms.txt section 26 by build/skill/generate.mjs. Do not edit. -->

## 26. Rule stores and StorePolicyProvider

### Contracts

```
interface IDwPolicyStore
  ValueTask<StoreSnapshot> LoadAsync(CancellationToken ct)                                     broad zone
  ValueTask<NarrowZone>    LoadNarrowAsync(IReadOnlyList<string> userIdentities, CancellationToken ct)
  ValueTask<long>          GetVersionAsync(CancellationToken ct)
  IAsyncEnumerable<long>?  WatchAsync(CancellationToken ct)                                     null = cannot notify

interface IDwPolicyWritableStore : IDwPolicyStore
  ValueTask<PolicyRule> UpsertAsync(PolicyRule rule, CancellationToken ct)    insert or replace by Id; bumps the version
  ValueTask             DeleteAsync(Guid id, CancellationToken ct)            bumps the version even when the id is absent

interface IDwPolicyRefresher
  ValueTask<long> RefreshAsync(CancellationToken ct)                          implemented by StorePolicyProvider
```
- No store method runs on the query path. Stores are read at startup, by `PrepareAsync` and by the refresh loop.
- A read-only deployment registers only `IDwPolicyStore`.
- If `LoadAsync` or `LoadNarrowAsync` returns null, the provider throws `InvalidOperationException`.
- The shipped stores do four things a custom store should copy:
  - Parse enums with `PolicyRuleDocument.ToEnum` and `ToFeatures`.
  - Build user keys with `PolicyRule.NormalizeSubjectKey`.
  - Call `SealedFields.Refuse` in `UpsertAsync`.
  - Throw on a row that cannot be read.

### Zones

```
new StoreSnapshot(long version, DateTimeOffset loadedAt, IEnumerable<PolicyRule> rules)
  long Version   DateTimeOffset LoadedAt   int Count   static StoreSnapshot Empty   IReadOnlyList<PolicyRule> For(Type entityType)
new NarrowZone(long version, IEnumerable<PolicyRule> rules)
  long Version   int Count   static NarrowZone Empty   IReadOnlyList<PolicyRule> For(Type entityType)
```
- **Broad zone (`StoreSnapshot`):** Global, Tenant, Role and Custom rules. It is loaded whole and swapped atomically.
- **Narrow zone (`NarrowZone`):** User rules. It is loaded when a context is prepared, for that caller's User identities only.
- **Wrong-zone rules:** a User rule in a snapshot, a non-User rule in a narrow zone, or a null throws `ArgumentException`, and the load fails.
- **Disabled rules** are dropped at construction, and `Count` counts only enabled rules. Validity windows are not applied here.
- **`For(Type)`** looks up `Type.FullName`, case-insensitive.
- **`StoreSnapshot.Empty`** (version 0) means no load has succeeded. An empty store returns a real snapshot instead.
- **`StoreSnapshot.LoadedAt`** is the store's own clock and decides nothing.

### InMemoryPolicyStore — core package

```
new InMemoryPolicyStore(Func<string, Type?>? resolveType = null)      : IDwPolicyWritableStore, IDisposable
  long Version                                         starts at 0; +1 per write
  InMemoryPolicyStore Seed(params PolicyRule[] rules)  add or replace; one bump; null rule or sealed field -> ArgumentException
  LoadAsync  LoadNarrowAsync  GetVersionAsync  WatchAsync (yields every new version)  UpsertAsync  DeleteAsync
  void Dispose()                                       completes every watch
```
- It is thread-safe and not persisted. User identities match OrdinalIgnoreCase.

### Sealed-field refusal on write — `SealedFields`

```
static void SealedFields.Refuse(PolicyRule rule, Func<string, Type?>? resolveType, string parameterName)
```
- **Refusal:** throws `ArgumentException` when a SealedAttribute-level attribute fragment matches the rule's `FieldPath` and shares any of its features. A rule that names only features no sealed attribute covers is accepted.
- **Where it runs:**
  - In `InMemoryPolicyStore.Seed` and `UpsertAsync`, `RedisPolicyStore.UpsertAsync` and `EfPolicyStore.UpsertAsync`, using the store's own `resolveType`.
  - In POST /rules, using `DwPolicy.Options.Entities.Resolve`.
- **No resolver:** if `resolveType` is null or returns null, the rule is accepted. It still grants nothing, because a sealed attribute outranks every dynamic level when resolving.
- **Wildcards:** paths are compared exactly, so a `"*"` rule is not refused just because one field is sealed.
- **`DwEntityCatalog.Resolve(string? name)`** answers only for exposed types, by public name (case-insensitive) or exact `Type.FullName`.
- **Which catalogue:** take the delegate from the options you will configure, `options.Entities.Resolve`. Until `DwPolicy.Configure` runs, `DwPolicy.Options` is a separate default instance with an empty catalogue.

### StorePolicyProvider

```
: IDwPolicyProvider, IDwPolicyRefresher, IDisposable
static ValueTask<StorePolicyProvider> CreateAsync(IDwPolicyStore store, DwPolicyOptions options,
                                                   bool autoRefresh = true, CancellationToken ct = default)
ValueTask<DwPolicyContext>    PrepareAsync(DwPolicyContext context, CancellationToken ct = default)
IReadOnlyList<PolicyFragment> GetFragments(Type entityType, DwPolicyContext context)
ValueTask<long>               RefreshAsync(CancellationToken ct = default)
long Version   bool IsDegraded   DateTimeOffset LoadedAt   TimeSpan Age   Exception? LastError   void Dispose()
```
- **`CreateAsync`** runs the first `LoadAsync` without catching it. Any failure throws, whatever `StoreFailure` is, and no provider is created.
- **Settings source:** `StoreFailure`, `MaxSnapshotAge` and `RefreshInterval` come from the `options` passed to `CreateAsync`, not from `DwPolicy.Options`. Pass the same instance to `DwPolicy.Configure`.
- **`DwPolicy.Configure(options, provider)`** always adds `AttributePolicyProvider` as well. `DwPolicy.StoreProviders` lists store providers in the order they were passed.
- **`DwPolicy.PrepareAsync(context, ct)`** calls each store provider's `PrepareAsync` in order, then sets `IsPrepared`. With no store configured it reads nothing, but still sets `IsPrepared`.
- **`PrepareAsync`:**
  - Loads the narrow zone for the context's User identities, skipped when there are none.
  - Pins onto the context the current snapshot, the provider's `LoadedAt`, the narrow zone, and the identities it read. Preparing again replaces the pin.
  - A narrow-load failure propagates, in every mode, and so does a `User` rule the store cannot read.
- **`RefreshAsync`:**
  - Always reloads and swaps atomically.
  - Stamps `LoadedAt` from the provider's own UTC clock and clears `IsDegraded` and `LastError`.
  - On failure it sets `IsDegraded` and `LastError`, keeps the last snapshot, and rethrows. `OperationCanceledException` is rethrown without degrading.
- **`Dispose()`** stops the background loop and waits up to 5 seconds.

`GetFragments` runs these checks in order on every guarded query:
```
1  this provider never prepared the context                        -> PolicyException PolicyContextNotPrepared
2  the context gained a User identity after it was prepared        -> PolicyException PolicyContextNotPrepared
3  IsDegraded and StoreFailure = FailClosed                        -> PolicyException StoreUnavailable
   IsDegraded and StoreFailure = StaticOnly                        -> returns no fragments from this store
4  now - pinned LoadedAt > MaxSnapshotAge (any mode, healthy too)  -> PolicyException StoreUnavailable
5  one fragment for each rule in the pinned snapshot, then the pinned narrow zone, that applies now to this caller
```
- These refusals carry `FieldPath` = the entity's short type name and `Feature` = All.
- They report tier Strict, even under Convenience, and `SourceOrigin` = "{store type name}: {reason}".
- `IsDegraded` is read live, not pinned.

### Failure, staleness and refresh

```
StoreFailureMode   LastKnownGood=0   FailClosed=1   StaticOnly=2
DwPolicyOptions    StoreFailure = LastKnownGood   MaxSnapshotAge = 00:15:00   RefreshInterval = 00:00:30
                   both TimeSpans must be > 0 (ArgumentOutOfRangeException); no value turns the ceiling off
```
```
Mode           While IsDegraded                                    When not degraded
LastKnownGood  serves the pinned snapshot until the ceiling         ceiling applies
FailClosed     StoreUnavailable on every guarded query              ceiling applies
StaticOnly     no store fragments; ceiling not checked              ceiling applies
```
- **Startup:** a failed first load throws in all three modes.
- **Background loop (`autoRefresh: true`):**
  - It subscribes to `WatchAsync` when that returns non-null. If opening the watch throws, it polls only.
  - It always polls `GetVersionAsync` every `RefreshInterval`. The first poll comes one interval after start.
  - It calls `RefreshAsync` only when the reported version differs from the version being served. A lower version also counts as different.
  - A poll whose version matches renews the snapshot without reloading: it stamps the load time (as of when it asked) and clears the degraded flag — unless a refresh or poll failed while its read was in flight, in which case it reloads instead (3.1.0).
- **Degraded state:**
  - A failed poll sets `IsDegraded` and leaves `LastError` alone. A failed reload sets both.
  - Cleared by a successful `RefreshAsync`, and by a poll that reads back the version being served.
  - So a store that comes back is served again from the next poll, with or without a write to it.
- **The ceiling:**
  - `LoadedAt` moves on `CreateAsync`, on a successful `RefreshAsync`, and on a poll that confirms the served version.
  - With `autoRefresh: true` an unchanged healthy store keeps renewing through the poll, so the ceiling bites only when the store cannot be read.
  - **With `autoRefresh: false` nothing renews it.** Such a host calls `RefreshAsync` itself, more often than `MaxSnapshotAge`, or every guarded query is refused once the ceiling passes.
  - The ceiling measures from the provider load that a context pinned. A context kept longer than `MaxSnapshotAge` is refused even after the provider refreshes, so prepare one context per request.
- **Store-only denials:** under StaticOnly, a denial held only in the store is not applied while degraded.
- **Unreachable store:** `PrepareAsync` for a caller with a User identity throws, in every mode.

### Wiring a store

```csharp
var options = new DwPolicyOptions();                 // or new DwPolicyOptions().Bind(configuration.GetSection("DynamicWhere:Policies"))
options.Entities.Expose<Employee>("Employee");

var store    = new InMemoryPolicyStore(options.Entities.Resolve);
var provider = await StorePolicyProvider.CreateAsync(store, options);
DwPolicy.Configure(options, provider);                         // freezes options; a second call must ask for this posture

builder.Services.AddSingleton<IDwPolicyStore>(store);          // admin API reads
builder.Services.AddSingleton<IDwPolicyWritableStore>(store);  // admin API writes

// once per request
DwPolicyContext caller = await DwPolicy.PrepareAsync(new DwPolicyContext().WithSubject(DwSubjectKind.User, userId));
```
- `AddDwPolicies(IConfiguration section, Action<DwPolicyOptions>? configure = null, params IDwPolicyProvider[] providers)` also accepts the provider. It builds its own options instance, and the provider still uses the one passed to `CreateAsync`.
- The companion packages ship no `IServiceCollection` extension. Construct stores, vaults and providers yourself, as above.

---

