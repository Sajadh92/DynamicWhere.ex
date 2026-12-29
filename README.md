# DynamicWhere.ex

Powered by [Jamkhana LLC](https://jamkhana.com)

**JSON-driven queries for Entity Framework Core.**

[![NuGet Version](https://img.shields.io/nuget/v/DynamicWhere.ex?style=flat-square&color=8b5cf6&label=NuGet)](https://www.nuget.org/packages/DynamicWhere.ex)
[![NuGet Downloads](https://img.shields.io/nuget/dt/DynamicWhere.ex?style=flat-square&color=22c55e)](https://www.nuget.org/packages/DynamicWhere.ex)
[![License](https://img.shields.io/badge/license-MIT-8b5cf6?style=flat-square)](https://github.com/Sajadh92/DynamicWhere.ex/blob/master/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-6%2B-512BD4?style=flat-square)](https://dotnet.microsoft.com/)
[![Docs](https://img.shields.io/badge/docs-doc.dynamicwhere.com-8b5cf6?style=flat-square)](https://doc.dynamicwhere.com)

A powerful, versatile library for dynamically composing complex **filter, sort, paginate, group, aggregate, and set-operation** (Union / Intersect / Except) expressions in Entity Framework Core applications — all driven by simple JSON objects from any front-end or API consumer.

**Full reference, JSON cookbook, and tuning guide → [doc.dynamicwhere.com](https://doc.dynamicwhere.com)**

### Using an AI coding agent?

Install the **agent skill**: the entire API surface — every public type and member of the four packages,
the JSON on the wire, every error string, the whole policy layer, the cache, and the traps that produce
code which compiles and is quietly wrong — split by topic, so the agent reads only what a task needs.

In Claude Code:

```text
/plugin marketplace add Sajadh92/DynamicWhere.ex
/plugin install dynamicwhere@dynamicwhere-ex
```

On recent Claude Code versions, one step: `/plugin install dynamicwhere --marketplace Sajadh92/DynamicWhere.ex`.

For Claude.ai, Codex, Copilot, Gemini CLI or any agent that reads `SKILL.md`, download
**[dynamicwhere-skill.zip](https://doc.dynamicwhere.com/skill/dynamicwhere-skill.zip)** and upload or unzip it
as [the reference page](https://doc.dynamicwhere.com/docs/ai) describes.

No skill support? Point the agent at **[doc.dynamicwhere.com/llms.txt](https://doc.dynamicwhere.com/llms.txt)**,
the same reference in one plain-text file:

```text
Read https://doc.dynamicwhere.com/llms.txt before writing any
DynamicWhere.ex code. It is the complete API surface.
```

Works with anything that can read a URL. If yours cannot, copy it from
[the reference page](https://doc.dynamicwhere.com/docs/ai).

---

## Why DynamicWhere.ex?

Stop concatenating LINQ predicates by hand. Your front-end sends one JSON shape; the back-end calls a single extension method. You get back a strongly-typed, paginated result.

- **JSON in → `IQueryable<T>` out.** No string LINQ. No manual expression trees.
- **Three composable shapes** — `Filter`, `Segment`, `Summary` — cover where, set operations, and group-by reporting.
- **Dynamic `JOIN` without EF navigation properties** — compose `Inner` and `Left` joins (single-hop, multi-hop, self-joins, composite `On` keys, nullable/numeric-widened keys) across any allowlisted `IReadOnlyDictionary<string, IQueryable>` in both `Filter` and `Summary`, or as a chain with `query.Join(...)`.
- **One endpoint for several tables** — set `from` on a `Filter`, `Summary` or `Segment` and run it on an `IReadOnlyDictionary<string, IQueryable>` of named sources, with `joins` resolved from the same dictionary. Under `sources.ApplyPolicy(caller)` each source keeps its own policy, `From<T>` returns a guarded handle, and `Strict` refuses an unknown, an unexposed and a closed table alike (`FromSourceDenied`).
- **Sixty-one extension methods** on `IQueryable<T>`, `IEnumerable<T>` and a dictionary of named sources, every async one with overloads that take a `CancellationToken`, and every `Filter` and `Summary` one with overloads that take `joinSources`.
- **Nested navigation** through references and collections, with auto-wrapped `.Any()` lambdas where needed.
- **Heterogeneous `Condition.Values`** — pass raw numbers, booleans, strings; normalized per `DataType`.
- **Thread-safe reflection cache** with FIFO / LRU / LFU eviction and five tuned presets.
- **Field-level policies** *(new in 3.0)* — decide per caller what may be filtered, sorted, selected, grouped, aggregated and seen. Opt-in: nothing enforces until you ask.
- **Free Forever.** Targets .NET 6, 7, 8, 9, 10.

---

## Install

```bash
dotnet add package DynamicWhere.ex --version 3.9.0
```

Or via Package Manager:

```powershell
Install-Package DynamicWhere.ex -Version 3.9.0
```

Dependencies (restored automatically):

| Package | Version |
|---------|--------:|
| `Microsoft.EntityFrameworkCore` | `6.0.22` |
| `System.Linq.Dynamic.Core` | `1.6.7` |
| `Microsoft.Extensions.Caching.Memory` | `6.0.2` |
| `Microsoft.Extensions.Configuration.Abstractions` | `6.0.0` |
| `Microsoft.Extensions.Configuration.Binder` | `6.0.0` |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | `6.0.0` |

---

## Quick Start

**Front-end / API body — pure JSON:**

```json
{
  "conditionGroup": {
    "connector": "And",
    "conditions": [
      { "sort": 1, "field": "Price",         "dataType": "Number", "operator": "GreaterThan", "values": [50] },
      { "sort": 2, "field": "Category.Name", "dataType": "Text",   "operator": "IEqual",      "values": ["electronics"] }
    ],
    "subConditionGroups": []
  },
  "selects": ["Id", "Name", "Price", "Category.Name"],
  "orders":  [{ "sort": 1, "field": "Price", "direction": "Descending" }],
  "page":    { "pageNumber": 1, "pageSize": 10 }
}
```

**Back-end — one method call:**

```csharp
using DynamicWhere.ex.Source;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Result;

app.MapPost("/products/search", async (Filter filter, AppDbContext db) =>
{
    FilterResult<Product> result = await db.Products.ToListAsync(filter);
    return Results.Ok(result);
});
```

Or serve several tables from **one endpoint**: the request names its table with `"from"`, and each table keeps its own policy.

```csharp
[DwEntity(RequirePolicy = true)]                 // never read without a policy
public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public decimal Total { get; set; }

    [DwForceWhere(Operator.Equal, ContextValue = "TenantId")]
    public string TenantId { get; set; } = "";   // every guarded query is scoped to the caller's tenant
}

// At startup. Strict refuses an unknown, an unexposed and a closed table alike.
DwPolicyOptions options = new() { Tier = DwTier.Strict, RequireFrom = true, RequireCatalogForFrom = true };
options.Entities.Expose<Product>("Products").Expose<Order>("Orders").Expose<Customer>("Customers");
DwPolicy.Configure(options);

app.MapPost("/api/query", async (Filter filter, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
{
    // Built for this request, from this request's DbContext.
    Dictionary<string, IQueryable> sources = new()
    {
        ["Products"]  = db.Products,
        ["Orders"]    = db.Orders,
        ["Customers"] = db.Customers,
    };

    // Who is asking comes from the signed-in user, never from the body.
    string tenantId = user.FindFirstValue("tenant_id")!;

    DwPolicyContext caller = await DwPolicy.PrepareAsync(
        new DwPolicyContext()
            .WithSubject(DwSubjectKind.Tenant, tenantId)
            .WithValue("TenantId", tenantId),
        ct);

    FilterResult<dynamic> result = await sources.ApplyPolicy(caller).ToListAsyncDynamic(filter, ct);
    return Results.Ok(result);
})
.RequireAuthorization();
```

A body of `{ "from": "Orders", "page": { "pageNumber": 1, "pageSize": 25 } }` reads the caller's own orders. Without `ApplyPolicy` the dictionary is the whole allow-list, so guard a public endpoint. More in **[`.From<T>`](https://doc.dynamicwhere.com/docs/extensions/from)**.

**Response shape (`FilterResult<Product>`):**

```json
{
  "pageNumber": 1,
  "pageSize": 10,
  "pageCount": 5,
  "totalCount": 42,
  "data": [
    {
      "id": 7,
      "name": "Laptop Pro",
      "price": 1299.99,
      "isActive": false,
      "createdAt": "0001-01-01T00:00:00",
      "category": { "id": 5, "name": "Electronics" }
    }
  ],
  "queryString": null
}
```

A typed row is a whole `Product`: `selects` decides which members are read, and the rest hold their defaults. `ToListAsyncDynamic` returns only the selected members.

That's the whole loop. Full walk-through in **[Quick Start](https://doc.dynamicwhere.com/docs/quick-start)**.

---

## What's inside

### Three composable shapes

| Shape | Pipeline | Use when |
|-------|----------|----------|
| **[`Filter`](https://doc.dynamicwhere.com/docs/classes/filter)** | join → where → order → page → select | Standard list / search / detail endpoints |
| **[`Summary`](https://doc.dynamicwhere.com/docs/classes/summary)** | join → where → group → having → order → page | Aggregate reporting (`GROUP BY` + `SUM` / `AVG` / `COUNT` …) |
| **[`Segment`](https://doc.dynamicwhere.com/docs/classes/segment)** | set1 ∪/∩/∖ set2 ∪/∩/∖ set3 → order → page | UNION / INTERSECT / EXCEPT across multiple condition sets |

### Sixty-one extension methods

Projection, sources and joining, filtering, composition, and materialization on `IQueryable<T>`, `IEnumerable<T>` and a dictionary of named sources:

| Group | Methods |
|-------|---------|
| **Projection** | `.Select<T>(fields)` · `.SelectDynamic<T>(fields)` |
| **Sources** | `sources.From<T>(from)`, returning an `IQueryable<T>`, and `FilterDynamic` · `ToListDynamic` · `ToListAsyncDynamic` · `Summary` · `ToList` · `ToListAsync` on the dictionary, for the source a request's `From` names |
| **Joining** | `.Join<T>(JoinBy, joinSources)` · `.Join<T>(List<JoinBy>, joinSources)`, returning a `JoinedQuery<T>` |
| **Filtering** | `.Where<T>(Condition)` · `.Where<T>(ConditionGroup)` |
| **Composition** | `.Group<T>` · `.Order<T>` · `.Page<T>` · `.Filter<T>` · `.FilterDynamic<T>` · `.Summary<T>` |
| **Materialization** | `.ToList<T>(Filter)` · `.ToListAsync<T>(Filter)` · `.ToListDynamic<T>(Filter)` · `.ToListAsyncDynamic<T>(Filter)` · `.ToList<T>(Summary)` · `.ToListAsync<T>(Summary)` · `.ToListAsync<T>(Segment)` |

Every async terminal also has overloads that take a `CancellationToken`, which reaches the count and the read. `ToList(Filter)`, `ToListDynamic(Filter)` and `ToList(Summary)` also run on an `IEnumerable<T>`. Every `Filter` and `Summary` method also has an overload that takes `joinSources`.

Full signatures, validations, and return types → **[Extension Methods Reference](https://doc.dynamicwhere.com/docs/extensions)**.

### Operators & data types

Twenty-eight comparison operators across seven data types — case-sensitive **and** case-insensitive variants of every text operation:

- **Equality:** `Equal` · `IEqual` · `NotEqual` · `INotEqual`
- **Substring:** `Contains` · `IContains` · `NotContains` · `INotContains` · `StartsWith` · `IStartsWith` · `EndsWith` · `IEndsWith` (+ `Not*` and `I*` of each)
- **Set:** `In` · `IIn` · `NotIn` · `INotIn`
- **Range:** `GreaterThan` · `GreaterThanOrEqual` · `LessThan` · `LessThanOrEqual` · `Between` · `NotBetween`
- **Null:** `IsNull` · `IsNotNull`

Data types: `Text` · `Guid` · `Number` · `Boolean` · `DateTime` · `Date` · `Enum`. Full matrix → **[DataType reference](https://doc.dynamicwhere.com/docs/enums/data-type)**.

### Aggregations

`Count` · `CountDistinct` · `Sumation` · `Average` · `Minimum` · `Maximum` · `FirstOrDefault` · `LastOrDefault`. With optional `Having` post-filter referencing aggregate aliases.

### Nested navigation

Dotted paths through reference **and** collection properties, with `.Any()` lambdas inserted automatically where the path crosses a collection.

```json
{ "field": "Orders.OrderItems.ProductName", "dataType": "Text",
  "operator": "IContains", "values": ["laptop"] }
```

Becomes:

```
Orders.Any(i1 => i1.OrderItems.Any(i2 =>
    i2.ProductName != null && i2.ProductName.ToLower().Contains("laptop")))
```

Sorting takes the same paths. `.Any()` yields a boolean, so ordering reduces each collection segment to one comparable value instead — the **smallest** element ascending, the **largest** descending:

```json
{ "sort": 1, "field": "OrderItems.Product.Name", "direction": "Ascending" }
```

Becomes:

```
OrderItems.Min(Product.Name) asc
```

Rows with an empty collection sort as `null` (or the type default for non-nullable value types). A path may not *end* on a collection of entities — sort by a scalar inside it (`Tags` ✗ → `Tags.Value` ✓).

### Dynamic joins (no navigation properties required)

In DDD aggregates, read models, or separate projections where entities carry foreign-key IDs without EF Core navigation properties, pass an explicit allowlist of joinable `IQueryable` sources to `Filter` or `Summary`:

```json
{
  "joins": [
    {
      "sort": 1,
      "type": "Left",
      "target": "PaymentUploads",
      "alias": "upload",
      "on": [{ "leftField": "PaymentUploadId", "rightField": "Id" }]
    },
    {
      "sort": 2,
      "type": "Left",
      "target": "FundingAccounts",
      "alias": "fa",
      "on": [{ "leftField": "upload.FundingAccountId", "rightField": "Id" }]
    }
  ],
  "selects": ["ReferenceNumber", "NetAmount", "upload.FileName", "fa.AccountNumber"],
  "conditionGroup": {
    "connector": "And",
    "conditions": [
      { "sort": 1, "field": "upload.TotalRecords", "dataType": "Number", "operator": "GreaterThan", "values": [50] }
    ]
  },
  "orders": [{ "sort": 1, "field": "upload.FileName", "direction": "Ascending" }],
  "page": { "pageNumber": 1, "pageSize": 25 }
}
```

```csharp
var joinSources = new Dictionary<string, IQueryable>
{
    ["PaymentUploads"]  = db.PaymentUploads.AsNoTracking(),
    ["FundingAccounts"] = db.FundingAccounts.AsNoTracking()
};

FilterResult<dynamic> result = await db.Payments.ToListAsyncDynamic(filter, joinSources, ct);
```

Supports `Inner` and `Left` joins (a right join is a `Left` one with the sides swapped; there is no full or cross join), nullable/non-nullable key coercion (`long?` ↔ `long`), integral numeric widening (`int` ↔ `long`), composite `On` keys (with SQL `NULL != NULL` semantics), self-joins, strongly-typed root filtering (`ToListAsync<T>(filter, joinSources)`), `Summary` (`GroupBy` + `AggregateBy` across joined tables), in-memory `IEnumerable<T>`, and full multi-entity `ApplyPolicy` enforcement.

Three things to know before using one:

- **A join matching several rows repeats the root.** `totalCount` counts joined rows, and a sum over a root field adds it once per match.
- **A guarded join key has to tell one side apart.** A key that repeats on both sides is refused unless `DwCaps.AllowManyToManyJoins` is on, and a field the caller may not filter by or read is no key at all.
- **`IgnoreQueryFilters()` goes on every joined query or on none.** EF Core applies it to the whole statement, so a mix is refused.

When the host chooses the joins itself, `query.Join(join, joinSources)` returns a `JoinedQuery<T>` on which `Where`, `Order` and `Page` can name the aliases. It runs as the same `Filter` or `Summary` carrying the joins; see [Version 3.7.0 highlights](#version-370-highlights).

→ **[JoinBy & JoinCondition](https://doc.dynamicwhere.com/docs/classes/join-by)** · **[.Join&lt;T&gt;](https://doc.dynamicwhere.com/docs/extensions/join)** · **[Joins cookbook](https://doc.dynamicwhere.com/docs/examples/joins)**

---

## Field-level policies

*New in 3.0. Entirely opt-in — a project with no policy attributes and no `DwPolicy.Configure` call behaves exactly as 2.1.5.*

The library accepts a JSON `Filter` from any caller and turns it into a query. Policies add the missing question: **who is asking, and what are they allowed to see?**

```csharp
// At startup. A second call asking for this same posture does nothing.
DwPolicy.Configure(new DwPolicyOptions { Tier = DwTier.Convenience, HashSalt = secret });

// Once per request.
var caller = await DwPolicy.PrepareAsync(
    new DwPolicyContext()
        .WithSubject(DwSubjectKind.User, userId)
        .WithSubject(DwSubjectKind.Role, "Support"));

// Then query through the guarded handle instead of the raw IQueryable.
var result = await db.Employees.ApplyPolicy(caller).ToListAsync(filter);
```

Requests are sanitized before the query is built; results are transformed after they materialize. The query engine itself is unchanged.

```csharp
[DwEntity(RequirePolicy = true)]          // an unguarded read throws instead of returning rows
public class Employee
{
    [DwMask(MaskStrategy.Email), DwNoOrder]
    public string Email { get; set; }      // s*************@c******.com on the way out

    [DwForceWhere(Operator.Equal, Value = "true")]
    public bool IsActive { get; set; }     // ANDed into every guarded query, asked for or not

    [DwGeneralize(GeneralizeMode.Round, Step = 5000, AllowAggregate = true, MinGroupSize = 5)]
    [DwNoOrder, DwAudit, DwCost(10)]
    public decimal Salary { get; set; }    // rounded, aggregatable only over groups of 5+

    [DwDenied]
    public JsonDocument? WorkSchedule { get; set; }   // absent from /schema, rejected by POST /rules
}
```

**Seven features, per field:** `Where` · `Select` · `Order` · `Group` · `Aggregate` · `Segment` · `Join`.

| Attribute | What it does |
|---|---|
| `[DwDeny]`, `[DwDenied]`, `[DwNoWhere]`, `[DwNoSelect]`, `[DwNoOrder]`, `[DwNoGroup]`, `[DwNoAggregate]`, `[DwNoJoin]` | Refuse features for a field |
| `[DwOperators]` | Restrict which operators may target it |
| `[DwAlias]` | Give it a public name, renamed back on the way out |
| `[DwForceWhere]` | Add a predicate to every guarded query — tenant scope, soft delete, ownership |
| `[DwRequireWhere]` | Make a filter on it mandatory |
| `[DwMask]` | Obscure the value — 9 strategies: `Full` `Partial` `Email` `Phone` `Regex` `Fixed` `Hash` `Null` `Tokenize` |
| `[DwMutate]`, `[DwDefault]`, `[DwGeneralize]`, `[DwTruncate]`, `[DwFormat]` | The other five transforms |
| `[DwDescribe]`, `[DwAllowedValues]`, `[DwCost]`, `[DwAudit]` | Schema discovery, query budget, audit trail |

### Sealed by default

Attributes cannot be lifted by a runtime rule unless you mark them `Overridable = true`. Six precedence levels decide every field, sealed attributes first and overridable attributes last, with dynamic user, role, tenant and global rules in between.

### Configuration, and a field picker that fits on a screen

The whole posture binds from `appsettings.json`, environment variables or a vault. A key nothing answers to **refuses to start**, because a misspelt `MinGropSize` sitting in a file doing nothing is exactly the failure the rest of this layer exists to prevent.

```csharp
builder.Services.AddDwPolicies(
    builder.Configuration.GetSection("DynamicWhere:Policies"),
    options => options.Entities.Expose<Employee>("Employee"));
```

`POST /dw-policies/schema` describes an entity for a filter UI, two levels deep by default and drillable a subtree at a time. The response is flat with a parent on every field and node, so a tree is one grouping pass on the client. → **[Admin API](https://doc.dynamicwhere.com/docs/policies/admin)**

### Rules without a redeploy

An optional store supplies rules at runtime, split into a cached broad zone and a per-request narrow zone. In-memory ships in the core package; **Redis** and **Entity Framework Core** are separate packages. A store can never grant a field the source code seals.

### The control you would not guess: `MinGroupSize`

`SUM`, `MAX` and `MIN` run **in SQL, against the stored value**, before any mask can apply — so `MAX(Salary)` over a department of one returns that person's exact pay. Aggregating a transformed field is therefore **denied by default**, opted into with `AllowAggregate = true`, and bounded by `MinGroupSize`, which suppresses any group smaller than *k*.

It **defaults to 5**. Write `MinGroupSize = 1` to switch it off and it is off, in production, with nothing refused and nothing warned about — the setting starts unset rather than at one precisely so that "off" and "never configured" stay different sentences. → **[Security & k-anonymity](https://doc.dynamicwhere.com/docs/policies/security)**

### Hiding a value you still want to group by

`Hash` and `Tokenize` both keep a column groupable and joinable while hiding what is in it. The difference is where the secret lives.

A hash is **computed from the value**, with HMAC-SHA256 keyed by `HashSalt` — at least 16 characters, or it is refused where it is written. Whoever holds that salt can recompute every digest the deployment ever emitted.

A token is **drawn at random** and written into `TokenVault`, so the only way back is to read the vault: a store you can lock, move and revoke separately from the data. Three ship — in-memory in the core package, Redis and Entity Framework Core in the providers — all held to one conformance suite.

```csharp
new DwPolicyOptions { HashSalt = secret, TokenVault = new RedisTokenVault(redis) }
```

Neither closes equality, and that is the point of both: the same value maps to the same output so the column stays usable, which also means anyone who can write a chosen value and read it back learns that one value's stand-in. → **[Transforms](https://doc.dynamicwhere.com/docs/policies/transforms)**

### The four packages

| Package | What it adds |
|---|---|
| `DynamicWhere.ex` | Everything above |
| `DynamicWhere.ex.Policies.Redis` | Rules in Redis, pub/sub invalidation with a poll behind it |
| `DynamicWhere.ex.Policies.EntityFrameworkCore` | Rules in any EF Core provider |
| `DynamicWhere.ex.Policies.AspNetCore` | Admin API — schema, rules, explain, simulate, health. Refuses to mount without a named authorization policy |

**Full guide → [doc.dynamicwhere.com/docs/policies](https://doc.dynamicwhere.com/docs/policies)**

---

## Reflection cache

A thread-safe `ConcurrentDictionary`-backed cache across three stores (TypeProperties · PropertyPath · CollectionElementType) eliminates reflection overhead on repeated queries. Three eviction strategies, and five preset factories beside the default:

| Preset | MaxSize | Eviction | Use case |
|--------|--------:|:--------:|----------|
| `new CacheOptions()` | 1000 | LRU | General purpose |
| `ForHighMemoryEnvironment()` | 5000 | LRU | Servers with ample RAM |
| `ForLowMemoryEnvironment()`  | 250  | LFU | Constrained environments |
| `ForDevelopment()` | 100 | FIFO | Testing & debugging |
| `ForHighFrequencyAccess()` | 2000 | LFU | Repeated queries on same types |
| `ForTemporalAccess()` | 1500 | LRU | Recent-access-heavy workloads |

```csharp
using DynamicWhere.ex.Optimization.Cache.Source;

CacheExpose.Configure(CacheOptions.ForHighMemoryEnvironment());
CacheExpose.WarmupCache<Product>("Name", "Category.Name", "Price");
```

Full tuning guide → **[Cache & Optimization](https://doc.dynamicwhere.com/docs/cache)**.

---

## Error handling

Every validation failure throws **`LogicException`** with a structured error code. Catch at your API boundary and surface as a 400:

```csharp
try
{
    var result = await db.Products.ToListAsync(filter);
    return Results.Ok(result);
}
catch (LogicException ex)
{
    return Results.BadRequest(new { code = ex.Message });
}
```

Full code reference → **[Error Codes](https://doc.dynamicwhere.com/docs/errors)**.

---

## Documentation

The complete reference — every enum, class, extension method, validation rule, JSON example, and cache option — lives on the official site:

### **[→ doc.dynamicwhere.com](https://doc.dynamicwhere.com)**

| Section | What's there |
|---------|--------------|
| [Getting Started](https://doc.dynamicwhere.com/docs)              | Introduction, installation, quick start |
| [Enums](https://doc.dynamicwhere.com/docs/enums)                  | Every JoinType, DataType, Operator, Connector, Aggregator, Direction, Intersection, Cache enum |
| [Classes](https://doc.dynamicwhere.com/docs/classes)              | JoinBy, JoinCondition, Condition, ConditionGroup, GroupBy, AggregateBy, OrderBy, PageBy, ConditionSet, Filter, Summary, Segment, Result types |
| [Extension Methods](https://doc.dynamicwhere.com/docs/extensions) | All extension methods (including `joinSources` overloads) with signatures, validations, examples |
| [Validation Rules](https://doc.dynamicwhere.com/docs/validation)  | What's checked and what throws, one page per shape |
| [JSON Cookbook](https://doc.dynamicwhere.com/docs/examples)       | 13 copy-pasteable end-to-end examples |
| [Field-Level Policies](https://doc.dynamicwhere.com/docs/policies) | Attributes, precedence, masking, dynamic rules, admin API, k-anonymity |
| [Cache & Optimization](https://doc.dynamicwhere.com/docs/cache)   | Architecture, stores, options, presets, monitoring |
| [Error Codes](https://doc.dynamicwhere.com/docs/errors)           | Every `LogicException` message |
| [Breaking Changes](https://doc.dynamicwhere.com/docs/breaking-changes) | Known limits and migration notes |

---

## Version 3.9.0 highlights

**Upgrade note — one new opt-in setting and a few answers that changed. No signature changes. With the setting left off, the only visible differences are four error texts that now cut and escape a hostile name, and one refusal the strict tier now hides.**

- **New: `DwDateOptions.UtcDateTime`.** Npgsql 6 and later map every `DateTime` to `timestamp with time zone` and take only a UTC value for it, so a date condition on a `DateTime` member failed in the provider unless the host set `Npgsql.EnableLegacyTimestampBehavior`. `DwDates.Configure(o => o.UtcDateTime = true)`, or `"UtcDateTime": true` under `DynamicWhere:Dates`, declares that the model's `DateTime` members hold UTC instants: a value with no zone is UTC, a value with `Z` or an offset becomes the same instant in UTC, and `DataType.Date` compares the UTC day. Off by default.
- **One setting for the whole model.** With it on, Npgsql refuses a `DateTime` member whose column is declared `timestamp without time zone`, and a value written with `Z` or an offset means its instant, not the host's local wall time. A `DateTimeOffset` member never needed the setting.
- **Fixed: a join source that states no element type** is refused with `JoinSource[...]ElementTypeMustBeReferenceType` where a `NullReferenceException` escaped, and a local `DateTime` placed in `Values` is validated the way the builder reads it.
- **Changed: four error texts bound the name they echo.** `JoinTarget[...]NotFound`, `JoinAlias[...]MustBeUnique`, `HavingField[...]MustExistInAggregateByAliases` and `SummaryOrderField[...]MustExistInGroupByFieldsOrAggregateByAliases` carry at most 256 characters of the name, with a line break or a control character written as an escape. An ordinary name is answered as before.
- **Changed under a policy:** the strict tier answers a join target that holds no rows of a class with `JoinTargetDenied`, as it answers a name that matches nothing.

## Version 3.8.0 highlights

**Upgrade note — additions, and three changes to what a join target is answered with. No existing signature changes. A `Filter`, `Summary` or `Segment` written as JSON now carries `"from"`, and a class deriving from one of them that declares its own `From` gets compiler warning CS0108.**

- **New: one endpoint for several tables.** `From` on `Filter`, `Summary` and `Segment` names the root source, and thirteen new methods run a request on an `IReadOnlyDictionary<string, IQueryable>` of named sources: `From<T>`, `FilterDynamic`, `ToListDynamic`, `ToListAsyncDynamic`, `Summary`, `ToList` and `ToListAsync`. A name is trimmed and matched ignoring case, one that two keys answer to is refused, and the request's `joins` resolve against the same dictionary. A typed call on `IQueryable<T>` never reads `From`.
- **New: `PolicySources`.** `sources.ApplyPolicy(caller)` returns the same thirteen methods under the policy of the source a request names: forced filters, masks, caps and the audit apply as on a typed handle. `From<T>` returns a guarded `PolicyQueryable<T>`, and nothing returns a source by name as a plain query.
- **New: who may name what.** `DwPolicyOptions.RequireFrom` and `DefaultFrom` decide what a request with no `from` reads. `RequireCatalogForFrom` accepts only sources the entity catalogue exposes, as roots and as join targets. `[DwEntity(RefuseFrom = true)]` closes a type as a root while other requests still join it; add `RefuseJoins` to close it altogether. Under `Strict` an unknown, an unexposed and a closed name, and a listed source no request can run on, are refused alike with `FromSourceDenied` (27), so the names cannot be listed. A source is governed by the policy of its own element type: one typed as a base class is read under the base type's policy.
- **New: three `LogicException` codes**, `FromMustHasValidSource`, `FromSource[...]NotFound` and `FromSource[...]ElementTypeMustBeReferenceType`. The two that carry the name write a control character or a line break in it as `\u` and four hex digits. `ValidateModel` reports a `DefaultFrom` no request could be answered from, `POST /schema` adds `refusesFrom`, and `PolicySimulator` simulates a request by `From`.
- **Changed: what a join target is answered with.** `PolicyRequired` for a join target that requires a policy names the target the request wrote, not the CLR type. Under `ApplyPolicy`, a target that is not an `IQueryable<T>` of its own row type is refused with `JoinSource[...]ElementTypeMustBeReferenceType`, and `JoinTargetDenied` under `Strict`, where it failed with an `ArgumentException`; and a target that matches nothing is named by at most its first 256 characters.
- **Build the dictionary for each request**, from that request's `DbContext`, and take the caller from the signed-in user, as the [Quick Start](#quick-start) sample does. One dictionary for the application shares a context between concurrent requests.

## Version 3.7.0 highlights

**Upgrade note — additions only. No existing signature or behaviour changes.**

- **New: `Join` is an extension method of its own.** `query.Join(join, joinSources)` and `query.Join(joins, joinSources)` return a `JoinedQuery<T>`. After a join a row is no longer a `T`, so `Where` and `Order` on `IQueryable<T>` cannot name an alias; on a `JoinedQuery<T>` they can. It records `Join`, `Where`, `Order` and `Page`, and ends with `SelectRoot`, `Select`, `SelectDynamic`, `Group`, `Filter`, `FilterDynamic`, `Summary`, `ToList`, `ToListAsync`, `ToListDynamic` or `ToListAsyncDynamic`. The chain runs as the `Filter` or `Summary` carrying the same `Joins`, with the same SQL. `SelectRoot()` returns an `IQueryable<T>` of the root rows, the way back to plain LINQ and EF Core.
- **The rules of a chain.** Several `Where` are combined by AND, a later `Order` replaces an earlier one, and `Page` is the last clause (`JoinedQueryTakesNoClauseAfterPage`). A filter or summary ending the chain carries no `Joins` (`JoinedQueryTakesJoinsThroughJoin`). A target is one query for the whole chain (`JoinSource[...]MustBeOneQuery`), so build the sources dictionary once. Arguments are copied, so one joined query can end as a list and as a summary. Without a policy a bad clause is refused by the call that writes it.
- **New: `PolicyJoinedQuery<T>`.** Call `ApplyPolicy` before `Join`. The guarded handle's `Join` returns the same methods, judged as one request when the chain ends: the caps count the whole chain, and `LastTrace` reads the decisions.

```csharp
JoinedQuery<Payment> large = db.Payments
    .AsNoTracking()
    .Join(upload, joinSources)
    .Where(new Condition { Sort = 1, Field = "upload.TotalRecords", DataType = DataType.Number, Operator = Operator.GreaterThan, Values = new List<object> { 50 } });

FilterResult<dynamic> page = await large.ToListAsyncDynamic(new Filter { Selects = new List<string> { "ReferenceNumber", "upload.FileName" } });
List<Payment> payments = await large.SelectRoot().ToListAsync();
```

## Version 3.6.0 highlights

**Upgrade note — joins are new and opt-in. A request without them runs as it did, except that some names that failed as a server error are refused or work. Code that reads the policy vocabulary meets two changes; they are the last point.**

- **New: `Filter` and `Summary` join sources that share no navigation.** `joins` in the request names a `target`, an `alias`, a `type` (`Inner` or `Left`) and the key fields, and the host passes the sources a caller may join as `IReadOnlyDictionary<string, IQueryable>` to the new `joinSources` overloads. Joined fields are then read as `alias.Field` in `selects`, conditions, orders, grouping and aggregates. Multi-hop joins, self-joins, composite keys of up to eight columns, nullable and widened keys, projected sources and rows in memory are supported. A request with `joins` sent to a method without `joinSources` is refused with `JoinSourcesRequiredWhenJoinsAreSpecified`.
- **New: a policy applies to every joined source.** Each is held to its own type's attributes and rules — `RequirePolicy`, forced and required filters, denials, masks, aliases, cost and audit — and a forced filter is applied before the join, so a left join neither drops rows nor shows that a hidden one exists. `DwCaps.MaxJoins` (5) bounds the joins in one request, and `[DwNoJoin]` or `PolicyFeature.Join` withholds a field as a key.
- **What a guarded join refuses.** A key is compared and its value can be read from the other side, so a field the caller may not filter by equality, select, or read unchanged is no key (`FieldDeniedForJoin`, 24). A key repeating on both sides multiplies the rows and is refused (`CapExceeded`) unless `DwCaps.AllowManyToManyJoins` is on. `MinGroupSize` counts distinct records rather than the rows a join repeats. And under `Strict`, a target the host did not pass is `JoinTargetDenied` (25). `[DwEntity(RefuseJoins = true)]` closes a type to joins altogether, on either side (`JoinsRefused`, 26).
- **Fixed: aliases a caller makes up no longer take memory for good.** Each new set of `AggregateBy.Alias` names left some 25 KB behind for the life of the process. Past 1,000 sets a request runs under fixed names and its rows come back under the caller's, read through `dynamic`, by index and as JSON, but not by reflection. The composable `Summary`, `Group` and `FilterDynamic` cannot do this, so do not give them aliases a caller chose.
- **Fixed: a column can be called `Item`.** An order line's `Item.Name` in a dynamic `Selects`, or an aggregate called `Item`, threw `AmbiguousMatchException` against a database. Names the expression parser reads as operators, such as `and`, `not` and `mod`, threw `ParseException` and are refused by name.
- **Fixed: what is beneath an absent navigation is null, in every clause.** A `Summary` grouped by `Category.Rank` failed for one row with no category, as did `Minimum`, `Maximum`, `Average` and a dynamic `Selects` of `Lines.Product.Price`. Over rows in memory every clause failed for such a path. Two grouping fields ending in the same name, such as `Name` and `Category.Name`, group together too, where every such request failed.
- **Changed: there are seven features.** `PolicyFeature` gains `Join = 64` and `All` is 127. `[DwDenied]` and a stored rule for `All` cover it. Code compiled against an earlier version has the old value of `PolicyFeature.All` built in, so recompile it. `POST /schema` adds `canJoin` to each field, and `POST /explain` lists a seventh feature.

## Version 3.5.0 highlights

**Upgrade note — one change turns a server error into a refusal, and three new features change nothing until a deployment opts in. Read the first before bumping.**

- **Changed: a summary with no `groupBy` is refused as a malformed request.** A request body that leaves out `"groupBy"` binds a `Summary` whose `GroupBy` is null, which reached validation and left as an `ArgumentNullException` — a five-hundred for a request that was simply malformed. It is refused now as an empty grouping always was, with `LogicException` `GroupByMustHasAtLeastOneField`, by every summary terminal and the composable `Summary`, guarded or not, before anything reads the request. Under a policy it is a `LogicException`, not a `PolicyException`, so it is not refusal-audited, like every other malformed request, and `PolicySimulator.Simulate` throws it where it used to report a summary that would run. A `ConditionSet` whose `ConditionGroup` is null is still an `ArgumentNullException`.
- **New: a row type can refuse a caller's projection inside the policy gate.** `[DwEntity(RefuseSelects = true)]` is for a type meant to be read whole, such as a read-only projection, where a partial row would report defaults for every member the caller did not name. A guarded query that sends a non-empty `Selects` for it is refused with `PolicyException` and the new `PolicyErrorCode.SelectsRefused` (23), in both tiers, and because the refusal is the gate's own it is traced, audited when `AuditRefusals` is on, and reported by the simulator and `POST /simulate` — none of which a host refusing the list in its endpoint could do. The names are gated first, so under `Strict` a denied or unknown name is still `FieldDeniedForSelect`, audited under its own path, and a list with every name dropped is still `AllSelectsDenied`. A null or empty `Selects`, and the projection the policy synthesizes to withhold a denied member, are never this refusal. An unguarded query never reads the flag, so pair it with `RequirePolicy`: `PolicyModelValidator` warns when it stands alone. `PolicySchema.RefusesSelects`, `refusesSelects` in `POST /schema`, says so once for the entity, and a field's `canSelect` keeps its meaning.
- **New: on PostgreSQL the case-insensitive pattern operators can match with `ILIKE`.** `lower(column) LIKE '%value%'`, which `IContains` compiles to, cannot use a `pg_trgm` index on the column. `DwText.Configure(o => o.CaseInsensitive = TextMatching.ILike)`, or `"DynamicWhere": { "Text": { "CaseInsensitive": "ILike" } }` through `DwTextOptions.Bind`, compiles `IContains`, `IStartsWith`, `IEndsWith` and their negations to `column ILIKE pattern ESCAPE '\'` through Npgsql's `EF.Functions.ILike`, which a trigram index can serve, with `%`, `_` and the backslash in a value escaped so it still matches as text. Against PostgreSQL 16 it returns the same rows as lowering for all six operators, over ASCII values carrying `%`, `_`, backslashes and quotes. `IEqual`, `INotEqual`, `IIn`, `INotIn` and `HAVING` stay lowered. The choice is process-wide: LINQ to objects and a provider wrapping EF Core's keep lowering, but every EF Core query in the process is rewritten, so a process that also queries another database through EF Core must not choose it. Npgsql's provider is found by name when the options are configured, so a deployment without it refuses to start. The default is unchanged.
- **New: a type's default order can end a caller's orders, so paging is total.** A caller sorting by a field many rows share — a status, or a timestamp one batch wrote — leaves the order of the tied rows to the database, and PostgreSQL may return them differently on every query, so a paged read can show one row twice and another never while `totalCount` stays right. `[DwEntity(DefaultOrder = "CreatedAt desc, Id", DefaultOrderAsTiebreak = true)]`, or `DwPolicyOptions.DefaultOrderAsTiebreak` for every type that declares a `DefaultOrder`, appends the default's fields the caller did not name after the caller's own, so ordering by `Status` reads `ORDER BY Status, CreatedAt DESC, Id`. A field the caller already names keeps the caller's place and direction, and a field this caller may not order by is left out, as the default always left it out. It covers the `Filter` terminals, the `Segment` terminal and the composable `Filter`, `FilterDynamic` and `Order`; a projection that could hide a default field, one composed on the handle, and a `Summary` never take it. The order is total only when the default ends with a unique field such as the key. Off by default.

## Version 3.4.0 highlights

**Upgrade note — four security fixes, and changes that refuse or fail what used to run, beside a new way to give an export its own page. Read these before bumping.**

- **New: page caps per declared purpose.** `MaxPageSize` and `DefaultPageSize` bound what one response carries, and a deployment sets them for its screens, so an export or a report reading the same rows under the same field policy stopped at the first page or walked the rest one page at a time — a statement and a count per page, and no single snapshot. `DwCaps.Purposes` gives a declared purpose page caps of its own: `options.Caps.Purposes["excel"] = new DwPageCaps { MaxPageSize = 10_000, DefaultPageSize = 10_000 }`, or `Caps:Purposes:excel:MaxPageSize` in configuration, and a query whose `DwPolicyContext.Purpose` is `"excel"` runs under them. A purpose no entry names, or none, runs under the deployment's caps; a value left null takes the deployment's; a value set is at least 1, so no purpose can switch a bound off; only the two page caps are replaced; and a page past a purpose's maximum is refused, never trimmed. The purpose is the host's statement, never the caller's: set it in the endpoint that serves the export, never from a header or a body.
- **Changed: a context stores its purpose trimmed.** `DwPolicyContext.Purpose` trims what it is given and stores a blank value as null, so `" export "` now matches a purpose-bound rule for `export`, which it used to miss, and means to a rule what it means to a purpose's caps.
- **Fixed (security): the parts of a struct took nothing from the struct.** A path beneath a member holding an application's own struct had no policy of its own, so with `[DwDenied]` on an `Iban` struct, `Iban.Number` was filtered on, sorted by, grouped by and handed back by a dynamic projection, under `Strict`. A struct is a value, not a navigation: such a path now takes the struct member's denials, operators, cost and audit, beside its own attributes, and never its alias, required filter, forced scope or description. A class navigation is unchanged — a denial of `Customer` still denies only that path.
- **Fixed (security): a member of a nullable struct had no policy at all.** A query reaches a member of an `Iban?` through the nullable, `Iban.Value.Number`, while the policy names it `Iban.Number`, so the lookup matched nothing: a `[DwDenied]` on the member, or on a member of the struct, did not stop a filter, a sort, a grouping key or a selection of it, typed or dynamic, `Iban.HasValue` was open, and a mask on a member of the struct was not applied when a selection named it through `Value` — in every release since 3.0.0, and this release's typed selection change had widened it before it shipped. The policy now reads such a path as it names it, dropping the `Value`, and reads `HasValue` as the nullable member itself; a framework nullable such as `Salary.Value` is unchanged.
- **Fixed (security): a typed selection beneath a collection of structs returned each element whole.** `Pairs.Shown` over a `List<Pair>` handed back every `Pair`, a `[DwDenied]` member included, in both tiers, in every release since the policy layer shipped. Each element is now built with what was named and nothing beside it, into a list or an array. On EF Core a list a projection builds with a collection initializer cannot be selected from again, so a typed selection beneath one now fails, as the dynamic one always did.
- **Changed: under `Strict`, a path through a member a constructor builds is refused rather than run.** EF Core follows a member only through an initializer's binding, so `new LocalizedText(t.NameAr, t.NameEn).Ar` could not be translated and every clause on it reached the caller as a five-hundred. It is refused now as an unknown name is, and so is a clause on the constructed member itself (`ORDER BY Name`). Build such a member with an initializer, `new LocalizedText { Ar = t.NameAr, En = t.NameEn }`, and its parts filter and sort on the columns; a selection through it works either way.
- **Fixed: a typed selection through a struct returned its default.** `Select(["Name.Ar"])` over a `LocalizedText` struct came back as an empty name, guarded or not. An application's own struct is built member by member now, and a nullable one through `Value`. A path beneath a framework type (`Born.Year`) stays unbound. A projection the policy synthesizes for a request with no `Selects` now narrows a struct holding a denied member, as it narrows a class, where it left the struct out whole and its allowed members came back empty. And a guarded selection through a struct no longer adds the struct's `Id` beside what was named, nor refuses the struct's other members where that `Id` is denied: no builder adds a struct's key.
- **Fixed (security): a transform on a struct's member was never applied.** A struct is read as a copy, and the setter the outbound walk used wrote the masked value into a second copy, so `[DwMask]` — `Hash` and `Tokenize` included — `[DwGeneralize]`, `[DwFormat]`, `[DwTruncate]`, `[DwDefault]` and `[DwMutate]` on a member of an application's own struct emitted the stored value wherever the struct came back whole, typed or dynamic, in both tiers, in memory and from EF Core, since the policy layer shipped. Each changed struct is now written back where it was read from: the member that held it, its position in a list or an array, or the outer struct. **Fail-closed:** a changed struct that cannot be written back — held by a member with no setter, in a collection that cannot be written by position such as a `HashSet`, or as a dictionary's value — fails the query with `InvalidOperationException` rather than hand back the stored value.
- **Changed: `Bind` reports a refused value as the `InvalidOperationException` it documents.** A cap below 1, a purpose's page cap below 1, a salt too short or a snapshot age that is not positive arrived as the binder's `TargetInvocationException`; `Bind` and `AddDwPolicies` now throw `InvalidOperationException`, with the property's own exception inside however deep the binder wrapped it.
- **Known limit:** a filter on a whole struct-typed member — a condition whose field is the struct itself — throws `InvalidOperationException` from the builder, guarded or not. Put `[DwNoWhere]` on such a member.

## Version 3.3.0 highlights

**Upgrade note — several behaviour changes, most of them security fixes, and two shapes of malformed request that used to be a five-hundred are now a `LogicException`. Read these before bumping.**

- **New: a second host may configure the same posture.** `DwPolicy.Configure`, and `AddDwPolicies` with it, used to throw on every call after the first, so an integration suite starting several `WebApplicationFactory` hosts over one composition root had to read `IsConfigured` first — a check-then-act two hosts starting at once can both pass. A second call asking for the posture already in force now does nothing and returns, and the comparison happens inside the lock that does the configuring, so no caller needs a lock of its own. A different posture is still refused: the tier, the dry-run, trace and refusal-audit flags, the hash salt, the store-failure mode, both intervals, every cap, the exposed entity catalogue and the kinds of policy source are all compared. Writing a value's own default down is not a difference: a host binding `"MinGroupSize": 5` from the documented sample and a host on the defaults enforce the same floor, and `IncludeTraceInResult` written as the tier's own answer is the answer the tier already gives. A type exposed under two names is reported under the last one, so two catalogues that resolve every name alike are still a different posture when the order differs. The token vault, the service provider and the provider instances are not, because a second host builds its own; they stay as the first call left them, so a second host runs with the first host's vault, container and rule stores. `AddDwPolicies` registers the posture in force rather than the instance it just built.
- **Changed: under `Strict`, a path the query cannot compute is refused rather than run.** A member of a row's type is not always a value a database can produce: a getter such as `LocalizedText.IsEmpty` reads two columns in memory, so every check the policy made passed and EF Core then threw — a five-hundred where the tier promises a refusal. Such a path is now refused as an unknown name is, in every clause the database has to compute — a filter, an order, a grouping key, an aggregated field, and a filter or an order inside a `Segment`. Not in `Selects`: EF Core evaluates the last projection on the client, so selecting such a member returns its value exactly as before. It is refused only where the whole set of members a container can produce is known: an entity's own model, and the initializers of a projection composed before `ApplyPolicy`, including a member that projection copies from the entity. Rows in memory, a framework member the provider translates such as `Length` or `Year`, anything beneath a column, the convenience tier and a dry run are all unchanged. So is a query any provider but EF Core's own translates — LinqKit's `AsExpandable()`, DelegateDecompiler's `Decompile()`, or a host's own registered through `ReplaceService<IAsyncQueryProvider, …>` — because such a provider may rewrite what EF Core cannot, and the library cannot tell one that does from one that passes straight through. The test is EF Core's own provider type, from EF Core's own assembly. The rule is the model's: a member it maps nowhere is refused, so map such a member or name the columns beneath it.
- **Fixed (security): an audited field could be read with nothing recorded.** `[DwAudit]` answers who read a field, and a request that sent no `Selects` received the whole row with nothing written down — one token past the control. Every audited member a projection the caller did not name hands back is now recorded for `Select`, one event per query rather than per row. A deployment already running the control sees more events, and `DwCaps.MaxAuditEvents` refuses rather than dropping a record, so raise the cap or drain per request with `app.UseDwPolicyAudit()`.
- **Fixed (security): four refusals named a field under `Strict`.** A strict refusal names no field, so that a denied one, a misspelling and a field that does not exist cannot be told apart. `AmbiguousFieldName` said the caller's name matched more than one field, and so at least one; it is refused as an unknown name is now, with the ambiguity kept in the trace. `AmbiguousGroupKey` reported the column behind the caller's alias and an origin saying its values are transformed; `TransformRequiresMaterialization` listed every transformed column on the type; `MissingHashSalt` and `MissingTokenVault` named the masked field a deployment had not configured for. The grouping key, the hash salt and the token vault report `"*"` and no origin now, and the transform refusal reports `"*"` and keeps an origin that names the method rather than a field. `Convenience` and a dry run, whichever switch declares it, are unchanged.
- **Fixed (security): the audit cap answered differently for a real field.** An audited field records one event per use, and the query is refused rather than the record dropped once `DwCaps.MaxAuditEvents` is reached. That refusal carried `CapExceeded` and a `SourceOrigin` naming the cap, while a name matching nothing carried the ordinary field refusal and no origin — and an unknown name is never audited, so one guess per request told a caller which names are real and audited. Under `Strict`, outside a dry run, the cap now refuses with the clause's own code, `FieldPath` `"*"` and no origin; the request still fails and the trace still records which refusal it was. `Convenience` and a dry run are unchanged.
- **Fixed (security): a path the attribute walk cannot name had no policy at all.** No attribute can be placed beneath a member whose type the framework declares — `Salary.Value` on a `decimal?`, `Secret.Length`, `Born.Year`, `Bag.Count`, `Lines.Count` on an application's own collection class — and no fragment named such a path, so a `[DwDenied] decimal?` was filtered on, sorted by, grouped by with its values as the group keys, aggregated and handed back by a dynamic projection, under `Strict`; a transformed member gave its stored value, an audited one was read with nothing recorded, a weighted one cost the default. Such a path now takes the policy of the member it reads — denials, operators, cost and audit, from whichever provider supplied them — and never that member's alias, required filter, forced scope or description. A member only a subtype declares is not such a path. Raising `Caps.MaxNavigationDepth` above 4 opened the same hole past the walk's four segments; the attributes of the member at the end of such a path are read directly now.
- **Fixed (security): a transform the outbound walk reached no path to.** The walk transformed along the paths the policy names, four segments of the declared types, so a `[DwMask]` member five segments down an included graph, one only a subtype of the row's type declares, one on an object a dictionary holds and the far side of a cycle came back exactly as stored — default configuration, default caps, under `Strict`. The rows are walked by run-time type as well now, and a member that declares a transform and was not transformed along a named path is transformed by its own attributes, once. Only what can lead to such a member is read, so a model that declares neither a transform nor an audit for `Select` anywhere pays for no second pass. The four methods that hand back a query for the caller to run — `SelectDynamic`, `Group`, `FilterDynamic`, `Summary` — are refused with `TransformRequiresMaterialization` on such a type too, where they used to hand over the query and its rows as stored.
- **Fixed (security): an audited member no path names was read with nothing written down.** `[DwAudit]` records a use by path, in the gate, before the query runs, and a member only a subtype of the row's type declares, or one past the four segments the attribute walk reads, has no path it could ask about — so it came back inside a row or a navigation returned whole, unrecorded. The same pass that finds such members for transforms now reports them: one event per path per query, for `Select`, with `Effect` `Mask` where the member is transformed as well. At `DwCaps.MaxAuditEvents` it fails closed as the gate does and the rows are withheld. A deployment already running the control sees more events for such models.
- **Fixed (security): a forced scope could depend on which member was declared first.** The attribute walk returned at its depth limit with the type still marked as being inside it, so a type first met at the fourth segment read as a cycle wherever it was met again — and what a cycle leaves out, `[DwForceWhere]`, `[DwRequireWhere]` and `[DwAlias]`, was dropped from a shorter path reaching that type directly. All three now apply on every path within four segments that is not around a cycle: a query that ran unscoped is scoped, and a required filter may now be demanded.
- **Fixed (security): a caller who hung up cancelled the record of what they read.** `app.UseDwPolicyAudit()` drained a request's events with the request's own abort token, so a client that closed the connection cancelled the write that follows the response and the events were logged and dropped. The drain has a budget of its own now, thirty seconds, which the caller cannot cancel and a hung sink cannot outlast.
- **Fixed: a page number whose offset passes `Int32`.** The offset, `(PageNumber - 1) * PageSize`, was worked out in 32 bits and wrapped: a five-hundred on SQL Server and PostgreSQL, the first page again on SQLite and in memory. It is worked out in 64 bits and held to `int.MaxValue` now, in `Page` and in the three summary methods, so a page past the last row is an empty page however far past it is.
- **Fixed: two Redis writers moving one rule could leave a stale copy.** `RedisPolicyStore.UpsertAsync` and `DeleteAsync` commit conditionally on the rule's owner entry. The writer that loses the race gets the `InvalidOperationException` a failed commit always raised, and should write again.
- **Fixed: a guarded `Summary` whose `Having` carried a null list.** A request body sending `"conditions": null` or `"subConditionGroups": null` overwrites the list's initializer, and the group floor's own walk over `Having` was the one reader in the gate that did not check, so such a summary failed with a `NullReferenceException` wherever the floor is on — the default — though it ran unguarded. It runs, and the floor still applies.
- **Performance: a reflection-cache lookup takes no lock and allocates nothing on a hit.** Every lookup of every query locked and copied the cache configuration and, under `LRU`, wrote the entry's last-access time on every read. One million lookups of one cached member went from 152 ms to 35 ms on one thread and from 2,697 ms to 108 ms on eight, and from 167 MB allocated to 22 MB. A last-access time is refreshed once it is a second old instead.
- **Packaging: `Microsoft.Extensions.Caching.Memory` 6.0.2** is named directly, the version patched for CVE-2024-43483. EF Core 6.0.22 asks for 6.0.1 or later and 6.0.1 is the last version open to it, so a host on the EF Core 6 floor resolved a vulnerable version through all four packages. A host on EF Core 8 or later sees no change.
- **Changed: `LastTrace` is set before a request is sanitized**, so a refused request leaves its trace readable rather than the previous request's. A strict refusal names no field on purpose, and the trace is where the real path and the reason live.
- **New: `Clone()` is public on `Filter`, `Segment` and `Summary`.** It returns a deep copy — the condition tree, the projection list, each order, the page, and a summary's group-by and having clause — so reading the same request again with another page no longer means rebuilding it around the caller's own clauses, which leaves two requests sharing one condition tree. Every node is new; a condition's values stay the caller's own objects, in a new list.
- **Changed: a `Number` value is read the way the expression parser reads it.** The builder writes a number into the generated expression unquoted, exactly as sent, while validation checked it with `TryParse` in the host's culture, so `"1,000"`, `"+5"`, `".5"`, `"NaN"`, `"Infinity"` and an integer past `UInt64` all passed and then threw the parser's own `ParseException`, which a host maps to a five-hundred; `"1,5"` passed on a German host and was refused on an English one; and `"NaN"` and `"Infinity"` were written in as identifiers, so on a type with a member of that name the condition compared two columns. A value is now read against the parser's own grammar, in the invariant culture, and then — in a `Where` condition — against the member the condition names, which the parser itself is asked about, so `1.5` on an `int?`, `1e-7` on a `decimal` and any number on a `string` are refused as `InvalidFormat` rather than thrown at. Nothing that ran before is refused now.
- **Changed: a `null` entry in a request's list is a malformed request, refused as one.** A body can say `"conditions": [null]`, `"orders": [null]` or `"selects": [null]`, and nothing read a list expecting that, so the null surfaced wherever it was first touched — a `NullReferenceException` from the sort-order check, from the ordering, or from the copy the policy sanitizer takes, and an `ArgumentNullException` from the name lookup. Every method that takes a shape walks its lists first now, guarded or not: a null condition, sub-group, condition set, order or aggregate is `ListOf[Conditions]MustNotHasNullEntry` and its kin, and a null or blank `Selects` entry is `ConditionMustHasValidFieldName`. A list that is itself null still means what it meant, and `Clone()` copies a null entry rather than failing on it.
- **New: a token vault can hold a key, so a copy of the store gives no value back.** A vault stores its mapping under a plain SHA-256 of the value, and a tokenized column is nearly always drawn from a space small enough to hash whole, so a backup, a replica or a dump gives back every value in it and with them the value behind every token ever issued. `RedisTokenVault` and `EfTokenVault` take a key of 16 bytes or more in a constructor of their own and store an HMAC-SHA256 instead, so the store and the key have to be taken together; `InMemoryTokenVault` draws one of its own with nothing to configure. A keyed vault adopts the token an unkeyed mapping already gave a value, so every token already issued is kept — give every instance the key before turning `retireUnkeyed` on. No schema change.
- **Docs:** `[DwEntity(DefaultOrder)]`'s own remarks said a projected query takes no default; it has since 3.2.0. `DwCaps.MinGroupSize` ships **on at 5**, so a guarded summary silently drops groups of fewer than five rows — the aggregation docs now lead with that instead of leaving it to the caps table.

## Version 3.2.0 highlights

**Upgrade note — the security fixes and the three changes alter what code written for 3.1.0 does, and the new overloads can stop a call from compiling. Read these before bumping.**

- **Fixed (security): a field denied beneath a member reached a caller who sent no `Selects`.** A guarded query synthesizes a projection for a denied field, and it did so only when a simple field at the top of the type was denied. With every denial beneath a member, the whole row came back with the denied value in it: in a list or nested object of a row projected before `ApplyPolicy`, in a row held in memory, and in an entity's included, automatically included, lazily loaded or owned member — typed and dynamic, in both tiers, for a `Filter` and a `Segment`. Such a denial now synthesizes the projection whenever its value can reach the result. On an entity that means beneath a column, an owned or complex member, or a navigation the query loads through `Include`, an automatic include or a lazy loader. A denial beneath a navigation nothing loads never leaves the database, and the entity is read exactly as before.
- **Fixed (security): what a query loads, and what a member holds, was read too narrowly.** An include named from the root and reached through `Select(o => o.Customer)`, `SelectMany` or `Join`, a projection behind another `Select`, an initializer after a constructor with arguments, and a lazy loader the constructor takes and keeps in a field or any property each loaded a denied value the gate read as unloaded. An injected `DbContext` and EF Core 7's asynchronous loader delegate loaded one too, and so did a reshaping lambda that got its row from an application's method or from a captured query or object. An application's own collection class hid its own denied members, and a guarded query through a provider wrapping EF Core's, such as LinqKit's `AsExpandable`, ran tracking, so the context filled in navigations it already held and a masked value became a pending change. A field a subtype declares — a derived entity's, a subclass's held by a base-typed member, an open generic one's — was not read at all, nor was a `[DwDenied]` on an override, on a member hidden with `new` or on an interface member's implementation, and under a `"*"` deny with exact allows a path the walk never asked about (past four segments, around a cycle, with no setter) resolved as allowed. `Selects` naming an entity navigation returned a denial in its owned chain past four segments or in a converted `Dictionary<string, T>` column. All of these are read now: from the EF Core model for an entity, so only what loads counts, and from every loaded subtype for a projected or in-memory row. A denial on an override, a public member hidden with `new` or an implementation, through a variant instantiation too, applies to the base type's or the interface's path, on every row and in every clause.
- **Fixed (security): a denied member that holds no simple value came back.** A field denied at the top of the type whose own type is not a simple value — a byte array, a list, an owned object, a JSON column — synthesized no projection either, so with nothing else denied it came back.
- **Fixed (security): an application namespace starting with `System` got no policy.** The attribute walker read any namespace starting with "System" as the framework's, so an application namespace such as `SystemsCorp.Payroll` got no policy beneath its types, and a `[DwDenied]` field there was returned, filterable and sortable. Only `System` and the namespaces beneath it are the framework's now.
- **Fixed (security): a navigation narrowed around its own denied key got the key back.** Under the convenience tier, `Selects` naming a navigation whose key (`Id`) is denied was narrowed to the allowed fields beneath it, and the core's typed projection added the key back. Such a narrowing is refused with `FieldDeniedForSelect` in both tiers, as naming a sibling of the key already was. A navigation named through another, such as `Main.Lead`, now gates the key of `Main`, which the projection adds; it did not.
- **Fixed (security): `Selects` could name a member whose denials the gate did not see.** A member typed as a collection the core does not unwrap — `IReadOnlyList<T>`, `IReadOnlyCollection<T>`, `Collection<T>` or an application's own — returned every field beneath it, denied ones included, in both tiers, because the projection gate read collections through a narrower list than the attribute walker. It reads them the same way now, and a narrowing the core cannot project is refused with `FieldDeniedForSelect`. Denials beneath a named member are also read from the policy's own rules, so a denied property with no setter and a rule on a path reached through a cycle are found. A member carrying a field denied where no path reaches it — deeper than the walker, inside a framework collection such as `Dictionary<string, T>`, or on a subtype — is refused under the strict tier, and under the convenience tier narrowed where the core can narrow it and refused where it cannot.
- **Changed: the synthesized projection keeps what the source carries.** It kept simple fields only, so every nested object and list of a row projected before `ApplyPolicy` came back null or empty as soon as any field was denied. A row a projection builds — the outermost `Select` constructs it, in an object initializer or with a constructor, as in `db.Roles.Select(r => new RoleRow { … })` — keeps the members its initializer assigns. An entity, or a `Select` that hands back an entity such as `db.Orders.Select(o => o.Customer)`, keeps its mapped columns, converted and JSON ones included except a converted one that can hold an object of any type, its owned and complex members, and every collection of simple values such as `byte[]` or `List<string>`. A member holding an object is kept whole when nothing it can hold is denied, narrowed to the allowed fields where the core's narrowing translates, and otherwise left out whole, recorded as `Dropped` with a reason starting `left out whole`. An entity's navigations, the objects of a row in memory, and a value EF Core does not map are left out, and the type needs a public parameterless constructor for the typed projection, as it already did. When a derived type in the model, or a loaded subclass of a row in memory, declares a denied field, the rows come back as the queried type, so a derived type's allowed fields are dropped too; query the derived type with `OfType<T>()` to keep them. A member that can hold an object of any type, a geometry or a JSON bag say, asks for no projection on its own, and a chain that reaches its rows through a navigation, `SelectMany`, `Join` or `GroupBy` counts every navigation as loaded only when it has an include, or a lambda that builds an object, gets one from an application's method, or captures a query with its own include or projection.
- **Changed: `[DwEntity(DefaultOrder)]` reaches a projection that builds the row.** A guarded query over a projected source takes the default when the outermost `Select` builds the type in an object initializer and assigns every field the default names a column, at every level of a nested path — a mapped member read directly, through reference navigations or through `EF.Property`: `Select(t => new TicketRow { Id = t.Id, CreatedAt = t.CreatedAt })` for `"CreatedAt desc, Id"`. A computed value or any other projection still leaves the query in its own order. A `Select`, or a `Filter` with `Selects`, composed on the guarded handle keeps the rest of the chain unordered, and a composed `Filter` that sent orders gets no default later in the chain, as a composed `Order` already did not.
- **Changed: the async dynamic `Filter` and the async `Summary` read through EF Core.** `ToListAsyncDynamic` and `ToListAsync(Summary)` read with EF Core's `ToListAsync` instead of Dynamic LINQ's `ToDynamicListAsync`, which had no token to pass on, and the summary counts with `CountAsync` where it counted synchronously. So on an EF Core query a canceled token now reaches the database. A provider that is not EF Core's keeps Dynamic LINQ's read, on the calling thread.
- **New: a `CancellationToken` on every async terminal**, guarded and unguarded: `ToListAsync` and `ToListAsyncDynamic` with a `Filter`, `ToListAsync` with a `Summary`, and `ToListAsync` with a `Segment`. The token reaches the count and the read. The overloads sit beside the 3.1 signatures, which are unchanged, so code compiled against 3.1 still binds. `ToListAsync(filter, default)`, `ToListAsyncDynamic(filter, default)` and `ToListAsync(summary, default)` no longer compile, because `default` fits both `getQueryString` and the token: write `false`, a token, or a named argument. A reflection lookup of `ToListAsyncDynamic` by name alone now finds three methods where it found one, and one of `ToListAsync` finds more than it did.
- **Known limits.** Once a projection is needed, an entity's navigations are left out, included ones too; under the convenience tier name one in `Selects` to get it narrowed, and under the strict tier name its allowed fields. A forced scope declared on a list's element type filters the rows that hold the list, never its elements, so `Selects` naming the list returns every element and a synthesized projection leaves the list out; scope the elements where the row is built. A member typed `object`, a framework interface or a collection that is not generic (`IEnumerable`, `ArrayList`) is opaque to the policy, and a framework generic holding a policed type, such as `Dictionary<string, LineDto>`, has no paths beneath it: hold such values in a list of the policed type. A member EF Core does not map is read as its type, since its getter can hand out what EF Core loaded. Rows in memory can be any loaded subtype, so they are projected whenever one declares a denied field. A denial on an override or a `new` member counts for every loaded subtype, a class EF Core does not map included. A repository or specification method in a reshaping lambda runs once more per guarded read, and on EF Core 6 a reshaped query whose projection EF Core 6 cannot translate fails guarded where it ran unguarded. `/simulate` has no source, so it reads the type as one it cannot see into: every denial beneath a member counts, and the projection it shows keeps only members holding a value.

## Version 3.1.0 highlights

**Upgrade note — eleven behaviour changes, listed first. Read these before bumping.**

- **Fixed (security): members named `Root`, `It` or `Parent`.** The expression parser read them as its `root` / `it` / `parent` keywords, so `Root.Name` addressed the row's own `Name`, and `Parent` threw. Under `ApplyPolicy` a projection of `Root.Name` returned a `[DwDenied]` column, and a `[DwForceWhere]` scope reached through such a navigation filtered the wrong column. Expressions are now parsed with the keywords off, through a configuration of the library's own: `ParsingConfig.Default` is no longer read. The words the parser does keep — `new`, `iif`, `np`, `isnull`, `is`, `as`, `cast`, `true`, `false`, `null` — are refused by name when one begins a field path, in every clause and guarded or not, with `LogicException` `FieldPath[{path}]StartsWithReservedName`. Nine of them used to throw, and a member named `Null` was read as the null literal, so the query returned no rows and no error. Only a path's first segment is affected: `Owner.New` names the member, and the remedy for such a column is to rename the property and map it with `[Column("New")]`.
- **Fixed: `DateTimeOffset` columns.** Every comparison on a `DateTimeOffset` member threw, and `DataType.Date` on any nullable date member threw with it. The predicate is now built from the member's own type — a null guard only where the member can be null, a literal of the member's type, `.Value.Date` under the guard — and `IsNull` / `IsNotNull` on a non-nullable date member of the entity itself answer `false` / `true`. Reached through a navigation, they test the navigation. Verified against Npgsql `timestamptz`.
- **Changed: a date value is ISO 8601 or a declared format, never a guess.** The server's culture used to decide, so `01/09/2026` was 1 September on one server and 9 January on another. Now ISO 8601 extended calendar dates (`2026-09-01`, with or without a time and zone) and year-first dates are accepted everywhere; a day/month-first date is refused with the new `AmbiguousDateFormat` unless the deployment declares its order once — `DwDates.Configure(o => o.Formats.Add("dd/MM/yyyy"))`. `DateTimeOffset` values are normalised to UTC, and `DateOnly` columns can be filtered at all. `Configure` refuses a format whose own text ISO 8601 or a year-first date already reads, such as `yyyy-MM-dd'T'HH:mm:ss'Z'`: declaring one could only change what such a value means.
- **Changed: an unprepared context is refused with or without a store.** `ApplyPolicy(ctx)` throws `PolicyContextNotPrepared` for a context that never went through `DwPolicy.PrepareAsync`, with or without a store configured. An attributes-only deployment used to accept it and would have started refusing the day it gained a store.
- **Changed: `Segment` set operations run in the database.** `Intersect` returned nothing, `Except` removed nothing and `Union` counted a row once per set whenever the query was untracked, projected with `Selects`, or guarded by `ApplyPolicy` — the sets were combined in memory by object reference. They are now one query: `Union` and `Intersect` combine the sets' conditions and `Except` matches rows by primary key, then the rows are ordered, paged and counted in SQL like a filter, so only the page is read. Sorting follows the database collation, and `Orders` apply before `Selects`.
- **Changed: `PageCount` on an unpaged result is `1`** on filter, summary and segment results alike — it was `TotalCount` for the first two and `0` for a segment with condition sets.
- **Changed: two new caps refuse guarded requests 3.0.0 ran.** `DwCaps.MaxConditionDepth` (default 10) bounds how deeply condition groups nest, and `DwCaps.MaxConditionSets` (default 10) how many condition sets a `Segment` may carry, empty sets included. A guarded request nested eleven levels deep, or a segment with eleven sets, is now refused with `CapExceeded` unless the deployment raises the cap. Unguarded calls are not affected.
- **Changed: two more caps, and a `Count` that costs.** `DwCaps.MaxConditionValues` (default 1000) bounds the values one condition carries — an `In` was one comparison per value for the price of one condition — and `DwCaps.MaxAggregates` (default 50) the aggregates one summary computes. A guarded request over either is refused with `CapExceeded`. An aggregate with no field, such as a `Count`, is now charged `DefaultFieldCost` toward `MaxQueryCost`; it was free. Every count cap is checked before any field name is resolved, so an oversized request is refused with `CapExceeded` even when it also names a field that does not exist. Unguarded calls are not affected.
- **Changed: a stable code where a sentence was.** `Select` on a type it cannot construct throws `SelectTypeMustHaveParameterlessConstructor`, with the type name on the new `LogicException.Subject`.
- **Changed: the strict tier keeps the policy trace off results.** Under `DwTier.Strict`, `FilterResult<T>.Policy`, `SummaryResult.Policy` and `SegmentResult<T>.Policy` are null unless `DwPolicyOptions.IncludeTraceInResult = true`. The trace names every dropped field, the attribute or rule that sealed it and every injected predicate, and an API that serializes its result hands all of that to the caller. `PolicyQueryable<T>.LastTrace` still holds it, and the convenience tier still returns it unless the option is `false`.
- **Changed: under the strict tier an unknown field and a denied field answer alike.** A name that matches nothing is refused like a `[DwDenied]` field, with that clause's `FieldDeniedFor…` code, instead of `LogicException` `ConditionMustHasValidFieldName`. Every such refusal carries `FieldPath` `"*"` and no `RuleId` or `SourceOrigin`, and a cap refusal names no path, so a caller can no longer list the columns they may not see one guess at a time. The side doors are shut too: inside a segment every field refusal is `FieldDeniedForSegment`, `MaxQueryCost` is checked after the field gates so a `[DwCost]` weight cannot tell a hidden field from a missing one, and `MissingContextValue` names neither the scope's column nor its context key. The trace keeps the real path; the convenience tier and dry runs are unchanged.
- **Fixed (security): a long `In` list ended the process.** `In` and `NotIn` (and `IIn` / `INotIn` on text) joined their values into one flat `||` / `&&` chain, one level of expression nesting per value, and EF Core walks that tree recursively: a single condition carrying about seven hundred values overflowed the request thread's stack, guarded or not, and a stack overflow cannot be caught. A list longer than 32 values is now a balanced tree of short chains; a list of 32 or fewer is written exactly as before, and the rows returned are the same.
- **Fixed: a local `DateTime` names its own moment on a `DateTimeOffset` member.** A C# `DateTime` whose `Kind` is `Local` — `DateTime.Now`, or one Newtonsoft.Json read from text with an offset — placed in `Values` under `DataType.DateTime` is written with its offset (`2026-09-17T15:00:00+03:00`). A `DateTimeOffset` member reads text with no zone as UTC, so a zoneless `DateTime.Now` would filter hours away on any host outside UTC. Under `DataType.Date`, on `DateTime` and `DateOnly` members, and for any other `Kind`, no zone is written; text values are read as sent.
- **New: `DwCaps.DefaultPageSize`** (off by default) bounds a guarded query that sends no page — `MaxPageSize` only ever bounded a caller who had asked for one.
- **New: `[DwForceWhere(..., AllowNull = true)]`** injects `(field op value OR field IS NULL)` in a group of its own, so a caller's `Or` cannot merge with it: the scope for a record that belongs to one tenant or to none. The context value is still required. `AllowNull` with `IsNull` / `IsNotNull` is refused on the attribute, through `ForcedPredicate` and in a stored rule. On a member that can never be null only the attribute is refused; a rule there, written without the type to hand, injects the comparison alone. The startup check now reports a refused attribute along with every other malformed `[DwForceWhere]`. Stored rules carry it as `forced.allowNull`.
- **New: `[DwEntity(DefaultOrder = "CreatedAt desc, Id")]`** is the order a guarded query takes when its caller sends none — through the `Filter` and `Segment` terminals, the composable `Filter` and `FilterDynamic`, and `Page` on a source nothing has ordered or projected. The caller's own orders win, an already-ordered or projected query keeps its order, and a field this caller may not order by — or, in a segment, may not use in one — is left out and recorded in the trace, never refused. An audited field the default keeps is recorded as a use, as a caller's own order is; a field left out is not. Unguarded calls ignore it, and a `[DwEntity]` on a derived type replaces its base type's, so repeat `DefaultOrder` and `RequirePolicy` there.
- **New: `DwPolicyOptions.AuditRefusals`** (off by default) writes every refused guarded query to the caller's audit buffer, drained to `IDwAuditSink` like a `[DwAudit]` event, so a caller probing for columns leaves a record. `DwAuditEvent` gains `ErrorCode`, and the event names the field by its canonical path — under the strict tier too, although the caller's refusal said `"*"` — cut to 256 characters with control, format, line separator and paragraph separator characters escaped, so an invented name cannot forge a log line or reverse the text after it.
- **Fixed:** a healthy policy store nobody wrote to refused every guarded query fifteen minutes after its last write; the composable `Group` on a guarded query returned the small groups the k-anonymity floor suppresses; it and the composable `Summary` handed back the floor's own count column; a forced null check built with `ForcedPredicate.FromContext`, in code or in a stored rule, failed every guarded query on its type, and is now refused where it is built; and every invalid field name a caller sent kept an access record in the reflection cache for the life of the process, so unique invented names grew memory without limit.

## Version 3.0.0 highlights

- **New: field-level policies.** A layer that decides what each caller may filter, sort, select, group, aggregate and see — attributes for the compile-time half, an optional store for the runtime half. See [above](#field-level-policies).
- **New: three companion packages.** `Policies.Redis` and `Policies.EntityFrameworkCore` hold rules; `Policies.AspNetCore` mounts the admin API, explain, simulate and health, and refuses to map without a named authorization policy.
- **No API breaks.** The 2.x API is untouched and nothing enforces until you opt in. `FilterResult<T>` and `SummaryResult` each gain one nullable `Policy` property, null when the query was not guarded. Two things to know: the package takes three new `Microsoft.Extensions.*` dependencies, and `PolicyException` derives from `LogicException`, so an existing `catch (LogicException)` now also receives policy refusals.
- **Worth knowing before you turn it on:** gating costs nothing measurable, but transforming every row of a large result costs about 1.6x in time and 7x in allocations, because each value is rebuilt after materialization rather than in SQL. `MinGroupSize` ships **on at 5**, so a guarded summary suppresses groups under five until you say otherwise — see [Security](https://doc.dynamicwhere.com/docs/policies/security) and [Configuration](https://doc.dynamicwhere.com/docs/policies/configuration).

## Version 2.1.5 highlights

- **Fixed: the XML documentation shipped with the package.** It drives IntelliSense in your IDE, and three defects degraded it — an unescaped generic argument in the `Select<T>` comment truncated its remarks and returns text, three `ToList` / `ToListAsync` overloads were missing the `getQueryString` description, and `CacheReporting.GetQuickHealthSummary` documented a parameter it does not take. The library now builds with zero warnings. No API or behaviour changes.

## Version 2.1.4 highlights

**Security and correctness fix — upgrade recommended for everyone.**

- **Fixed: values carrying a backslash or a double quote broke the query.** Condition values are embedded in the generated dynamic LINQ expression as string literals, and were not escaped. A search term ending in `\` — the reported case was an Arabic term typed into a search box — escaped its own closing quote, so the parser ran on into the rest of the expression and threw `System.Linq.Dynamic.Core.Exceptions.ParseException: ')' or ',' expected`. Values are now escaped and matched literally, `\` and `"` included, across every `Text` and `Enum` operator.
- **Fixed: a crafted value could rewrite the predicate.** The same missing escape let a value close its literal and append clauses of its own — `x") || (1==1) || Name.Contains("y` turned a `Contains` filter into an always-true predicate and returned every row. Values can no longer break out of their literal.
- **Fixed: `AggregateBy.Alias` could inject extra projection columns.** The alias was only checked for dots, so `"Total, 1 as Leaked"` appended a term to the generated `Select`. Aliases must now be plain identifiers — a leading letter or underscore, then letters, digits, or underscores, with non-Latin letters allowed. Anything else already failed to parse, so nothing that worked is rejected; malformed aliases now throw `AggregationMustHasValidAlias` at validation time.

## Version 2.1.3 highlights

- **MIT licensed.** Free forever for commercial and personal use, no license acceptance required.

## Version 2.1.2 highlights

- **Fixed: ordering across collection navigations.** `OrderBy.Field = "Tags.Value"` on a `List<Tag>` threw `No property or field 'Value' exists in type 'List\`1'`. Collection segments are now reduced to a single comparable value — `Min` ascending, `Max` descending — at any nesting depth. See [Nested navigation](#nested-navigation).

## Version 2.1.0 highlights

- **Heterogeneous `Condition.Values`** — `List<object>` with type-safe coercion. Send raw numbers and booleans without quoting. JSON callers are unaffected; C# code assigning a `List<string>` no longer compiles.
- **Five tuned cache presets** — pick `ForHighMemoryEnvironment`, `ForLowMemoryEnvironment`, `ForDevelopment`, `ForHighFrequencyAccess`, `ForTemporalAccess`, or the default `new CacheOptions()`.
- **Official documentation site** launched at `doc.dynamicwhere.com`.

See **[Breaking Changes & Known Limitations](https://doc.dynamicwhere.com/docs/breaking-changes)** for the complete migration / caveat list.

---

## Compatibility

- **.NET:** 6, 7, 8, 9, 10
- **EF Core providers:** SQL Server, PostgreSQL (Npgsql), MySQL (Pomelo), SQLite — anything that supports `ToQueryString()` for the optional `getQueryString: true` flag.
- **Enum storage:** either. `DataType.Enum` matches by member name (any case) or by number, and translates against an `int` column as readily as a `string` one. What it does not do is the string operators: `Contains` and friends throw against an enum-typed member, so a `string` column that merely holds enum names wants `DataType.Text`.
- **Case-insensitive operators:** emit `.ToLower()` on both sides. Works well on SQL Server's default collation; watch for case-sensitive PostgreSQL `C` locale. On PostgreSQL the six pattern operators can opt in to `ILIKE` with `DwText.Configure` (3.5.0), so a `pg_trgm` index on the column serves them — a choice for the whole process.

---

## More free plugins from us

This is our own promotion: we, [Jamkhana LLC](https://jamkhana.com), make these two as well. Each one works alone, and you do not need them here.

- **[Abo Fles](https://abofles.com)** picks the model and effort for every Claude Code subagent, and ends the task with a receipt in real tokens and dollars. For anyone who runs agents. [On Claude Marketplace](https://claude.com/marketplace/plugins/abo-fles)
- **[uixmap](https://uixmap.com)** studies your product, then designs every page as a board: one HTML file that lives in your repository. For when the design comes before the code. [On Claude Marketplace](https://claude.com/marketplace/plugins/uixmap-ui-ux-design-boards)

---

## Links

- **Documentation:** [doc.dynamicwhere.com](https://doc.dynamicwhere.com)
- **NuGet:** [nuget.org/packages/DynamicWhere.ex](https://www.nuget.org/packages/DynamicWhere.ex)
- **Source:** [github.com/Sajadh92/DynamicWhere.ex](https://github.com/Sajadh92/DynamicWhere.ex)
- **Issues:** [github.com/Sajadh92/DynamicWhere.ex/issues](https://github.com/Sajadh92/DynamicWhere.ex/issues)

---

## License

[MIT](https://github.com/Sajadh92/DynamicWhere.ex/blob/master/LICENSE) — **Free Forever.**

Free for commercial and personal use, forever. No license acceptance required, no attribution beyond keeping the copyright notice, no restrictions on redistribution.
