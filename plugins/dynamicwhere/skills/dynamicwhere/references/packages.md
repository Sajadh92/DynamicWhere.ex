<!-- Generated from llms.txt section 1 by build/skill/generate.mjs. Do not edit. -->

## 1. Packages, dependencies, namespaces

Four packages, always the same version. All target `net6.0` and run on .NET 6–10.

```
DynamicWhere.ex                               the query engine, policies, token vault interface, cache
  Microsoft.EntityFrameworkCore                         6.0.22
  System.Linq.Dynamic.Core                              1.6.7
  Microsoft.Extensions.Caching.Memory                   6.0.2    (3.3.0)
  Microsoft.Extensions.Configuration.Abstractions       6.0.0
  Microsoft.Extensions.Configuration.Binder             6.0.0
  Microsoft.Extensions.DependencyInjection.Abstractions  6.0.0

DynamicWhere.ex.Policies.Redis                RedisPolicyStore, RedisTokenVault
  StackExchange.Redis                                   2.8.24

DynamicWhere.ex.Policies.EntityFrameworkCore  EfPolicyStore, EfTokenVault, DwPolicyDbContext + configurations
  Microsoft.EntityFrameworkCore.Relational              6.0.22

DynamicWhere.ex.Policies.AspNetCore           MapDwPolicyAdmin, claims adapter, audit middleware
  FrameworkReference Microsoft.AspNetCore.App
```

- `Microsoft.Extensions.Caching.Memory` is named for its patched version (3.3.0); the library does not use it
  directly. EF Core 6.0.22 asks for 6.0.1 or later, and 6.0.1 is the last version open to CVE-2024-43483
  (GHSA-qj66-m88j-hmgj), so a host on the EF Core 6 floor resolved a vulnerable version through all four packages.
  Naming 6.0.2 raises that floor for all four. A host on EF Core 8 or later already resolves a newer one and sees
  no change.
- The engine parses every expression it builds with its own `ParsingConfig`: System.Linq.Dynamic.Core's defaults
  with `AreContextKeywordsEnabled = false`. It does not read `ParsingConfig.Default` (since 3.1.0), so a change a host
  makes there does not reach DynamicWhere queries.
- `TextMatching.ILike` (3.5.0, section 4) translates through `Npgsql.EntityFrameworkCore.PostgreSQL`, which the host
  references for its own provider. No package depends on it: `DwText.Configure` finds it by name, and refuses to
  start without it.

Namespace of every public type:

