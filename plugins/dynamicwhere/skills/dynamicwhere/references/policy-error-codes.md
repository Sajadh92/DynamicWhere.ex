<!-- Generated from llms.txt section 30 by build/skill/generate.mjs. Do not edit. -->

## 30. Policy error codes

```
PolicyException : LogicException                                   namespace DynamicWhere.ex.Exceptions
  PolicyException(PolicyErrorCode errorCode, string fieldPath, PolicyFeature feature, DwTier tier)
  ErrorCode     : PolicyErrorCode     branch on this
  Code          : string              ErrorCode.ToString(), for logs and JSON
  FieldPath     : string              the name the caller wrote; "*" for the whole request, including the
                                      PolicyContextNotPrepared ApplyPolicy raises; under the Strict tier "*" for
                                      codes 1–6, CapExceeded and MissingContextValue too (3.1.0), and for
                                      AmbiguousGroupKey, TransformRequiresMaterialization, MissingHashSalt and
                                      MissingTokenVault (3.3.0); "*" in both tiers for SelectsRefused
                                      (3.5.0); for FromSourceDenied (3.8.0) the source name the request sent,
                                      and "*" under the Strict tier outside a dry run; the entity's
                                      short type name for PolicyRequired, StoreUnavailable and a store provider's
                                      PolicyContextNotPrepared, except that a PolicyRequired raised by a
                                      dictionary method carries the source name the request sent, and one
                                      raised for a joined source the JoinBy.Target as written (3.8.0);
                                      the transformed paths joined by ", " for TransformRequiresMaterialization and
                                      AmbiguousGroupKey outside the Strict tier
  Feature       : PolicyFeature       None for ApplyPolicy's PolicyContextNotPrepared; All for a store provider's refusals
  Tier          : DwTier              the tier in force; always Strict for PolicyRequired, StoreUnavailable and a store
                                      provider's PolicyContextNotPrepared (ApplyPolicy's carries the configured tier)
  RuleId        : string? { init; }   the rule that decided, when exactly one source decided; null for codes 1–6
                                      under the Strict tier (3.1.0)
  SourceOrigin  : string? { init; }   the attribute, rule, cap or reason that decided, e.g.
                                      "MaxPageSize cap (1000), request had 1001"; null for codes 1–6 and
                                      MissingContextValue under the Strict tier (3.1.0), and for
                                      AmbiguousGroupKey, MissingHashSalt and MissingTokenVault (3.3.0).
                                      TransformRequiresMaterialization keeps its origin, which names the method
                                      and what to call instead, never a field. SelectsRefused (3.5.0) carries
                                      "DwEntityAttribute(RefuseSelects = true)" in both tiers. FromSourceDenied
                                      (3.8.0) carries "DwEntityAttribute(RefuseFrom = true)" or
                                      "DwPolicyOptions.RequireCatalogForFrom", and null under the Strict tier
                                      outside a dry run
  Message       "<Code>: field '<FieldPath>', feature '<Feature>', tier '<Tier>'."
```

`PolicyErrorCode` (namespace `DynamicWhere.ex.Policies.Enums`) numbers are fixed; new members are only appended.
A refusal throws from the method called on the guarded handle; the exception carries no trace (run the request
through `PolicySimulator` or in dry run to see the decisions).

