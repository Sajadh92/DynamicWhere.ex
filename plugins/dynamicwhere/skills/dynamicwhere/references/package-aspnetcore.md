<!-- Generated from llms.txt section 29 by build/skill/generate.mjs. Do not edit. -->

## 29. ASP.NET Core package — DynamicWhere.ex.Policies.AspNetCore

```
net6.0   dependencies: DynamicWhere.ex 3.8.0, FrameworkReference Microsoft.AspNetCore.App
namespace DynamicWhere.ex.Policies.AspNetCore
```

### MapDwPolicyAdmin

```
static IEndpointRouteBuilder MapDwPolicyAdmin(this IEndpointRouteBuilder endpoints,
                                              Action<DwPolicyAdminOptions>? configure = null)
DwPolicyAdminOptions
  string          RoutePrefix = "/dw-policies"    trailing '/' trimmed
  string?         ReadPolicy                      authorization policy: schema, GET rules, explain, simulate, health
  string?         WritePolicy                     authorization policy: POST rules, DELETE rules
  bool            AllowAnonymousAccess = false    true: all seven routes, writes included, have no authorization
  DwClaimsOptions Claims { get; }                 builds the caller for schema, explain and simulate
```
- **Validation** happens at the call, before any route is added:
  - A blank `RoutePrefix` throws `InvalidOperationException`.
  - A blank `ReadPolicy` or `WritePolicy` throws `InvalidOperationException` unless `AllowAnonymousAccess = true`. So calling it with no `configure` throws.
  - A null `endpoints` throws `ArgumentNullException`.
- **Authorization:** the host registers both policy names with `AddAuthorization` and runs authentication and authorization middleware. A caller that fails a policy gets 403.
- **Routes** are mapped one by one with the prefix concatenated; there is no `MapGroup`. It returns the builder, not a convention builder.
- **DI, per request:**
  - GET /rules needs `IDwPolicyStore`; POST and DELETE need `IDwPolicyWritableStore`. A missing registration gives 501.
  - Register the instance your provider reads under both types.
- **Global state:** everything else comes from the static `DwPolicy` (`Options.Entities`, `Resolver`, `StoreProviders`). Only exposed entities can be asked about.
- **JSON:**
  - Handler error bodies are `{ "error": "message" }`, and property names are camelCase.
  - The library registers no JSON enum converter. Enum members inside schema fields and a `Filter` follow the host's minimal-API JSON options; with default options the test suite posts `Filter` enums as numbers.
- **The caller:** schema, explain and simulate build the caller from the request principal via `http.GetPolicyContextAsync(options.Claims)`. There is no parameter to impersonate another caller.
  - With `Claims.AllowAnonymous = false`, an unauthenticated principal throws `InvalidOperationException` there, unhandled.
  - A host that authorizes without authenticating must set `Claims.AllowAnonymous = true`.

### Endpoints

```
Method  Route                      Policy  Body             Success               Handler statuses
POST    {prefix}/schema            Read    SchemaRequest    200 schema            400, 404
GET     {prefix}/rules?subject=    Read    —                200 [rule]            501
POST    {prefix}/rules             Write   RuleRequest      200 rule              400, 501
DELETE  {prefix}/rules/{id:guid}   Write   —                204                   501
POST    {prefix}/explain           Read    ExplainRequest   200 [explanation]     400, 404
POST    {prefix}/simulate          Read    SimulateRequest  200 simulation        400, 404
GET     {prefix}/health            Read    —                200 health            503 (same body)
```
- An unmapped verb gives 405, a non-GUID id gives 404 (route constraint), and a body that is not JSON gives 400.
- These propagate unhandled:
  - the anonymous-principal `InvalidOperationException`;
  - a `PolicyException` such as `StoreUnavailable` from schema or explain (`PolicyException` derives from `LogicException`, not `ArgumentException`);
  - exceptions from the store's own `UpsertAsync` or `DeleteAsync`, and store I/O errors.

```
SchemaRequest(string? Entity, IReadOnlyList<string>? Paths = null, int? Depth = null)
ExplainRequest(string? Entity, string? Field, IReadOnlyList<string>? Paths = null, int? Depth = null)
SimulateRequest(string? Entity, Filter? Filter)
RuleRequest(Guid? Id, string? SubjectKind, string? SubjectKey, string? EntityType, string? FieldPath,
            string? Features, string? Effect, int Priority = 0, bool Enabled = true,
            DateTimeOffset? ValidFrom = null, DateTimeOffset? ValidTo = null,
            string? Purpose = null, string? Alias = null)
```

