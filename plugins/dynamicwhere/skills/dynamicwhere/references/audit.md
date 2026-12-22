<!-- Generated from llms.txt section 22 by build/skill/generate.mjs. Do not edit. -->

## 22. Audit

```
IDwAuditSink                                        interface, DynamicWhere.ex.Policies.Audit
  ValueTask WriteAsync(DwAuditEvent auditEvent, CancellationToken ct = default);

DwAuditEvent                                        sealed class
  DwAuditEvent(DateTimeOffset occurredAt, string entityType, string fieldPath, PolicyFeature feature,
               PolicyEffect effect, IReadOnlyList<DwSubject> subjects, string? purpose, DwTier tier, bool dryRun)
  DwAuditEvent(DateTimeOffset occurredAt, string entityType, string fieldPath, PolicyFeature feature,
               PolicyEffect effect, IReadOnlyList<DwSubject> subjects, string? purpose, DwTier tier, bool dryRun,
               PolicyErrorCode? errorCode)                                                             3.1.0
      both: blank entityType or fieldPath → ArgumentException; null subjects → ArgumentNullException
  OccurredAt  : DateTimeOffset               UTC, when recorded
  EntityType  : string                       Type.FullName
  FieldPath   : string                       canonical path, never the alias typed; for a refusal, see below
  Feature     : PolicyFeature                the single use: Where, Select, Order, Group, Aggregate, Segment or Join;
                                             for a refusal, the refusal's Feature
  Effect      : PolicyEffect                 the policy's effect for that feature, whether or not the query then ran;
                                             Deny for a refusal
  Subjects    : IReadOnlyList<DwSubject>     the context's subjects
  Purpose     : string?                      DwPolicyContext.Purpose
  Tier        : DwTier
  DryRun      : bool                         false for a refusal
  ErrorCode   : PolicyErrorCode?             3.1.0. The refusal an event records; null for a use of an audited field
  ToString()  "<OccurredAt:O> <EntityType>.<FieldPath> <Feature> <Effect> <ErrorCode> [<subjects>]"
              the code only when not null, the subjects only when there are any
```

- An event is recorded each time a guarded query resolves a field for a feature in the field's audited set.
  - `[DwAudit]` defaults to `PolicyFeature.All`; rules can add features.
  - One event per reference: a field in a condition and in an order gives two events.
  - A field the type's `DefaultOrder` adds is a use too (3.1.0): audited for `Order`, it is recorded as an `Order`
    use, `Effect` `Allow`, each time a guarded query orders by it, as a caller's own order is. A dry run keeps a
    default field that enforcement would leave out, so it records that one too, with its `Order` effect (`Deny` for a
    field the caller may not order by) and `DryRun` true.
- An audited member the rows hand back where no path of the policy names it is recorded once the rows show it
  (3.3.0). The gate records by path before the query runs, and a member only a subtype of the row's type
  declares, or one past the four segments the attribute walk reads, has no path it could ask about, so it came
  back inside a row or a navigation kept whole with nothing written down. The outbound walk's second pass
  (section 18) reports each one and the terminal records it.
  - One `DwAuditEvent` per path per query, not per row. `Feature` `Select`; `Effect` `Mask` where the member is
    transformed as well, `Allow` otherwise; `EntityType` the queried type's `FullName`; `FieldPath` the path
    through the rows, such as `B.C.D.E.Five`, or `Hidden` for a subtype's member at the root.
  - Only a member its own `[DwAudit]` audits for Select, and only where the projection carries it. A member the
    declared types hold within four segments is the gate's, and so is a path the projection spells out however
    long it is, so neither is recorded twice.
  - Recorded in a dry run too, as every audited use is, and read only by a resolver that reads attributes.
  - At `Caps.MaxAuditEvents` it fails closed as the gate does, and the rows are withheld: under `Strict` outside
    a dry run the clause's own refusal, `FieldDeniedForSelect` or `FieldDeniedForSegment` for a segment, with
    `FieldPath` `"*"`; otherwise `CapExceeded`, whose `SourceOrigin` reads
    `MaxAuditEvents cap (<n>) reached with the buffer undrained`. The trace records a `Denied` decision on the
    path first, and an `AuditRefusals` event records the path.
- Events are recorded whether the use was allowed, masked, dropped or denied, and in dry run too.
- Nothing is recorded for:
  - a `DefaultOrder` field left out for this caller, outside a dry run: the query does not order by it, and the
    caller never named it;
  - a projection the library synthesized, as an act of its own: since 3.3.0 every audited member it hands back
    is recorded for `Select` (section 14);
  - `PolicySimulator`;
  - `Explain`;
  - schema building.
