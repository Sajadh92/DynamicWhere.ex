<!-- Generated from llms.txt section 33 by build/skill/generate.mjs. Do not edit. -->

## 33. Reflection cache

The cache is automatic; tuning it is optional. The query engine and the policy layer look up type
members through one static, thread-safe cache: every Filter, Segment and Summary validation and every
expression build. Nothing has to be registered or called. Without `CacheExpose.Configure` the defaults
apply.

- One cache per process, shared by every DbContext, request and thread.
- It starts empty and is never shared between app instances.
- `CacheExpose` is a static class, so there is nothing to inject.
- A lookup takes no lock and a hit allocates nothing (3.3.0). The configuration in force is read with one
  volatile read rather than locked and copied on every lookup; `GetCacheConfigOptions()` still returns a copy,
  because an instance a caller edited would be the one in force.

```
Store (CacheMemoryType)   Key              Value                              Holds
TypeProperties            Type             Dictionary<string, PropertyInfo>   public instance properties, keys OrdinalIgnoreCase
PropertyPath              (Type, string)   string                             raw path in, declared-casing path out; successes only
CollectionElementType     Type             Type?                              element type; null when not a recognized collection
```

- It holds only these three stores: no compiled expressions, no LINQ strings, no query results.
- The policy layer has its own static caches: attribute fragments per type, `[DwMutate]` transformer
  instances, and compiled getters and setters. `CacheOptions` does not size them, and `CacheExpose`
  neither reports nor clears them.
- A store is filled on the first lookup that misses. `WarmupCache` fills stores ahead of traffic.

```
DynamicWhere.ex.Optimization.Cache.Source    CacheExpose            every other class in this namespace is internal
DynamicWhere.ex.Optimization.Cache.Config    CacheOptions
DynamicWhere.ex.Optimization.Cache.Enums     CacheEvictionStrategy  CacheMemoryType
DynamicWhere.ex.Optimization.Cache.DTOs      CacheStatistics  CacheConfiguration  CacheMemoryUsage
                                             CachePerformanceEvaluation  CacheMonitoringSession
DynamicWhere.ex.Optimization.Cache.Input     HealthAlertsInput  CacheFullCheckInput  AccessTrackingInput<TKey>  MemoryCalculationInput
DynamicWhere.ex.Optimization.Cache.Output    CacheCounts  TrackingCounts  CacheDatabases
```

### Cache enums — verbatim

```
CacheEvictionStrategy   FIFO=0   LRU=1   LFU=2                              LRU is the default
CacheMemoryType         TypeProperties=0   PropertyPath=1   CollectionElementType=2
```

### CacheOptions

```
MaxCacheSize                int                     1000    > 0       cap per store, not in total
LeastUsedThreshold          int                     25      1–50      % of a store removed per eviction pass
MostUsedThreshold           int                     75      50–99     must equal 100 − LeastUsedThreshold; eviction never reads it
EvictionStrategy            CacheEvictionStrategy   LRU
EnableLruTracking           bool                    true              reported only; auto-validation overwrites it
EnableLfuTracking           bool                    false             reported only; auto-validation overwrites it
AutoValidateConfiguration   bool                    true              correct inconsistencies instead of throwing

Validate()   -> void           ArgumentOutOfRangeException / ArgumentException; may modify this instance
Clone()      -> CacheOptions
```

`Configure` calls `Validate()`, which checks in this order:
1. A value out of range throws `ArgumentOutOfRangeException`, with or without auto-validation.
2. If the thresholds do not sum to 100: with auto-validation, `MostUsedThreshold` becomes
   `100 − LeastUsedThreshold`; without it, `ArgumentException`.
3. Tracking flags: with auto-validation they are set from the strategy (FIFO false/false, LRU true/false,
   LFU false/true). Without it, a flag that is true for a strategy that does not use it throws
   `ArgumentException`.

- Set `LeastUsedThreshold` on its own. The correction only runs in that direction, and an out-of-range
  `MostUsedThreshold` throws even though it would have been overwritten.
- With `AutoValidateConfiguration = false`, FIFO and LFU must also set `EnableLruTracking = false`,
  because its default of `true` throws.
- There is no `CacheOptions.Default`; the default is `new CacheOptions()`.

### Presets — static factories on CacheOptions, each returning a new mutable instance