```
#   Name                              Raised when                                                              In dry run
1   FieldDeniedForWhere               a Where, Having or Segment condition uses a field denied for Where        recorded
                                      (both tiers; under Strict a Segment condition gets code 6 instead)
2   FieldDeniedForSelect              Strict: a selected field, or a navigation with a denied field beneath     recorded
                                      it, is denied for Select; any tier: "a.b" when its key "a.Id" is denied
3   FieldDeniedForOrder               Strict: an order field is denied for Order (Convenience drops it)         recorded
4   FieldDeniedForGroup               a group field is denied for Group (both tiers)                            recorded
5   FieldDeniedForAggregate           an aggregate field is denied, or is transformed without AllowAggregate    recorded
                                      on every stage (both tiers)
6   FieldDeniedForSegment             a field denied for Segment is used in a Segment (both tiers); Strict:     recorded
                                      a Segment condition on a field the caller may not Select, and (3.1.0)
                                      every other field refusal inside a Segment, codes 1–5 included
7   AllSelectsDenied                  Convenience dropped every requested select (FieldPath "*")                recorded
8   OperatorNotAllowed                an operator outside the field's allowed set ([DwOperators], rules)        recorded
9   CapExceeded                       MaxPageSize (the declared purpose's, where DwCaps.Purposes has one,       recorded, except the
                                      3.4.0), MaxConditions, MaxConditionDepth, MaxConditionSets,               audit buffer: throws
                                      MaxConditionValues, MaxAggregates, MaxOrderFields or MaxNavigationDepth
                                      exceeded; or the context already holds MaxAuditEvents undrained events,
                                      which under Strict outside a dry run is refused as a field instead. The
                                      buffer is also reached on the way out, by an audited member no path names
                                      (3.3.0, section 22): the rows are withheld, FieldPath is the path under
                                      Convenience and "*" under Strict
10  PolicyRequired                    a DynamicWhere extension method called on a                               throws
                                      [DwEntity(RequirePolicy = true)] type outside ApplyPolicy
11  RequiredFilterMissing             a [DwRequireWhere] field has no AND-reachable condition using one of      recorded
                                      its operators
12  MissingContextValue               a [DwForceWhere] ContextValue key is absent or null in the context;       recorded
                                      under Strict FieldPath "*" and no SourceOrigin (3.1.0)
13  AmbiguousFieldName                a name could mean two fields: an alias equal to a path or another alias.  throws
                                      Convenience and dry run only: under Strict the name is refused as an
                                      unknown one, with the clause's own code (3.3.0)
14  QueryStringDenied                 Strict tier and getQueryString: true (FieldPath "*")                      recorded
15  AmbiguousGroupKey                 two summary rows share their key values once transformed; under Strict     throws
                                      FieldPath "*" and no SourceOrigin (3.3.0)
16  TransformRequiresMaterialization  SelectDynamic, FilterDynamic, Group or Summary on the guarded handle      throws
                                      for a type whose values are transformed on the way out for this caller:
                                      one the policy names a transformed path on, or (3.3.0) one a row of which
                                      can hold a member declaring a transform attribute anywhere in what the
                                      type can reach. Under Strict FieldPath is "*" rather than the transformed
                                      columns (3.3.0), and so it is in both tiers where the policy names no
                                      transformed path; the origin, which names the method and what to call
                                      instead, stays
17  StoreUnavailable                  a FailClosed store provider is degraded, or the context's pinned          throws
                                      snapshot is older than MaxSnapshotAge
18  PolicyContextNotPrepared          ApplyPolicy(ctx) sees a context that never went through PrepareAsync       throws
                                      (3.1.0, store or no store), a store provider sees one it never prepared,
                                      or one that gained a User subject after it was prepared
19  QueryCostExceeded                 the request's total field cost is above MaxQueryCost (FieldPath "*");     recorded
                                      under Strict checked after the field gates (3.1.0)
20  GroupTooSmall                     the caller used the reserved name "__dwGroupSize" as an alias, Having      throws
                                      field or order field. A small group never raises it: it is suppressed
21  MissingHashSalt                   MaskStrategy.Hash while DwPolicyOptions.HashSalt is empty; under Strict   throws
                                      FieldPath "*" and no SourceOrigin (3.3.0)
22  MissingTokenVault                 MaskStrategy.Tokenize while DwPolicyOptions.TokenVault is null; under      throws
                                      Strict FieldPath "*" and no SourceOrigin (3.3.0)
23  SelectsRefused                    a non-empty Selects for a [DwEntity(RefuseSelects = true)] type, once      recorded
                                      every name has been gated: a Filter terminal, ToListAsync(Segment), the
                                      composable Filter, FilterDynamic, Select or SelectDynamic, or the
                                      simulator (3.5.0). Both tiers; FieldPath "*", Feature Select, SourceOrigin
                                      "DwEntityAttribute(RefuseSelects = true)". Under Strict a denied or
                                      unknown name is refused first as code 2 (6 in a segment); under either
                                      tier a list whose every name was dropped is code 7. Null or empty
                                      Selects, and a synthesized projection, never raise it
24  FieldDeniedForJoin                a LeftField or RightField in JoinBy.On is denied for PolicyFeature.Join    recorded
                                      ([DwNoJoin], [DwDenied], rules), or under Strict names nothing (FieldPath "*")
25  JoinTargetDenied                  Strict tier: JoinBy.Target is absent from joinSources / DwEntityCatalog    recorded
                                      (FieldPath "*", anti-oracle parity with unexposed vs non-existent targets),
                                      or names an entry that is not an IQueryable<T> of its own row type (3.8.0),
                                      refused alike. Both tiers: the target's type declares
                                      [DwEntity(RefuseJoins = true)]; SourceOrigin names the attribute under
                                      Convenience and is null under Strict
26  JoinsRefused                      a non-empty Joins on a type declaring [DwEntity(RefuseJoins = true)]        recorded
                                      (3.6.0), after the caps. Both tiers; FieldPath "*", Feature Join, SourceOrigin
                                      "DwEntityAttribute(RefuseJoins = true)"
27  FromSourceDenied                  the From of a request run through PolicySources names a source it may not   recorded
                                      read as its root (3.8.0). Both tiers: the source's type declares
                                      [DwEntity(RefuseFrom = true)], or RequireCatalogForFrom is on and the
                                      catalogue does not expose it; FieldPath the name sent, SourceOrigin the
                                      attribute or the option. Strict tier, outside a dry run: also a name that
                                      matches no source, a From<T> of another row type and a listed source no
                                      request can run on, and all five alike with FieldPath "*" and no
                                      SourceOrigin, so the names cannot be listed. Feature None; Segment for a
                                      segment. A dry run reads the source; a name that matches none is then the
                                      LogicException FromSource[<from>]NotFound, and a source no request can
                                      run on FromSource[<from>]ElementTypeMustBeReferenceType
```

