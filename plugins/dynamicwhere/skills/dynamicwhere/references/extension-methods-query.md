<!-- Generated from llms.txt section 6 (part 3 of 3, start with extension-methods.md) by build/skill/generate.mjs. Do not edit. -->

### Where<T>

- `Where<T>(Condition)` validates the condition and adds one predicate (section 4).
- `Where<T>(ConditionGroup)` adds the group's predicate; an empty group leaves the query unchanged.
- Under `TextMatching.ILike` (3.5.0, section 4) both then rewrite the predicate they just parsed, on a query EF Core's
  own provider translates: the six pattern I-variants become `EF.Functions.ILike`. Only that predicate: one the caller
  composed beneath it with LINQ is left as written, and on any other provider nothing is rewritten.

### Order<T>

```
Order(OrderBy)          one OrderBy("<path> asc|desc")
Order(List<OrderBy>)    items sorted by Sort (ties keep list order) into one OrderBy("p1 asc,p2 desc");
                        the first item is the primary key, the rest are then-by keys
```

- A null, blank or unknown `Field` throws `ConditionMustHasValidFieldName`. An empty list leaves the query unchanged.
- Each call starts a new ordering and replaces an earlier one; it is not a then-by. Put every key in one list.
- A path with no collection is emitted as written (`Category.Name asc`). A path through a collection reduces each
  collection segment to one value — `Min` ascending, `Max` descending — so rows sort by their best element in the
  requested direction:

```
field                          dir    emitted
Tags.Value                     asc    Tags.Min(Value) asc
Tags.Value                     desc   Tags.Max(Value) desc
OrderItems.Product.Name        asc    OrderItems.Min(Product.Name) asc
OrderItems.UnitPrice           asc    OrderItems.Select(UnitPrice).DefaultIfEmpty().Min() asc
Orders.OrderItems.Quantity     desc   Orders.Select(OrderItems.Select(Quantity).DefaultIfEmpty().Max()).DefaultIfEmpty().Max() desc
Labels (List<string>)          asc    Labels.Min() asc
```

- An empty collection sorts as null for a reference or nullable element type, and as the type default for a
  non-nullable value type (via `DefaultIfEmpty()`, so in-memory sorting does not throw).
- A path ending on a collection of non-simple elements (`"Tags"`, `"Posts.Tags"`) throws
  `OrderField[<field>]CannotEndOnCollectionOfComplexElements`; sort by a member inside it (`"Tags.Value"`).
  Collections of simple values are allowed.
- Provider limits apply: SQLite, for one, cannot ORDER BY a `decimal` column (EF Core throws `NotSupportedException`).
- `Summary.Orders` does not use any of this (section 7).

### Page<T>

- Emits `Skip((PageNumber - 1) * PageSize).Take(PageSize)`. `PageNumber <= 0` → `PageNumberMustBeGreaterThanZero`;
  `PageSize <= 0` → `PageSizeMustBeGreaterThanZero`.
- The offset is worked out in 64 bits and held to `int.MaxValue` (3.3.0), here and in the three summary methods
  (section 7). In 32 bits the product wrapped for a large enough page number: a negative offset is an error on SQL
  Server and PostgreSQL, so the request became a five-hundred, and the first page again on SQLite and in memory, so
  a page far past the last row returned rows. A page past the last row is an empty page however far past it is, as
  it always was for a page number that did not wrap. The policy layer caps `PageSize` (`MaxPageSize`) and never
  `PageNumber`, so a guarded query took the same path.
