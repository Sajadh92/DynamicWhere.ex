<!-- Generated from llms.txt section 36 by build/skill/generate.mjs. Do not edit. -->

## 36. Dynamic `From` — Single-Endpoint Source Selection

`Filter.From`, `Summary.From`, and `Segment.From` (`string?`, copied by `Clone()`) let callers specify the root table/entity name when executing against an `IReadOnlyDictionary<string, IQueryable> sources`. Ignored on direct typed `IQueryable<T>` calls.

- **Unguarded (`DynamicWhere.ex.Source.Extension`)**: standalone `sources.From(string? from = null)` (returns `IQueryable`), plus `FilterDynamic`, `ToListDynamic`, `ToListAsyncDynamic`, `Summary`, `ToList(Summary)`, `ToListAsync(Summary)`, `ToListAsync(Segment)` (returns `SegmentResult<dynamic>`). Every shape method delegates to `sources.From(...)`. Resolves keys case-insensitively and trimmed; reuses `sources` as `joinSources` for dynamic joins; enforces `[DwEntity(RequirePolicy = true)]`.
- **Guarded (`sources.ApplyPolicy(ctx)` -> `PolicySources`)**: standalone `handle.From(string? from = null)` and same methods plus `LastTrace`, plus explicit `ApplyPolicy(sources, ctx, options, resolver)`. Delegates to `PolicyQueryable<T>` for full enforcement.
- **`DwPolicyOptions.RequireFrom` / `DefaultFrom`**: bindable options controlling whether `From` is required. When `From` is omitted and `RequireFrom` is `false`, falls back to `DefaultFrom` if set, or the sole entry when `sources.Count == 1`.
- **`[DwEntity(RefuseFrom = true)]`**: forbids selecting the entity as the root `From` table (still joinable unless `RefuseJoins = true`). Exposed on `PolicySchema.RefusesFrom`. `PolicyModelValidator` warns when set without `RequirePolicy = true`.
- **`DwPolicyOptions.RequireCatalogForFrom`**: bindable bool (default `false`). When `true`, only sources exposed in `DwPolicyOptions.Entities` under the matching name are accepted as `From`.
- **`PolicyErrorCode.FromSourceDenied` (27)**: thrown for `RefuseFrom = true`, unexposed source under `RequireCatalogForFrom`, or unlisted source under `DwTier.Strict` (all three use `FieldPath = "*"` under `Strict` to prevent enumeration; audited when `AuditRefusals = true`).
- **Core `LogicException` strings**: `FromMustHasValidSource`, `FromSource[{from}]NotFound`, `FromSource[{from}]ElementTypeMustBeReferenceType`.
- **`PolicySimulator`**: `Simulate(Filter/Summary/Segment, IReadOnlyDictionary<string, Type> fromSources, DwPolicyContext, DwPolicyOptions, PolicyResolver)`.

