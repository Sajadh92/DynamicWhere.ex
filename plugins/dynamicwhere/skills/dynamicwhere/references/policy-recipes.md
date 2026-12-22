<!-- Generated from llms.txt section 31 by build/skill/generate.mjs. Do not edit. -->

## 31. Policy recipes and inference channels

### Recipes

- **Tenant boundary:**
  - `[DwForceWhere(Operator.Equal, ContextValue = "TenantId")]` on the column.
  - `.WithValue("TenantId", tenantId)` on the context.
  - `[DwEntity(RequirePolicy = true)]` on the class.
  - Optionally `[DwNoWhere]` on the column.

  Every query becomes `(caller's group) AND TenantId = x`; a missing value throws `MissingContextValue`.
- **One tenant or none** (3.1.0), such as a system role no institution owns:
  `[DwForceWhere(Operator.Equal, ContextValue = "TenantId", AllowNull = true)]` on `int? InstitutionId`.
  Every query becomes `(caller's group) AND (InstitutionId = x OR InstitutionId IS NULL)`; a missing value
  still throws `MissingContextValue`.
- **Soft delete:** `[DwForceWhere(Operator.Equal, Value = "false")]` on `IsDeleted`, or
  `[DwForceWhere(Operator.IsNull)]` on `DeletedAt`.
- **Confirm an identifier, never search or read it** (support agent):
  `[DwOperators(Allow = new[] { Operator.Equal, Operator.In })]` +
  `[DwMask(MaskStrategy.Partial, KeepEnd = 4)]` + `[DwNoOrder]`.
  - The output is `************4242`, and an exact-value filter still matches.
  - Without `[DwOperators]`, `StartsWith` plus `TotalCount` sweeps the values.
  - Without `[DwMask]`, the value is returned.
  - Without `[DwNoOrder]`, sorting ranks the real values.
- **Bands, never values** (analyst):
  `[DwGeneralize(GeneralizeMode.Round, Step = 5000, AllowAggregate = true, MinGroupSize = 5)]` +
  `[DwNoOrder]`. Values come back rounded, and aggregates only for groups of 5 or more.
- **Join separately run exports on a hidden, high-entropy ID:** `[DwMask(MaskStrategy.Hash)]` +
  `[DwNoOrder]`, with the same `HashSalt` (16+ characters) in every pipeline. No shared store is needed.
  Whoever holds the salt can recompute every digest.
- **Low-entropy regulated ID with a right to erasure:** `[DwMask(MaskStrategy.Tokenize)]` + `[DwNoOrder]`
  + a durable vault. To erase, delete the vault entry at `DwToken.KeyFor(scope, value)`, where the scope
  is `TokenScope` or the field path — or, where the vault holds a key, at
  `DwToken.KeyFor(scope, value, key)` (3.3.0), which only a holder of the key can compute. A vault that has
  not retired its unkeyed mappings may still hold one for the value; delete both.
- **One subject across entities:** give every tokenized member that must match the same explicit
  `TokenScope`, e.g. `"patient-id"`.
- **Different visibility per role:**
  - `[DwDenied]` (sealed) for what no rule may ever grant.
  - `[DwMask(..., Overridable = true)]` lets a role rule decide Select and replace the mask stage with
    another stage, but never remove it.
  - To show one role the raw value, use `[DwMutate(typeof(T))]` and check
    `context.Policy.Identities(DwSubjectKind.Role)`.
- **Caller's own names and a filter UI:** `[DwAlias("customer_name")]` +
  `[DwDescribe(Label = "Customer", Group = "Identity", Order = 1)]` +
  `[DwAllowedValues("Active", "Suspended", "Closed")]`.
- **Refuse unscoped scans, allow scoped ones:** `[DwRequireWhere]` on `Department`.
- **Expensive, sensitive field:** `[DwCost(10)]` + `[DwAudit(PolicyFeature.Select | PolicyFeature.Where)]`.
- **An export larger than a screen's page** (3.4.0):
  `options.Caps.Purposes["excel"] = new DwPageCaps { MaxPageSize = 10_000, DefaultPageSize = 10_000 }`, and
  `context.Purpose = "excel"` in the export endpoint alone. The screens keep their page; the export reads every match
  up to 10,000 in one statement, and a page past that is refused. `TotalCount` above `Data.Count` says the file was
  cut short.
- **A value composed over two columns** (3.4.0): project it with an initializer,
  `Name = new LocalizedText { Ar = t.NameAr, En = t.NameEn }`, so `Name.Ar` and `Name.En` filter and sort on the
  columns. A constructor, `new LocalizedText(t.NameAr, t.NameEn)`, leaves every clause on them refused under
  `Strict`. `[DwNoWhere, DwNoOrder]` on the member refuses the value and its parts as filters and sorts and keeps
  them selectable.

