<!-- Generated from llms.txt section 19 by build/skill/generate.mjs. Do not edit. -->

## 19. Group floor and transformed summaries

**The floor is on by default.** `Caps.MinGroupSize` ships at 5, so a guarded summary drops every group with fewer
than five rows, and nothing in the answer says a group was dropped. Right for anonymised reporting, surprising for
an operational count. `Caps.MinGroupSize = 1` switches it off, deliberately. An unguarded summary is never floored.

```
effective floor   = max(Caps.MinGroupSize, MinGroupSize of the chain of each AggregateBy.Field)
Caps.MinGroupSize   unset -> DwCaps.DefaultMinGroupSize = 5 (IsMinGroupSizeSet = false); 1 = no global floor
```

- The floor applies to every guarded `Summary` that has a `GroupBy`, once it is above 1, whether or not
  any field is transformed. Only aggregated fields raise it; grouping keys do not.
- It is added after gating and is not charged against cost:
  - `AggregateBy { Aggregator = Count, Alias = "__dwGroupSize" }` is appended.
  - `Having` becomes `And [ __dwGroupSize >= floor ]`, with the caller's `Having` as a subgroup.
- The database removes the small groups, so `Data`, `TotalCount` and `PageCount` cover only the groups
  that remain.
  - A summary whose every group is too small returns an empty `Data`, never an error.
  - The trace gets one decision: `__dwGroupSize`, `Aggregate`, `Dropped`,
    `"groups below the group floor of {floor} are excluded by the query"`.
- `ToList`/`ToListAsync(Summary)` return each row as an `ExpandoObject` without `__dwGroupSize` whenever
  the floor applied.
- Over `Joins` (3.6.0) the floor counts records, not rows: one person joined to twelve shifts is twelve rows and one
  salary. Measured for the root always, and for each joined source one of whose fields is aggregated, each against
  `max(Caps.MinGroupSize, the chains of its own aggregated fields)`; a group must reach every one of them.
  - The count is `CountDistinct` of the source's key, or the plain `Count` for a root no join repeats. A composite key is
    counted column by column, and a source with no key by up to four of its columns, and the largest is compared: the
    distinct values of a column never exceed the records, so a group can be hidden that was large enough and never the
    reverse.
  - The columns are `__dwGroupSize`, `__dwGroupSize1`, …, removed from the rows as the one is. Every name beginning
    `__dwGroupSize` is reserved in such a summary.
- The composable `Group(GroupBy)` and `Summary(...)` apply the floor as well, and project the column back out,
  so no caller receives the library's own count. `Group` reaches the floor by running the summary pipeline.
- `GroupTooSmall` means the caller already used `"__dwGroupSize"` (case-insensitive) as an aggregate
  alias, a `Having` field or an `Orders` field. It throws in both tiers and in dry run. A small group never
  raises it.
  - The walk over `Having` that looks for the name reads a null `Conditions` or `SubConditionGroups` as an empty
    list (3.3.0). A request body sending `"conditions": null` or `"subConditionGroups": null` overwrites the
    list's initializer, and such a summary used to fail guarded with a `NullReferenceException` wherever the
    floor is on, which is the default, though it ran unguarded. It runs, and the floor still applies.
- Dry run adds the column without the predicate. Each group below the floor gets its own decision
  (`"a group of {n}, below the group floor of {floor}"`) and stays in `Data`.
- Transformed keys are handled in this order:
  - Groups form in SQL on real values, and small groups are removed.
  - Each transformed grouping-key column (named as the key path without dots) and each aliased aggregate
    of a transformed field gets the field's chain. `MAX(Age) = 41` with `Round, Step = 10` returns `40`.
  - If two rows now share the same values across the transformed keys, the query throws
    `AmbiguousGroupKey`, in both tiers and in dry run. `FieldPath` is the transformed key paths joined by
    `", "` and `Feature` is `Group` — under `Strict` outside a dry run it is `"*"` with no `SourceOrigin`
    (3.3.0), because the key's canonical path is the column behind the caller's alias.
- Only the transformed keys are compared. Grouping by `[Department, Salary]` with `Salary` rounded throws
  as soon as two departments share a rounded salary.

---