- Events buffer on the context (`PendingAuditEvents`); the query path never calls a sink.
  - Drain once per request with `DwPolicy.DrainAuditAsync(context, sink)`. Undrained events are lost with the context.
- `Caps.MaxAuditEvents` bounds the undrained buffer.
  - The event that does not fit refuses the query, even in dry run: `CapExceeded` (9) with `SourceOrigin`
    containing `"MaxAuditEvents"`, and under `Strict` outside a dry run the clause's own field refusal with no
    origin at all (3.3.0).
  - Draining makes room again.
- A sink must throw when it fails to write. It is passed per call and never stored in options, so a scoped sink works.
- ASP.NET Core package: `app.UseDwPolicyAudit()` drains the context stored on `HttpContext.Features` to the `IDwAuditSink` registered in DI, after each response. The drain does not use the request's abort token: it has a budget of its own, thirty seconds (3.3.0, section 29).

### Refused queries — `DwPolicyOptions.AuditRefusals` (3.1.0)

`[DwAudit]` records uses. A caller probing for columns they may not read is refused at every guess, so a log of uses never shows the probe; this records the refusals.

- Off by default. When true, every `PolicyException` raised by a `PolicyQueryable<T>` method, terminal or composable, and the `PolicyContextNotPrepared` refusal of `ApplyPolicy(context)`, is written to the caller's buffer (`PendingAuditEvents`) and drains to `IDwAuditSink` through `DwPolicy.DrainAuditAsync` or the ASP.NET Core audit middleware, like `[DwAudit]` events.
  - It covers a refusal raised anywhere beneath the handle method: the gate, resolution, a store provider, a transform.
- The event:
  - `EntityType` = the queried type's `FullName`; `Effect` = `Deny`; `DryRun` = false; `ErrorCode` = the refusal's code;
  - `Feature` and `Tier` = the refusal's own, so a store provider's refusal reports `All` and `Strict`;
  - `Subjects` and `Purpose` = the context's;
  - `FieldPath` = the field the refusal was about, as its canonical path, in both tiers. A `FieldDeniedFor*`, `OperatorNotAllowed` or `RequiredFilterMissing` refusal, a `CapExceeded` refusal from `MaxNavigationDepth`, the audit buffer's refusal whichever code it carries, and `MissingContextValue`, which records the scoped field, are all recorded under the path although the refusal itself named the caller's alias or, under `Strict`, said `"*"`. A name that matches nothing (`Strict`) is recorded as the caller sent it, trimmed and with empty segments dropped. Every other refusal records its own `FieldPath` (section 30): `"*"` for a whole-request refusal such as `QueryStringDenied`, `QueryCostExceeded`, `SelectsRefused` (3.5.0), a cap on the request's size or `ApplyPolicy`'s `PolicyContextNotPrepared`; the entity's short type name for a store provider's refusal; the name as written for `AmbiguousFieldName`.
  - The recorded path is cut to its first 256 characters followed by `…` (3.1.0). Then every character in Unicode category Control (Cc), Format (Cf), Line Separator (Zl) or Paragraph Separator (Zp), and since 3.9.0 a surrogate with no other half, is written as `\u` and four lowercase hex digits: a line feed as `\u000a`, U+2028 as `\u2028`, U+202E as `\u202e`. A character outside the Basic Multilingual Plane is judged whole, and both halves of its surrogate pair are escaped. A name that matches nothing is text the caller wrote: a line break in it would forge a second entry in a log written one event per line, a format character such as U+202E would reverse the text after it without showing itself, and a name a megabyte long would be kept whole.
- Written at most once per refusal, from an exception filter: the refusal is never changed, caught or swallowed.
- A full buffer (`Caps.MaxAuditEvents`) records nothing, and the original refusal is still thrown.
- Not written:
  - what dry run only records: it throws nothing there, so there is no refusal. A refusal dry run still throws (section 17) is written, with `DryRun` false;
  - a refusal with no guarded context, such as `PolicyRequired` on an unguarded read of a `RequirePolicy` type;
  - a `PolicySimulator` refusal, which runs on a copy of the context.
- Off by default because it changes what reaches a sink: a sink registered for `[DwAudit]` starts receiving events with an `ErrorCode`, and a deployment with no sink is warned by the ASP.NET Core audit middleware on every refused request.

---