```
                              MaxCacheSize  LeastUsed  MostUsed  Strategy   Intended for
new CacheOptions()            1000          25         75        LRU        general default
ForHighMemoryEnvironment()    5000          10         90        LRU        high memory, conservative eviction
ForLowMemoryEnvironment()     250           40         60        LFU        low memory, aggressive eviction
ForDevelopment()              100           50         50        FIFO       development and testing
ForHighFrequencyAccess()      2000          20         80        LFU        repeated access to the same items
ForTemporalAccess()           1500          25         75        LRU        recent-access patterns
```

Every preset sets `AutoValidateConfiguration = true`. The tracking flags keep their defaults until
`Configure` validates the options.

### Configure

```csharp
using DynamicWhere.ex.Optimization.Cache.Config;   // CacheOptions
using DynamicWhere.ex.Optimization.Cache.Enums;    // CacheEvictionStrategy, CacheMemoryType
using DynamicWhere.ex.Optimization.Cache.Source;   // CacheExpose

CacheExpose.Configure(CacheOptions.ForHighMemoryEnvironment());

// or: the action receives new CacheOptions(), not the active options
CacheExpose.Configure(o => { o.MaxCacheSize = 2000; o.EvictionStrategy = CacheEvictionStrategy.LFU; });

// or: adjust a preset
var options = CacheOptions.ForLowMemoryEnvironment();
options.MaxCacheSize = 500;
CacheExpose.Configure(options);

CacheExpose.WarmupCache<Customer>("Contact.Email", "Orders.Items.Sku");   // after Configure
CacheExpose.WarmupCache(typeof(Customer), "Name");
```

- Callable at any time, from any thread, any number of times. Each call replaces the previous options.
- Validation runs before the swap: if it throws, the active options stay. A null argument throws
  `ArgumentNullException`.
- A copy is stored, so later edits to your instance do nothing. `GetCacheConfigOptions()` also returns
  a copy.
- Each cache call reads the options once when it starts, so calls already running finish on the old ones.
- Existing entries stay.
  - A lowered `MaxCacheSize` trims one eviction pass per later miss.
  - `ForceEvictionOnAllCaches()` trims immediately.
- There is no `IConfiguration` binding and no DI registration for the cache; configure it in code.
- Configure and Clear act process-wide, parallel tests included. `ClearAllCaches()` keeps the options;
  `Configure(new CacheOptions())` restores the defaults.

### Eviction

- Runs only when a lookup misses in that store and the store already holds more than `MaxCacheSize`
  entries. The pass runs before the new entry is added, so a store reaches `MaxCacheSize + 1` entries,
  or more when misses happen concurrently.
- Removes `max(1, count × LeastUsedThreshold / 100)` entries (integer division), from that store only.
- FIFO removes the first keys in `ConcurrentDictionary` enumeration order. That type keeps no insertion
  order, so FIFO does not remove the oldest entries first.
- LRU removes the oldest last-access ticks first. LFU removes the lowest access counts first, breaking
  ties by key hash code. Both consider only entries that have a record of their own kind, and delete the
  record with the entry.
- An undefined strategy value, or an exception during eviction, falls back to FIFO removing 50% of the store.

### Access tracking

- These calls record an access before they look anything up: `GetTypeProperties`, `FindProperty`,
  `GetCollectionElementType` and `IsCollectionType`. `ValidatePropertyPath` records one only once the path has
  validated, so a path that fails validation records nothing (3.1.0). The query engine's own calls count too.
- Under LRU a read refreshes the entry's last-access time, `DateTime.UtcNow.Ticks`, once it is a second old
  rather than on every read (3.3.0): eviction only asks which entries are oldest, and an entry read a moment ago
  is already among the newest. LFU adds 1 on every read, and FIFO records nothing. Only `EvictionStrategy`
  decides this; the `Enable*Tracking` flags have no runtime effect.
- A record is written even when the key never enters the store, such as an internal field-type lookup.
  Eviction only deletes records of entries it removes, so `TrackingCounts` can exceed `CacheCounts`.
- Fixed in 3.1.0: `ValidatePropertyPath` recorded the access before validating, so under LRU (the default) or
  LFU every distinct invalid field name a caller sent stayed recorded for the life of the process, or until
  `ClearCache` / `ClearAllCaches`. A caller sending unique invented names grew the process without limit, faster
  under the Strict tier, which resolves every unknown name of a request. A failed path now leaves no record.