### POST /schema — `{ entity, paths?, depth? }`

- **`entity`:** an exposed type's public name (case-insensitive) or its exact `Type.FullName`. An unknown type and an unexposed type both give 404 `No entity named '{entity}'.`
- **`paths`:** navigation roots, as canonical names or aliases; several are allowed per request. It is a body list rather than a query string because a comma is legal inside an alias.
- **`depth`:** levels to walk from each root. Null means `Caps.SchemaDepth`. A value above the cap is clamped, not refused.
- **400:**
  - `depth` below 1,
  - a blank path,
  - a path with at least `MaxNavigationDepth` segments,
  - a path naming a value field the caller can see.
- **404:** a path naming nothing, or a value field the caller cannot see: `'{path}' is not a navigation of '{entity}'.`
```
{ entity, entityType, roots[], depth, maxDepth, truncated, refusesSelects, refusesJoins, refusesFrom,
  fields[ { path, name, parent, dataType, canWhere, canSelect, canOrder, canGroup, canAggregate, canSegment, canJoin,
            isMasked, allowedOperators, allowedValues, isRequiredInWhere, costWeight, label, description, group, order } ],
  nodes[  { path, name, parent, entity, depth, expanded, remainingDepth } ] }
```
- **Top-level fields:**
  - `depth` = the levels actually covered.
  - `maxDepth` = `Caps.MaxNavigationDepth`.
  - `truncated` = `MaxSchemaFields` cut the list short.
  - `refusesSelects` (3.5.0) = the entity declares `[DwEntity(RefuseSelects = true)]`, so its guarded queries refuse
    any `selects` and return whole rows. A field's `canSelect` is unchanged: it still says whether the value comes back.
  - `refusesJoins` (3.6.0) = the entity declares `[DwEntity(RefuseJoins = true)]`; `canJoin` is then false for every field.
  - `refusesFrom` (3.8.0) = the entity declares `[DwEntity(RefuseFrom = true)]`: a single-endpoint request may join it
    and may not name it as its `from`. A front end leaves it out of the list of tables to start from.
- **Field entries:** `name` = the alias, or the path. `parent` = the owning node's path, or null.
- **Node entries:**
  - `expanded` = its fields were described.
  - `remainingDepth` = further levels beneath it. 0 means nothing to open, and the value accounts for `SchemaCycleLimit`.
  - `entity` = the catalogue name, or null.
- A sealed-denied field, such as one marked `[DwDenied]`, is absent.

### GET /rules?subject=Kind[:Key]

- **Source:** reads the store directly (`LoadAsync`, or `LoadNarrowAsync([Key])` for `User`), not the provider's snapshot, so a write shows up at once.
- **What it lists:** enabled rules only, for exposed entity types only, in no order. Validity windows are not applied.
- **No `subject`:** every enabled broad rule. User rules need `subject=User:{key}`; `subject=User` alone returns `[]`.
- **`Kind` alone:** every rule of that kind. A key is compared after `NormalizeSubjectKey`. A kind that does not parse is treated as Custom.
```
rule = { id, subjectKind, subjectKey, level, entityType, fieldPath, features, effect, priority, enabled,
         validFrom, validTo, purpose, alias, allowedOperators, requiredOperators,
         facts: { label, description, group, order, allowedValues, cost, audit } | null,
         createdBy, createdAt, updatedBy, updatedAt }
```
- Enums appear as names and `subjectKey` as typed. `transform` and `forced` are not included.

### POST /rules — `RuleRequest`

```json
{ "id": null, "subjectKind": "Role", "subjectKey": "Support", "entityType": "MyApp.Models.Employee",
  "fieldPath": "Position", "features": "Select, Order", "effect": "Deny",
  "priority": 10, "enabled": true, "validFrom": null, "validTo": "2026-12-31T00:00:00Z",
  "purpose": null, "alias": null }
```
- **Enums** are names: `subjectKind` is Global|Tenant|Role|User|Custom, `features` is comma-separated flag names, `effect` is Allow|Mask|Deny. Digits, blanks or unknown names give 400.
- **`id`:** null creates a rule; an existing id replaces the whole rule.
- **What the body cannot carry:** a transform, operator lists, a forced predicate or facts. Write those with `IDwPolicyWritableStore.UpsertAsync(new PolicyRule(...))`.
- **Audit stamps:**
  - `createdBy` and `updatedBy` = `Identity.Name`, else the `ClaimTypes.NameIdentifier` claim, else `sub`.
  - `createdAt` and `updatedAt` = now.
  - All four are stamped on every POST, a replace included, and any values in the body are ignored.