```
DynamicWhere.ex.Source                    Extension (all core extension methods), DwDates, DwDateOptions (date formats, 3.1.0; UtcDateTime, 3.9.0)
                                          JoinedQuery<T> (a joined chain, 3.7.0)
                                          DwText, DwTextOptions (case-insensitive matching, 3.5.0)
DynamicWhere.ex.Classes.Core              JoinBy JoinCondition (3.6.0) Condition ConditionGroup GroupBy AggregateBy
                                          OrderBy PageBy ConditionSet
DynamicWhere.ex.Classes.Complex           Filter Summary Segment
DynamicWhere.ex.Classes.Result            FilterResult<T> SummaryResult SegmentResult<T>
DynamicWhere.ex.Enums                     JoinType (3.6.0) DataType Operator Connector Aggregator Direction
                                          Intersection TextMatching (3.5.0)
DynamicWhere.ex.Exceptions                LogicException PolicyException

DynamicWhere.ex.Policies.Source           PolicyExtensions (ApplyPolicy) PolicyQueryable<T> PolicyJoinedQuery<T> (3.7.0)
                                          PolicySources (named sources under a policy, 3.8.0)
DynamicWhere.ex.Policies.Config           DwPolicy DwPolicyOptions DwCaps DwPolicyConfiguration (AddDwPolicies, Bind)
                                          DwPurposeCaps DwPageCaps (3.4.0)
DynamicWhere.ex.Policies.Context          DwPolicyContext DwSubject
DynamicWhere.ex.Policies.Attributes       DwPolicyAttribute and the 22 Dw*Attribute types
DynamicWhere.ex.Policies.Enums            PolicyFeature PolicyEffect PolicyAction PolicyLevel PolicyErrorCode
                                          MaskStrategy GeneralizeMode DatePart DwTier DwSubjectKind StoreFailureMode
DynamicWhere.ex.Policies.Masking          IValueTransformer DwTransformContext
DynamicWhere.ex.Policies.Tokens           IDwTokenVault InMemoryTokenVault DwToken
DynamicWhere.ex.Policies.Audit            IDwAuditSink DwAuditEvent
DynamicWhere.ex.Policies.Discovery        DwEntityCatalog PolicySchemaBuilder PolicySchema PolicySchemaField
                                          PolicySchemaNode PolicySchemaRequest PolicySimulator PolicySimulation<TClause>
DynamicWhere.ex.Policies.Resolution       IDwPolicyProvider AttributePolicyProvider StorePolicyProvider PolicyResolver
DynamicWhere.ex.Policies.Storage          IDwPolicyStore IDwPolicyWritableStore IDwPolicyRefresher InMemoryPolicyStore
                                          PolicyRule PolicyRuleDocument PolicyPayload RuleDetail SealedFields
                                          StoreSnapshot NarrowZone
DynamicWhere.ex.Policies.DTOs             PolicyTrace PolicyDecision PolicyExplanation FeatureExplanation FieldPolicy
                                          FieldFacts ForcedPredicate PolicyFragment PolicySource TypePolicy
                                          ValueTransform TransformStage TransformKind MutateStage GeneralizeStage
                                          FormatStage MaskStage TruncateStage DefaultStage
DynamicWhere.ex.Policies.Validation       PolicyModelValidator PolicyModelReport

DynamicWhere.ex.Optimization.Cache.Source CacheExpose
DynamicWhere.ex.Optimization.Cache.Config CacheOptions
DynamicWhere.ex.Optimization.Cache.Enums  CacheEvictionStrategy CacheMemoryType
DynamicWhere.ex.Optimization.Cache.DTOs   CacheStatistics CacheMemoryUsage CacheConfiguration
                                          CachePerformanceEvaluation CacheMonitoringSession
DynamicWhere.ex.Optimization.Cache.Input  AccessTrackingInput<TKey> CacheFullCheckInput HealthAlertsInput MemoryCalculationInput
DynamicWhere.ex.Optimization.Cache.Output CacheCounts CacheDatabases TrackingCounts

DynamicWhere.ex.Policies.Redis                (Redis package)       RedisPolicyStore RedisTokenVault
DynamicWhere.ex.Policies.EntityFrameworkCore  (EF Core package)     DwPolicyDbContext EfPolicyStore EfTokenVault
                                              DwPolicyRuleConfiguration DwPolicyTokenConfiguration
                                              DwPolicyVersionConfiguration DwPolicyRuleRecord DwPolicyTokenRecord
                                              DwPolicyVersionRecord
DynamicWhere.ex.Policies.AspNetCore           (ASP.NET Core package) DwPolicyEndpoints (MapDwPolicyAdmin)
                                              DwPolicyAdminOptions DwClaimsOptions DwClaimsAdapter
                                              ClaimsPrincipalPolicyExtensions DwPolicyHttpContextExtensions
                                              DwPolicyAuditMiddleware DwPolicyAuditMiddlewareExtensions
                                              SchemaRequest ExplainRequest SimulateRequest RuleRequest
```

The typical usings: `DynamicWhere.ex.Source`, `.Classes.Core`, `.Classes.Complex`, `.Classes.Result`, `.Enums`;
add `.Policies.Source` for `ApplyPolicy`, `.Policies.Config` for `AddDwPolicies`/`DwPolicy`,
`.Policies.Context` for `DwPolicyContext`, `.Policies.Attributes` and `.Policies.Enums` on entities.

---