- Changing strategy leaves the old records in place. An entry with no record for the current strategy is
  never evicted. Example: an entry cached under FIFO and not read since the switch to LRU. Warm up after
  `Configure` for this reason.
- Statistics, counts, reports and alerts do not record accesses.

### CacheExpose — every public member

```
Configuration
  Configure(CacheOptions options)                               -> void
  Configure(Action<CacheOptions> configureOptions)              -> void
  GetCacheConfigOptions()                                       -> CacheOptions                     a copy

Reflection — reads through the cache, fills it, records an access
  GetTypeProperties(Type type)                                  -> Dictionary<string, PropertyInfo>
  FindProperty(Type type, string propertyName)                  -> PropertyInfo?
  IsCollectionType(Type type)                                   -> bool
  GetCollectionElementType(Type type)                           -> Type?
  ValidatePropertyPath(Type rootType, string propertyPath)      -> string
  WarmupCache<T>(params string[] commonPropertyPaths)           -> void
  WarmupCache(Type type, params string[] commonPropertyPaths)   -> void

Statistics and reports
  GetCacheStatistics()                                          -> CacheStatistics
  GetCacheConfiguration()                                       -> CacheConfiguration
  GetMemoryUsage()                                              -> CacheMemoryUsage
  EvaluatePerformance()                                         -> CachePerformanceEvaluation
  CreateMonitoringSession()                                     -> CacheMonitoringSession
  GenerateHealthAlerts(HealthAlertsInput input)                 -> List<string>
  GenerateMonitoringReport()                                    -> Dictionary<string, object>
  GeneratePerformanceReport()                                   -> string
  GenerateCompactStatusReport()                                 -> string
  GenerateCacheAnalysisReport()                                 -> string
  GetQuickHealthSummary()                                       -> string

Management
  ClearAllCaches()                                              -> void
  ClearCache(CacheMemoryType cacheType)                         -> void
  ForceEvictionOnAllCaches()                                    -> void
  GetCacheCounts()                                              -> CacheCounts
  GetTrackingCounts()                                           -> TrackingCounts
  IsCacheFull(CacheMemoryType cacheType)                        -> bool
  IsCacheFull(CacheFullCheckInput input)                        -> bool
  IsEvictionNeeded(CacheMemoryType cacheType)                   -> bool
  CalculateEvictionCount(int currentCacheSize)                  -> int
  GetEvictionStrategyDescription()                              -> string

Utilities
  FormatBytes(long bytes)                                       -> string
  GetMemorySizeConstants()                                      -> Dictionary<string, long>
  CalculateStringSize(string str)                               -> long
```

Reflection members:
- `GetTypeProperties` returns the cached dictionary itself, including properties inherited from base
  classes. Never modify it. When two names are equal ignoring case, the property reflection lists last wins.
- `FindProperty` looks up one name, case-insensitively. A dotted name returns null.
- `GetCollectionElementType` recognizes arrays, plus generic types whose definition is exactly `List<>`,
  `ICollection<>`, `IEnumerable<>`, `IList<>`, `HashSet<>` or `ISet<>`.
  - Everything else returns null, including `IReadOnlyCollection<>`, `IReadOnlyList<>`, `Collection<>`,
    a class deriving from `List<T>`, and `string`.
  - `IsCollectionType(t)` is `GetCollectionElementType(t) != null`.
- `ValidatePropertyPath`:
  - throws `LogicException` with message `"FieldPath[<path>]StartsWithReservedName"` when the first segment is one
    of the parser's own words (3.1.0, section 5). Checked before anything is looked up, so nothing is cached and
    no access is recorded;
  - splits on `.`, trims each segment and drops empty ones;
  - matches segments case-insensitively, stepping into the element type of a recognized collection;
  - returns the declared names joined by `.`, e.g. `" contact . EMAIL"` → `"Contact.Email"`;
  - throws `LogicException` with message `"ConditionMustHasValidFieldName"` when a segment is missing.
  Failures are not cached, and each raw spelling is stored as its own entry.
- `WarmupCache` caches the type's properties, then validates each path.
  - A failing path is skipped silently, and a null array is allowed.
  - The first validation of a path also caches every type it walks, and the collection check of each
    segment's property type (null for non-collections).