- The core sets no upper bound (the policy layer has `MaxPageSize`). A page past the end is empty. `Page` neither
  adds nor requires an ordering; order before paging for stable pages. (The guarded `Page` of section 13 takes the
  type's declared `DefaultOrder` on a source nothing has ordered; this one never reads it.)

### Filter<T>, FilterDynamic<T>

```
Filter<T>         Where(ConditionGroup) -> Order(Orders) -> Page(Page) -> Select(Selects)          -> IQueryable<T>
FilterDynamic<T>  Where(ConditionGroup) -> Order(Orders) -> Page(Page) -> SelectDynamic(Selects)   -> IQueryable
```

- A step runs only when its member is non-null; `new Filter()` returns the query unchanged.
- `Orders` and `Page` run on T before the projection, so they may name fields that are not selected.
- `Selects = []` throws `MustHasFields`; `Orders = []` means no ordering.
- `FilterDynamic<T>` with `Selects` null returns the `IQueryable<T>` itself, so its rows are T.

### ToList, ToListAsync, ToListDynamic, ToListAsyncDynamic (Filter)

```
ToList, ToListAsync                 Where -> build Order, Page, Select -> COUNT(where-only query) -> data query
ToListDynamic, ToListAsyncDynamic   Where -> COUNT(where-only query) -> build Order, Page, SelectDynamic -> data query
```

- Every call runs two queries: a count of the filtered set (ignoring Page) and the data query.
- In the dynamic pair an invalid `Orders`, `Page` or `Selects` throws after the count has already run.
- `ToListAsync` uses EF Core `CountAsync` / `ToListAsync`. `ToListAsyncDynamic` uses EF Core `CountAsync`, then
  EF Core's `ToListAsync` over the query's element type: `T` when `Selects` is null, the projection's generated
  class otherwise (3.2.0). It used to read through Dynamic LINQ's `ToDynamicListAsync`, asynchronous as well but
  with no token to pass on. Both need an EF Core async provider for the count: on a plain
  `list.AsQueryable()` they throw `InvalidOperationException` ("The provider for the source 'IQueryable' doesn't
  implement 'IAsyncQueryProvider'…"). Use the synchronous methods in memory.
- The overloads taking a `CancellationToken` (3.2.0) pass it to the count and to the read, so a canceled token stops
  whichever is running and the call throws `OperationCanceledException` (EF Core's `TaskCanceledException` derives
  from it). The overloads without a token pass `CancellationToken.None`.
  - `ToListAsync(filter, default)` does not compile: `default` fits both `bool getQueryString` and
    `CancellationToken`. Write `false`, `CancellationToken.None` or a named argument.
- `ToListDynamic` rows are `DynamicClass` objects when `Selects` is set, and T instances when it is null.

### ToListAsync<T>(Segment)

```
validate the sets
combine them in Sort order into one query:
  T has a primary key:   Where(set1 OR|AND set2 ... AND NOT EXISTS(setN row with the same key))
  T has no primary key:  set1 UNION|INTERSECT|EXCEPT set2 ...            (SQL set operators, whole rows)
then exactly as ToListAsync(Filter): Order(Orders) -> Page(Page) -> Select(Selects); COUNT for TotalCount
```

- The sets combine left to right, `((set1 op2 set2) op3 set3)`, in Sort order, not list order. The database answers
  one query: only the requested page is read, plus one COUNT query for `TotalCount`.
- Union and Intersect combine the sets' own conditions with OR and AND. Except removes the rows of its set with
  `NOT EXISTS`, matched on T's primary key as EF Core maps it (composite, value-converted and inherited keys
  included).
  - Rows are matched by key, so a tracking query, `AsNoTracking()` and `Selects` all return the same rows.
  - A key the data does not keep unique can make Except remove too much, never return a row no set admitted.
- A type with no primary key (a keyless entity type, or a query EF Core does not map to T) is combined with SQL
  `UNION` / `INTERSECT` / `EXCEPT`, which compare whole rows:
  - identical rows collapse into one;
  - every mapped column must be comparable, even when unselected: not PostgreSQL `json`, SQL Server `xml` or spatial
    types;
  - the provider must support the operators the request uses (MySQL has `INTERSECT` and `EXCEPT` from 8.0.31).
- `Orders` apply before the projection, as for `Filter`, so an order field need not be selected. Order is the
  database's: text sorts by collation and NULLs fall where the provider puts them.
- Under `ApplyPolicy`, `Caps.MaxConditionSets` (default 10) bounds how many sets one statement carries (section 12).
- Validation: a null entry in `ConditionSets`, `Orders` or a condition list →
  `ListOf[<list>]MustNotHasNullEntry`, before anything else (3.3.0); duplicate set Sort →
  `ListOfConditionsSetsMustHasUniqueSortValue`; a set after the first with a
  null `Intersection` → `ConditionsSetOfIndex[1-N]MustHasIntersection`; the first set's `Intersection` is ignored;
  a set with a null `ConditionGroup` → `ArgumentNullException`. Every clause is validated before the database is
  queried.
- Empty or null `ConditionSets` runs `ToListAsync(new Filter { Selects, Orders, Page })`: there is nothing to combine.
- No synchronous version, no `getQueryString`; needs an EF Core async provider. An overload takes a
  `CancellationToken` (3.2.0) and passes it to the count and the read. Only `Except` on a type with a
  primary key needs the provider to translate a correlated `EXISTS`; `Union` and `Intersect` there are plain `OR` and
  `AND`.

### In memory: the IEnumerable<T> overloads

- `ToList(Filter)`, `ToListDynamic(Filter)` and `ToList(Summary)` on `IEnumerable<T>` call `AsQueryable()` and
  run the same pipeline with LINQ to Objects. `ApplyPolicy` takes an `IEnumerable<T>` too, and a summary read
  through it is floored like any other: groups smaller than `DwCaps.MinGroupSize`, 5 by default, are dropped. For any other method call `list.AsQueryable()` yourself; the async
  methods do not work on such a source.
- Differences from EF Core: text operators follow .NET string semantics; typed `Select` through a reference
  navigation throws (EF.Property);
  ordering by a reference navigation throws; `getQueryString` returns the "does not support generation of query
  strings" text.

---