"recorded" means dry run writes a `Denied` decision to the trace and runs the query anyway.

`FromSourceDenied` (3.8.0) under the Strict tier names no source either: an unknown name, a source outside the
catalogue, a closed one, one of another row type and one no request can run on are one exception, with one message.
The trace and the refusal event keep the name and the reason (section 13).

Under the Strict tier (3.1.0) codes 1–6 name no field and no source, so a denied field, an alias and a name that
matches nothing on `T` answer with the same exception and the same message. Outside dry run, a condition, select,
order, group or aggregate path that matches nothing is refused with the code of its clause, as a `[DwDenied]` field
would be, instead of `ConditionMustHasValidFieldName`; inside a `Segment` every one of them is `FieldDeniedForSegment`.
`MissingContextValue` names no field and no source either. The trace keeps the field, and so does the refusal event
`AuditRefusals` writes (section 22). The Convenience tier still names the field, with `RuleId` and `SourceOrigin`.

The library maps nothing to HTTP. `PolicyException` derives from `LogicException`, so catch it first and keep
deployment faults apart from caller refusals:

```csharp
catch (PolicyException ex) when (ex.ErrorCode is PolicyErrorCode.StoreUnavailable
                                   or PolicyErrorCode.PolicyContextNotPrepared
                                   or PolicyErrorCode.MissingHashSalt
                                   or PolicyErrorCode.MissingTokenVault
                                   or PolicyErrorCode.PolicyRequired
                                   or PolicyErrorCode.TransformRequiresMaterialization)
{
    return Results.Problem(ex.Code, statusCode: 500);           // misconfiguration or a dependency is down
}
catch (PolicyException ex)
{
    return Results.Json(new { error = ex.Code, field = ex.FieldPath }, statusCode: 403);   // the policy refuses
}
catch (LogicException ex)
{
    return Results.BadRequest(new { error = ex.Message });      // malformed request: an error string of section 8
}
```

---