- **400 `{error}`:** any `PolicyRule` refusal (`ArgumentException`, `FormatException`, `OverflowException`), or a sealed field. The sealed check runs only when `entityType` resolves through `DwPolicy.Options.Entities`.
- **200:** the stored rule, in the GET shape.
- **Refresh:** it does not refresh the provider. Enforcement sees the rule after the next watch message or version poll, or after a `RefreshAsync` call.

### DELETE /rules/{id}

- Returns 204 whether or not the rule existed, and 501 when no `IDwPolicyWritableStore` is registered.

### POST /explain — `{ entity, field?, paths?, depth? }`

- **`entity`, `paths`, `depth`:** same handling and same 400/404 as /schema.
- **With `field`:** matched against this caller's schema fields by `path` or `name`, case-insensitive, and returns a one-element array.
  - A field missing from that schema (misspelt, beyond depth, or denied and omitted) gives 404 `'{field}' is not a field of '{entity}' that this caller can use.`
- **Without `field`:** one entry per schema field.
```
[ { field, entityType, name, isSealed,
    features[ { feature, effect, decidedBy, level, attributionAmbiguous, tiedWith[], overrode[] } ] } ]
```
- **`features`:** 6 entries, one per feature. When nothing spoke, `effect` is Allow and `decidedBy` and `level` are null.
- **`isSealed`:** an attribute decided at least one feature absolutely.
- **Sources** render as `Rule {id} [Global|Kind:Key]`, or as the attribute's name with ` (sealed)` appended when it is sealed.
- **`attributionAmbiguous`:** `tiedWith` is non-empty, so `decidedBy` names one of several equal sources.

### POST /simulate — `{ entity, filter }`

- **Errors:**
  - 404 for an unknown entity.
  - 400 `A filter is required.`
  - 400 `{error}` when core validation rejects the filter (a `LogicException`, for example a select naming a property the type lacks).
  - Under the Strict tier, outside dry run, a name the type lacks is a policy refusal instead (3.1.0): 200 with `wouldRun: false`, `refusal.field` `"*"`, `refusal.reason` null, and the trace naming it.
- **Strict refusals (3.1.0):** `refusal.field` is `"*"` for codes 1–6 and `CapExceeded`, and `refusal.reason` is null for codes 1–6, as on the `PolicyException` (section 30). The `trace` still names the field and the reason.
- **No side effects:** nothing executes and nothing is audited; it runs on a copy of the caller's context.
```
{ wouldRun, filter: Filter | null,
  refusal: { code, field, feature, reason } | null,       code = PolicyErrorCode name; reason = SourceOrigin
  trace[ { field, feature, action, reason } ] }
```
- **A policy refusal** is 200 with `wouldRun: false` and `filter: null`.
  - A filter with `selects` for an entity declaring `[DwEntity(RefuseSelects = true)]` (3.5.0), once its names are
    gated as the query gates them: `refusal` `{ code: "SelectsRefused", field: "*", feature: "Select",
    reason: "DwEntityAttribute(RefuseSelects = true)" }`, and a `trace` entry with the same field, feature and reason
    and `action` `Denied`. In both tiers.
- **Otherwise** `filter` is the sanitized copy: denied parts dropped, predicates injected, names made canonical, and, when it sent no orders, the type's `DefaultOrder` added (3.1.0).

### GET /health

```
{ healthy, configured, tier, dryRun, maxSnapshotAge,
  stores[ { version, loadedAt, ageSeconds, degraded, lastError } ] }       lastError = exception message, or null
```
- `healthy` = no store provider is configured, or none is degraded. It returns 200 when healthy and 503 with the same body when not.
- An `ageSeconds` above `maxSnapshotAge` does not make it unhealthy.

### ClaimsPrincipal to context