```
This                        needs                              or else
any transform               [DwNoOrder]                        sorting ranks real values; paging reads them
AllowAggregate = true       a floor above 1                    a group of one returns the exact value
masked but filterable       [DwOperators]                      TotalCount counts matches without selecting
MaskStrategy.Hash           HashSalt of 16+ characters         MissingHashSalt
MaskStrategy.Tokenize       TokenVault                         MissingTokenVault
tokens that must match      one explicit TokenScope            the scope follows each field path
any policy                  [DwEntity(RequirePolicy = true)]   a DynamicWhere call without ApplyPolicy reads all
a purpose's page caps       the purpose set by the host        a caller picks its own caps and purpose-bound grants
a composed value's parts    an initializer, not a constructor  every clause on a part is refused under Strict
RefuseSelects (3.5.0)       RequirePolicy                      an unguarded query narrows the row as asked
RefuseJoins (3.6.0)         RequirePolicy                      an unguarded query joins the type as asked
RefuseFrom (3.8.0)          RequirePolicy                      an unguarded dictionary call names it as its root
RefuseFrom (3.8.0)          RefuseJoins, to close the table    a request rooted elsewhere joins it and reads its rows
a From dictionary (3.8.0)   ApplyPolicy on the dictionary      every key is a whole table for any caller
joinSources (3.6.0)         ApplyPolicy on the root            no cap, no key check and no mask on any joined source
```

### Inference channels

There are eleven. The first eight let a caller learn a value, or what the policy hides, without reading it;
**Forgotten guard**, **Empty store** and **An unrecorded read** are bypasses.

- **Set operations:** `EXCEPT` or `INTERSECT` rebuild a field that is denied for Select but allowed for
  Where, from set membership.
  - Strict refuses any Segment condition on a select-denied field with `FieldDeniedForSegment`.
  - `[DwDeny(PolicyFeature.Segment)]` refuses the field in any Segment, in both tiers.
- **Small-group aggregates:** `MAX`, `MIN` and `SUM` run on real values, so a group of one returns the
  exact value. Transformed fields are not aggregatable without `AllowAggregate`, and the group floor
  (default 5) removes small groups.
- **TotalCount:** a filter on a protected field counts matches without selecting it. This is inherent to
  allowing Where; restrict the field with `[DwOperators(Allow = new[] { Operator.Equal, Operator.In })]`.
- **Sort plus paging:** ordering by a masked field ranks real values, and range filters converge on them.
  Use `[DwNoOrder]`; `ValidateModel` warns about every transformed field that can still be sorted.
- **getQueryString:** the SQL names denied columns and the injected predicates. Strict throws
  `QueryStringDenied`; Convenience returns the SQL.
  - The trace on a result names the same things: `result.Policy` lists the fields a policy dropped, the
    attribute or rule that sealed each one, and every injected predicate, and an API that serializes the
    result sends it on. Strict leaves it off unless `IncludeTraceInResult = true`; Convenience returns it (3.1.0).
- **The audit cap:** a buffer at `MaxAuditEvents` refuses the next audited use. Until 3.3.0 that refusal carried
  `CapExceeded` and an origin naming the cap, while an unknown name — never audited, so never reaching the cap —
  carried the ordinary field refusal. Under `Strict` outside a dry run the cap now refuses with the clause's own
  field refusal, so the two cannot be told apart; `Convenience` and a dry run still answer `CapExceeded`.
- **The navigation cap on an aliased name:** `MaxNavigationDepth` counts the canonical path, so an alias the caller
  wrote as one token was refused with the cap's own code and an origin stating that path's depth, where a name
  matching nothing got the clause's refusal. Under `Strict` outside a dry run such a name is refused as an unknown
  name is (3.3.0); a caller who wrote the path themselves still meets the cap.
- **A refusal that names a field:** four did under `Strict` until 3.3.0 — an ambiguous name, an ambiguous grouping
  key, a clause that cannot be transformed, and a deployment with no hash salt or token vault. An ambiguous name is
  now refused as an unknown name is; the grouping key, the hash salt and the token vault name the clause and carry
  no origin, and the clause that cannot be transformed names the clause and keeps an origin naming the method and
  what to call instead, never a field. `Convenience` and a dry run, either switch, are unchanged, and
  `AuditRefusals` still records the real field for all four.
- **An unrecorded read:** until 3.3.0 `[DwAudit]` recorded only a field the request named, so a caller sending no
  `Selects` received every audited member of the row with nothing written down. Every audited member a projection
  the caller did not name hands back is recorded for `Select` now, one event per query.
- **Which fields exist:** Convenience answers a name that matches nothing with `ConditionMustHasValidFieldName`
  and a denied field with a refusal that names it and its source, so a caller can map the hidden columns one
  guess at a time. Strict answers both alike, with the clause's `FieldDeniedFor*` code, `FieldPath` `"*"` and
  no source (3.1.0), and closes the side doors too: inside a `Segment` every field refusal is
  `FieldDeniedForSegment`, a name padded with dots is normalized as a real path is, `MaxQueryCost` is checked
  after the gates so a `[DwCost]` weight cannot set a hidden field apart, and `MissingContextValue` names
  neither the scope's column nor its context key (section 17).
- **Forgotten guard:** a code path that never calls `ApplyPolicy` reads everything. Use
  `[DwEntity(RequirePolicy = true)]`, which covers only DynamicWhere.ex extension methods.
- **Empty store:** a store with no rules still leaves every attribute enforcing.
- **Not closed by anything:** under `Hash` or `Tokenize`, a caller who can write a chosen value and read it
  back learns its stand-in. Use `Fixed`, `Null` or a denial when the column need not group or join.

Posture:
- Use `Strict` unless callers need `getQueryString`.
- Keep the default floor.
- Prefer `Tokenize` with a durable vault over `Hash`.
- Run `DwPolicy.ValidateModel` at startup and treat its warnings as a checklist.
- Put `[DwEntity(RequirePolicy = true)]` on sensitive types.
- Restrict operators rather than allowing free filtering on protected fields.

---

