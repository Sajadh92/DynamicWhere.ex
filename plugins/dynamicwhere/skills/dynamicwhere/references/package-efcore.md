<!-- Generated from llms.txt section 28 by build/skill/generate.mjs. Do not edit. -->

## 28. Entity Framework Core package — DynamicWhere.ex.Policies.EntityFrameworkCore

```
net6.0   dependencies: DynamicWhere.ex 3.8.0, Microsoft.EntityFrameworkCore.Relational 6.0.22
namespace DynamicWhere.ex.Policies.EntityFrameworkCore      no raw SQL; any EF Core relational provider; ships no migrations

new EfPolicyStore(Func<DbContext> contexts, Func<string, Type?>? resolveType = null)    : IDwPolicyWritableStore
new EfTokenVault(Func<DbContext> contexts)                                               : IDwTokenVault
new EfTokenVault(Func<DbContext> contexts, byte[] key, bool retireUnkeyed = false)       (3.3.0)
    string GetOrCreate(string scope, string value)   int CachedCount   void ClearCache()
null contexts -> ArgumentNullException
null key -> ArgumentNullException; a key under DwToken.MinimumKeyLength (16) -> ArgumentException

class DwPolicyDbContext(DbContextOptions<DwPolicyDbContext> options) : DbContext
    DbSet<DwPolicyRuleRecord> PolicyRules   DbSet<DwPolicyVersionRecord> PolicyVersion   DbSet<DwPolicyTokenRecord> PolicyTokens
    OnModelCreating applies all three configurations below
sealed DwPolicyRuleConfiguration    : IEntityTypeConfiguration<DwPolicyRuleRecord>     const string Table = "DwPolicyRules"
sealed DwPolicyVersionConfiguration : IEntityTypeConfiguration<DwPolicyVersionRecord>  const string Table = "DwPolicyVersion"   const int SingleRowId = 1
sealed DwPolicyTokenConfiguration   : IEntityTypeConfiguration<DwPolicyTokenRecord>    const string Table = "DwPolicyTokens"
```
All of these are in `DwPolicyConfigurations.cs`; no type is named `DwPolicyConfigurations`.

```
DwPolicyRules    Id Guid PK, never generated
                 SubjectKind string(32) required   SubjectKey string(256)   SubjectKeyNormalized string(256)
                 EntityType string(512) required   FieldPath string(512) required
                 Features string(128) required     Effect string(32) required
                 Priority int   Enabled bool   ValidFrom, ValidTo DateTimeOffset? (written as UTC)   Purpose string(128)
                 Detail string, unbounded: JSON of transform, operator lists, alias, forced, facts; null when none
                 CreatedBy string(256)   CreatedAt DateTimeOffset? (UTC)   UpdatedBy string(256)   UpdatedAt DateTimeOffset? (UTC)
                 index (SubjectKind, SubjectKeyNormalized, EntityType)   index (EntityType, FieldPath)
DwPolicyVersion  Id int PK, never generated (one row, Id = 1)   Version long, concurrency token   UpdatedAt DateTimeOffset
DwPolicyTokens   Key string(512) PK, never generated = "{scope}:{sha256 hex}", or "hmac:{scope}:{hmac-sha256 hex}"
                 under a key (3.3.0; no schema change — a keyed key is at most 326 characters)
                 Scope string(256) required, indexed
                 Token string(64) required   CreatedAt DateTimeOffset (written as UTC)

DwPolicyRuleRecord     Guid Id  string SubjectKind  string? SubjectKey  string? SubjectKeyNormalized  string EntityType
                       string FieldPath  string Features  string Effect  int Priority  bool Enabled
                       DateTimeOffset? ValidFrom  DateTimeOffset? ValidTo  string? Purpose  string? Detail
                       string? CreatedBy  DateTimeOffset? CreatedAt  string? UpdatedBy  DateTimeOffset? UpdatedAt
                       static string? Normalize(string? key)   static DwPolicyRuleRecord FromRule(PolicyRule rule)   PolicyRule ToRule()
DwPolicyVersionRecord  int Id  long Version  DateTimeOffset UpdatedAt
DwPolicyTokenRecord    string Key  string Scope  string Token  DateTimeOffset CreatedAt
```
- Enums are stored as names.
- `ToRule()` goes through the `PolicyRule` constructor, so a bad row throws `ArgumentException` and the load fails.
- `SubjectKey` keeps the key as typed. The narrow load matches on `SubjectKeyNormalized` (lower-case), so database collation never matters.

Your own context:
```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyConfiguration(new DwPolicyRuleConfiguration());
    modelBuilder.ApplyConfiguration(new DwPolicyVersionConfiguration());
    modelBuilder.ApplyConfiguration(new DwPolicyTokenConfiguration());   // only needed for EfTokenVault
}
// generate the migration in your own project, for your provider
var store = new EfPolicyStore(() => new AppDbContext(appDbOptions), options.Entities.Resolve);
```

The packaged `DwPolicyDbContext` is declared in the package assembly. Set `MigrationsAssembly` to your project everywhere its options are built: the runtime options and any `IDesignTimeDbContextFactory<DwPolicyDbContext>`.
```csharp
var policyDb = new DbContextOptionsBuilder<DwPolicyDbContext>()
    .UseNpgsql(connection, sql => sql.MigrationsAssembly("YourProject"))
    .Options;
var store = new EfPolicyStore(() => new DwPolicyDbContext(policyDb), options.Entities.Resolve);
DwPolicy.Configure(options, await StorePolicyProvider.CreateAsync(store, options));
```

EfPolicyStore:
- **Contexts:** `contexts` is called once per operation and the store disposes what it returns. Return a new context every time, never a shared one. The model must include the rule and version configurations.
- **Change detection:** `WatchAsync` returns null, so changes arrive only by polling the version row every `RefreshInterval`.
- **Writes:**
  - Upsert and delete apply the row change and the version bump in one `SaveChanges`. The version row is created at 1 if missing.
  - A `DbUpdateException` is retried on a fresh context, up to 8 attempts, with a delay of 2–11 ms × attempt number, then rethrown.
  - Upsert overwrites every column of the row with the same Id. Delete bumps the version even when no row matched.
- **LoadAsync:** reads the version first. The broad load takes rows where SubjectKind ≠ "User", SubjectKind is null, or SubjectKeyNormalized is null, so a malformed User row fails the load instead of disappearing.

EfTokenVault:
- **Contexts:** `contexts` is called only on a cache miss and the context is disposed. The model must include `DwPolicyTokenConfiguration`.
- **Minting:** reads with no tracking, then inserts. On a `DbUpdateException` from a primary-key race it clears the change tracker and reads the winning row. If that row is still missing it throws `InvalidOperationException`.
- **Behaviour:** EF calls are synchronous. It caches in the process and uses the same keys as `RedisTokenVault`.
- **Protection:** unkeyed, a row's `Key` is a plain digest of the value, and a tokenized column is nearly always drawn from a space small enough to hash whole, so reading the table turns every token in every result back into the value behind it. Guard it like the column it protects, and give the vault a key: under one the `Key` is an HMAC, and the table and the key have to be taken together.
- **Keyed (3.3.0):** `new EfTokenVault(contexts, key, retireUnkeyed)`. A value with no keyed row is looked up under its unkeyed key too and keeps the token that row gave it, so every token already issued is kept. It costs one more read for a value new to the store, and in retire mode one more read per first-met value. `retireUnkeyed: true` deletes the unkeyed row the first time this vault meets the value, once the keyed row is there, whether this vault wrote it or found it; a concurrent delete of the same row is not an error. Leave it false until every instance has the key (section 24). No schema change.

---