```
static class DwClaimsAdapter
  static ValueTask<DwPolicyContext> CreateContextAsync(ClaimsPrincipal principal, DwClaimsOptions options, CancellationToken ct = default)
  static DwPolicyContext FromClaims(ClaimsPrincipal principal, DwClaimsOptions options)            not prepared
static ValueTask<DwPolicyContext> ToPolicyContextAsync(this ClaimsPrincipal principal, DwClaimsOptions options,
                                                       CancellationToken ct = default)            ClaimsPrincipalPolicyExtensions
static ValueTask<DwPolicyContext> GetPolicyContextAsync(this HttpContext http, DwClaimsOptions options)     DwPolicyHttpContextExtensions

DwClaimsOptions
  IList<string>                      UserClaimTypes   = { ClaimTypes.NameIdentifier, "sub" }
  IList<string>                      RoleClaimTypes   = { ClaimTypes.Role, "role", "roles" }
  IList<string>                      TenantClaimTypes = { "tenant", "tenant_id", "tid" }
  IDictionary<string, DwSubjectKind> SubjectClaimTypes     claim type -> kind; empty; keys case-insensitive
  IDictionary<string, string>        ValueClaimTypes       context key -> claim type; empty; keys case-insensitive
  bool                               AllowAnonymous = false
  string?                            Purpose        = null           copied to DwPolicyContext.Purpose, which stores
                                                                     it trimmed (3.4.0); a constant, never a claim
```
- **Two builders:** `CreateContextAsync` is `FromClaims` followed by `DwPolicy.PrepareAsync`. A `FromClaims` context is unprepared, and since 3.1.0 `ApplyPolicy(context)` refuses it with `PolicyContextNotPrepared` whether or not a store is configured: prepare it before querying, or use `CreateContextAsync`. `FromClaims` is for adding to the context before preparing it.
- **Refusals:**
  - A null principal or options throws `ArgumentNullException`.
  - If `Identity.IsAuthenticated` is not true and `AllowAnonymous` is false, it throws `InvalidOperationException`.
  - With `AllowAnonymous = true`, an unauthenticated principal's claims are still read.
- **Subjects:** every claim of every listed type becomes a subject, so a caller keeps all their roles, not just the first. Blank values are skipped and duplicates (case-insensitive) collapse.
- **`ValueClaimTypes`:** the first claim of the mapped type becomes `WithValue(key, value)`. A missing claim leaves the key absent, and a forced predicate that reads it refuses with `MissingContextValue`.
- **`GetPolicyContextAsync`:**
  - Builds the context from `http.User`, prepares it with `http.RequestAborted`, and stores it with `http.Features.Set`.
  - Later calls in the same request return that same instance and ignore `options`.

### Audit middleware

```
app.UseDwPolicyAudit();                    static IApplicationBuilder UseDwPolicyAudit(this IApplicationBuilder app)
new DwPolicyAuditMiddleware(RequestDelegate next, ILogger<DwPolicyAuditMiddleware>? log = null)   Task InvokeAsync(HttpContext http)
```
- **When it runs:** after the rest of the pipeline, in a `finally`, so also when the request threw. It then drains the request's pending audit events.
- **How long it has:** the drain does not use the request's abort token. It has a budget of its own, thirty seconds, which the caller cannot cancel and a hung sink cannot outlast (3.3.0). A client that closed the connection, as the rows arrived or the moment they had, used to cancel the write that follows the response: the sink threw, the middleware logged it, and the events went with the context — an audited read with nothing written down, for the price of a socket.
- **Which context:** only the `DwPolicyContext` in `http.Features`, which `GetPolicyContextAsync` stores there. For a context you built yourself, call `http.Features.Set(context)`. With no context or no pending events it does nothing.
- **Sink:** `IDwAuditSink`, resolved from `RequestServices` (so a scoped sink works), written through `DwPolicy.DrainAuditAsync`.
- **Failures:**
  - No sink registered: logs a warning and discards the events. The warning ends "Register one, or stop recording them: remove [DwAudit] from the fields that produced them, or turn off DwPolicyOptions.AuditRefusals." (3.1.0).
  - A throwing sink: logs an error and does not rethrow. The unwritten events stay on the context and are lost with the request.
  - A sink that does not finish inside the thirty-second budget is cancelled, and the cancellation is logged and dropped the same way (3.3.0).
  - The request's own exception is never replaced.
- **Events:** the middleware records nothing itself. Events come from audited fields (`[DwAudit]`, or a rule's `facts.audit`), one `DwAuditEvent` per use, and, with `DwPolicyOptions.AuditRefusals` (3.1.0), one per refused guarded query, with `OccurredAt EntityType FieldPath Feature Effect Subjects Purpose Tier DryRun ErrorCode`.
- **Placement:** register it before anything that touches audited fields. The source recommends placing it before authentication and routing.

---