Management members:
- `ClearAllCaches()` empties all three stores and all six tracking dictionaries. `ClearCache` empties one
  store and its two tracking dictionaries. Queries then refill the stores as they run.
- `IsCacheFull(CacheMemoryType)` and `IsEvictionNeeded` run the same test: count strictly greater than the
  active `MaxCacheSize`, not equal to it. `IsCacheFull(CacheFullCheckInput)` tests against `input.MaxSize`
  and returns false when that is ≤ 0.
- `CalculateEvictionCount(n)` is `max(1, n × LeastUsedThreshold / 100)` under the active options.
- `ForceEvictionOnAllCaches()` runs one eviction pass on each store, whatever its size.
- `FormatBytes` returns `"n B"` under 1024, then `"x.x KB"`, `"x.xx MB"`, `"x.xxx GB"`.
- `CalculateStringSize(s)` is `24 + 2 × s.Length`, or 0 for null or empty.
- `GetCacheCounts` and `GetTrackingCounts` only read counts. Every call that returns memory figures walks
  every entry of every store: `GetCacheStatistics`, `GetMemoryUsage`, and every report, alert and evaluation.

### Memory figures are estimates

They are computed from fixed 64-bit constants, not measured from the GC. `GetMemorySizeConstants()`
returns these constants:

```
ObjectReference 8   StringOverhead 24   DictionaryOverhead 72   ConcurrentDictionaryOverhead 256   DictionaryEntryOverhead 32
ConcurrentDictionaryEntryOverhead 48   TupleOverhead 24   LongValue 8   PropertyInfoSize 200   NullableByte 1

each store and each tracking dictionary: 0 when empty, otherwise 256 plus
  TypeProperties          128 per type + (264 + 2 × name length) per property
  PropertyPath            128 + 2 × (input length + output length) per entry
  CollectionElementType   65 per entry
  tracking dictionary     64 per Type-keyed record; 112 + 2 × path length per path-keyed record
```

### Result types

`*` marks a computed, read-only member. Every type except `CacheMonitoringSession` is a mutable snapshot
that does not update.

```
CacheCounts
  int      TypePropertiesCount  PropertyPathCount  CollectionTypeCount  TotalCachedEntries*
  static FromValues(int typePropertiesCount, int propertyPathCount, int collectionTypeCount)   GetSummary() -> string

TrackingCounts
  int      TypeAccessRecords  PathAccessRecords  CollectionAccessRecords                  LRU
  int      TypeFrequencyRecords  PathFrequencyRecords  CollectionFrequencyRecords         LFU
  int      TotalLruRecords*  TotalLfuRecords*  TotalTrackingRecords*
  static FromValues(int typeAccessRecords, int pathAccessRecords, int collectionAccessRecords,
                    int typeFrequencyRecords, int pathFrequencyRecords, int collectionFrequencyRecords)   GetSummary() -> string

CacheStatistics
  int      TypePropertiesCount  PropertyPathCount  CollectionTypeCount  TotalCachedEntries*
  int      TypeAccessRecords  PathAccessRecords  CollectionAccessRecords
  int      TypeFrequencyRecords  PathFrequencyRecords  CollectionFrequencyRecords  TotalTrackingRecords*
  long     TypePropertiesMemoryBytes  PropertyPathMemoryBytes  CollectionTypeMemoryBytes
           LruTrackingMemoryBytes  LfuTrackingMemoryBytes  TotalMemoryBytes*
  double   TypePropertiesMemoryMB*  PropertyPathMemoryMB*  CollectionTypeMemoryMB*
           LruTrackingMemoryMB*  LfuTrackingMemoryMB*  TotalMemoryMB*                     3 decimals
  CalculateUtilizationPercentage(int maxCacheSize) -> double   mean of the three stores' count ÷ max × 100; 0 when max ≤ 0
  CalculateMemoryEfficiency()  -> double                       entries per MB; 0 when TotalMemoryMB is 0
  CalculateAverageEntrySize()  -> double                       bytes per entry; 0 when empty
  GetMemoryDistribution()      -> Dictionary<string, double>   percent, 1 decimal; empty when total is 0
  GetSummary()                 -> string
  static FromValues(the 14 settable properties above, in that order, as camelCase parameters)

CacheMemoryUsage
  long     TypePropertiesMemory  PropertyPathMemory  CollectionTypeMemory  LruTrackingMemory  LfuTrackingMemory
  long     TotalMemory*  CacheOnlyMemory*  TrackingOnlyMemory*
  double   TotalMemoryMB*  CacheOnlyMemoryMB*  TrackingOnlyMemoryMB*                     3 decimals
  GetMemoryDistribution()                -> Dictionary<string, double>   percent, 2 decimals; empty when total is 0
  CalculateTrackingOverheadPercentage()  -> double
  CalculateCacheEfficiencyRatio()        -> double          cache ÷ tracking; +∞ when there is no tracking memory
  GetLargestMemoryConsumer()             -> (string ComponentName, long MemoryBytes)
  EvaluateMemoryHealthStatus(double warningThresholdMB = 50.0, double criticalThresholdMB = 100.0) -> string
  GetOptimizationRecommendations()       -> List<string>    never empty
  GetDetailedSummary() -> string   GetCompactSummary() -> string
  static FromValues(long typePropertiesMemory, long propertyPathMemory, long collectionTypeMemory,
                    long lruTrackingMemory, long lfuTrackingMemory)   static Empty()

CacheConfiguration
  int      MaxCacheSize  LeastUsedThreshold  MostUsedThreshold
  string   EvictionStrategy                 "FIFO" | "LRU" | "LFU"
  bool     EnableLruTracking  EnableLfuTracking  AutoValidateConfiguration  IsTrackingEnabled*
  string   EvictionStrategyDescription*  MemoryOverhead*   "Minimal" | "Low (timestamp tracking)" | "Low (frequency tracking)"
  ValidateConfiguration() -> List<string>   issues; empty when consistent; never throws
  GetSummary()            -> string
  static FromValues(int maxCacheSize, int leastUsedThreshold, int mostUsedThreshold, string evictionStrategy,
                    bool enableLruTracking = false, bool enableLfuTracking = false, bool autoValidateConfiguration = true)

CachePerformanceEvaluation
  CacheOptions Configuration   CacheStatistics Statistics   CacheMemoryUsage MemoryUsage
  double PerformanceScore      List<string> Recommendations   List<string> HealthAlerts   DateTime Timestamp (UTC)
  GetSummary() -> string

CacheMonitoringSession                  not thread-safe
  new CacheMonitoringSession()                       starts the clock
  RecordSnapshot()      -> void                      appends CacheExpose.EvaluatePerformance()
  GetPerformanceTrend() -> string                    first snapshot against last; needs two or more
  GetHistory()          -> List<CachePerformanceEvaluation>   a copy
```

- Distribution dictionaries use the keys `TypeProperties`, `PropertyPaths`, `CollectionTypes`,
  `LruTracking` and `LfuTracking`.
- `EvaluateMemoryHealthStatus` returns an emoji icon followed by one of:
  - `CRITICAL: {MB:F2} MB (>{critical} MB)` at or above the critical threshold;
  - `WARNING: …` at or above the warning threshold;
  - `HEALTHY: {MB:F2} MB (<{warning} MB)` otherwise.
- `PerformanceScore` ranges 0–100 and is the mean of four scores:
  - `min(100, utilization%)`
  - `min(100, entries per MB ÷ 10)`
  - `100 − tracking overhead%`
  - health at 50/100 MB: 100 healthy, 70 warning, 30 critical
- Each of these adds a recommendation:
  - tracking overhead above 30%
  - TypeProperties above 60% of memory
  - PropertyPaths above 40% of memory
  - total above 100 MB, or above 50 MB
  - cache ÷ tracking below 2
  - when none applies, a single "optimal" line
- `GetPerformanceTrend` reports the first condition that holds:
  - score change > +5: improving
  - score change < −5: declining
  - memory growth > 10 MB: memory increasing
  - entries growth > 1000: cache growing
  - otherwise: stable

### Health alerts and monitoring data

```
HealthAlertsInput
  CacheOptions Config (required)   double WarningThresholdMB = 50.0   double CriticalThresholdMB = 100.0
  static WithDefaults(CacheOptions config)                                                  -> HealthAlertsInput
  static Create(CacheOptions config, double warningThresholdMB, double criticalThresholdMB)  -> HealthAlertsInput
  IsValid()    -> bool      Config not null, both thresholds > 0, critical > warning
  GetSummary() -> string

CacheFullCheckInput
  CacheMemoryType CacheType   int MaxSize
  static Create(CacheMemoryType cacheType, int maxSize)              -> CacheFullCheckInput
  static FromConfig(CacheMemoryType cacheType, CacheOptions config)  -> CacheFullCheckInput   MaxSize = config.MaxCacheSize
  IsValid() -> bool         MaxSize > 0
```

`GenerateHealthAlerts` returns one string per rule that fires. An empty list means no rule fired.

```
total memory ≥ CriticalThresholdMB, else ≥ WarningThresholdMB     CRITICAL / WARNING
mean store utilization ≥ 90% of Config.MaxCacheSize                WARNING
tracking overhead ≥ 40%                                            WARNING
fewer than 50 entries per MB                                       WARNING    always fires on an empty cache
a store's count ≥ 95% of Config.MaxCacheSize                       WARNING    "<store> cache is near capacity", per store
input fails IsValid()                                              one "ERROR: Invalid health alerts input parameters" item, no throw
```

- Build the input from `CacheExpose.GetCacheConfigOptions()`. A bare `new HealthAlertsInput()` has a null
  `Config` and returns only the error item.
- Icons in the output are broken:
  - alert strings and `GetQuickHealthSummary()` start with a literal `?` or `??`;
  - the performance and analysis reports use U+FFFD as bullets and `?` as chart bars.
  Match on the words `CRITICAL`, `WARNING` and `ERROR`, never on the icons.
- `GetQuickHealthSummary()` returns `"<icon> <entries> entries, <FormatBytes(total bytes)>"`.
- `GenerateCompactStatusReport()` returns
  `"Cache Status: n entries | Utilization: x% | Memory: yMB | Strategy: S | Health: <EvaluateMemoryHealthStatus()>"`.
- `GeneratePerformanceReport()` contains:
  - configuration
  - entries, utilization, memory and efficiency
  - the detailed memory summary
  - recommendations
- `GenerateCacheAnalysisReport()` contains:
  - each store's count against `MaxCacheSize`
  - tracking record counts
  - eviction size, and whether each store needs eviction
  - memory distribution

`GenerateMonitoringReport()` keys:

```
timestamp DateTime (UTC)    cache_strategy string    health_status string
total_entries int           total_memory_bytes long
total_memory_mb  memory_efficiency  utilization_percentage  tracking_overhead_percentage  cache_efficiency_ratio   double
type_properties_count  property_path_count  collection_type_count                                                int
type_access_records  path_access_records  collection_access_records                                              int
type_frequency_records  path_frequency_records  collection_frequency_records                                     int
```

### Public types that reach nothing

No `CacheExpose` member accepts or returns these types. Building one does not touch the live cache.

```
AccessTrackingInput<TKey> where TKey : notnull
  TKey Key   CacheOptions Config   ConcurrentDictionary<TKey, long> AccessTimes   ConcurrentDictionary<TKey, long> AccessCounts
  static Create(TKey key, CacheOptions config, ConcurrentDictionary<TKey, long> accessTimes,
                ConcurrentDictionary<TKey, long> accessCounts)   IsValid() -> bool

CacheDatabases
  ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>>   TypePropertiesCache
  ConcurrentDictionary<(Type, string), string>                   PropertyPathCache
  ConcurrentDictionary<Type, Type?>                              CollectionElementTypeCache
  ConcurrentDictionary<Type, long>                               TypePropertiesAccessTime
  ConcurrentDictionary<(Type, string), long>                     PropertyPathAccessTime
  ConcurrentDictionary<Type, long>                               CollectionElementTypeAccessTime
  ConcurrentDictionary<Type, long>                               TypePropertiesAccessCount
  ConcurrentDictionary<(Type, string), long>                     PropertyPathAccessCount
  ConcurrentDictionary<Type, long>                               CollectionElementTypeAccessCount
  static FromDictionaries(the nine above, in that order, camelCase)   GetCacheCounts()   GetTrackingCounts()
  AreAllDatabasesInitialized() -> bool

MemoryCalculationInput
  the same nine properties
  static Create(the nine, in that order, camelCase)   static FromDatabases(CacheDatabases databases)   IsValid() -> bool
  GetCacheCounts()   GetTrackingCounts()   GetMeasurementSummary() -> string
```

---

