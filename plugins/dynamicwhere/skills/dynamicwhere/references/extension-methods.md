<!-- Generated from llms.txt section 6 (part 1 of 3, start with extension-methods.md) by build/skill/generate.mjs. Do not edit. -->

## 6. Extension methods

`public static class Extension`, namespace `DynamicWhere.ex.Source` (the source file is spelled `Extention.cs`;
the class is `Extension`). 61 public methods. 48 are on `IQueryable<T>` or `IEnumerable<T>`, all generic with
`where T : class`: the 28 below, the 18 taking `joinSources` (3.6.0) and the two `Join` (3.7.0). 13 are on
`IReadOnlyDictionary<string, IQueryable>` (3.8.0), a dictionary of named sources a request picks its root from with
`From`; of those only `From<T>` is generic. Each group is listed in its own subsection after `SelectDynamic<T>`. Every
asynchronous one also has overloads taking a `CancellationToken` (3.2.0).

```
On IQueryable<T> query — composable (validates and builds, executes nothing)
  Select<T>(List<string> fields)                                     -> IQueryable<T>
  SelectDynamic<T>(List<string> fields)                              -> IQueryable
  Where<T>(Condition condition)                                      -> IQueryable<T>
  Where<T>(ConditionGroup group)                                     -> IQueryable<T>
  Group<T>(GroupBy groupBy)                                          -> IQueryable
  Order<T>(OrderBy order)                                            -> IQueryable<T>
  Order<T>(List<OrderBy> orders)                                     -> IQueryable<T>
  Page<T>(PageBy page)                                               -> IQueryable<T>
  Filter<T>(Filter filter)                                           -> IQueryable<T>
  FilterDynamic<T>(Filter filter)                                    -> IQueryable
  Summary<T>(Summary summary)                                        -> IQueryable

On IQueryable<T> query — terminal
  ToList<T>(Filter filter, bool getQueryString = false)              -> FilterResult<T>
  ToListAsync<T>(Filter filter, bool getQueryString = false)         -> Task<FilterResult<T>>
  ToListDynamic<T>(Filter filter, bool getQueryString = false)       -> FilterResult<dynamic>
  ToListAsyncDynamic<T>(Filter filter, bool getQueryString = false)  -> Task<FilterResult<dynamic>>
  ToList<T>(Summary summary, bool getQueryString = false)            -> SummaryResult
  ToListAsync<T>(Summary summary, bool getQueryString = false)       -> Task<SummaryResult>
  ToListAsync<T>(Segment segment)                                    -> Task<SegmentResult<T>>

On IQueryable<T> query — terminal, cancellable (3.2.0)
  ToListAsync<T>(Filter filter, CancellationToken cancellationToken)                             -> Task<FilterResult<T>>
  ToListAsync<T>(Filter filter, bool getQueryString, CancellationToken cancellationToken)        -> Task<FilterResult<T>>
  ToListAsyncDynamic<T>(Filter filter, CancellationToken cancellationToken)                      -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic<T>(Filter filter, bool getQueryString, CancellationToken cancellationToken) -> Task<FilterResult<dynamic>>
  ToListAsync<T>(Summary summary, CancellationToken cancellationToken)                           -> Task<SummaryResult>
  ToListAsync<T>(Summary summary, bool getQueryString, CancellationToken cancellationToken)      -> Task<SummaryResult>
  ToListAsync<T>(Segment segment, CancellationToken cancellationToken)                           -> Task<SegmentResult<T>>

On IEnumerable<T> query — terminal, in memory
  ToList<T>(Filter filter, bool getQueryString = false)              -> FilterResult<T>
  ToListDynamic<T>(Filter filter, bool getQueryString = false)       -> FilterResult<dynamic>
  ToList<T>(Summary summary, bool getQueryString = false)            -> SummaryResult
```

These do not exist: a synchronous `ToList<T>(Segment)`, `getQueryString` on Segment, any async or composable
method on `IEnumerable<T>`, names such as `ToListFilter` / `ToListAsyncSegment`, a `new()` constraint, and a
`CancellationToken` parameter on the 3.1 signatures: the token overloads are separate methods, so code compiled
against 3.1 still binds.

### Rules for every method

- The first statement is the `[DwEntity(RequirePolicy = true)]` guard: on such a T, a call outside `ApplyPolicy`
  throws `PolicyException` `PolicyRequired` (section 13). The 13 dictionary methods (3.8.0) learn the type from the
  source `From` names, so there the guard follows the lookup (From, below). Then null arguments throw `ArgumentNullException`, then a
  `Summary` whose `GroupBy` is null throws `GroupByMustHasAtLeastOneField` (3.5.0, section 7), then a null entry in
  one of the shape's lists throws `ListOf[<list>]MustNotHasNullEntry` (3.3.0, section 8), then the validation rules
  of section 8 throw `LogicException`.
- Composable methods validate and build when called, not when enumerated, so a bad field throws at the call.
- The async terminals are `async` methods: every exception, validation included, surfaces at `await`.
- Validation rewrites the caller's objects in place: path strings get the declared casing (`"price"` → `"Price"`)
  in `Condition.Field`, `OrderBy.Field`, `GroupBy.Fields`, `AggregateBy.Field` and `Selects`; null `Values`,
  `Conditions`, `SubConditionGroups`, `ConditionSets`, `Fields` and `AggregateBy` become empty lists; the first
  `ConditionSet`'s `Intersection` becomes null. Call `Clone()` on the shape before reusing it if that matters (3.3.0).

### Select<T>

```
products.Select(["Id", "Name", "Category.Name", "OrderItems.Quantity"]) builds
  e => new Product {
         Id = e.Id, Name = e.Name,
         Category   = e.CategoryId == null ? new Category() : new Category { Id = …, Name = … },
         OrderItems = e.OrderItems.AsQueryable().Select(c => new OrderItem { Id = c.Id, Quantity = c.Quantity }).ToList() }
```

- Errors: `fields` empty → `MustHasFields`; a null or blank entry → `ConditionMustHasValidFieldName` (3.3.0; it was
  `ArgumentNullException`); an unknown path →
  `ConditionMustHasValidFieldName`; no public parameterless constructor on T →
  `LogicException("SelectTypeMustHaveParameterlessConstructor")` with `Subject = typeof(T).Name` (checked at
  run time; the constraint is only `class`). Before 3.1.0 that message was an English sentence carrying the type
  name inside it.
- Rows are whole T objects. An unselected member keeps what T's parameterless constructor gives it: initializers
  run (`= string.Empty` stays `""`, `= new List<X>()` stays empty), everything else is default. Serialized, every
  member appears.
- A non-dotted scalar (`"Name"`) binds the value; a non-dotted navigation (`"Category"`) binds the whole related
  entity; a non-dotted collection (`"OrderItems"`) binds the whole collection.
- `"Category.Name"` builds a new `Category` holding `Name`, plus `Id` when the nested type has an `Id`.
- A null reference navigation comes back as a placeholder `new Category()` with constructor defaults, never null.
  The null test reads `CategoryId` when T has a property of that name (a default FK value also gives the
  placeholder); otherwise it tests `Category == null`.
- `"OrderItems.Quantity"` projects each element into a `List<OrderItem>` (with `Id` when present). An empty
  collection gives an empty list. Deeper paths recurse the same way.
- Skipped silently, keeping the constructor default: members without a public setter; collections whose element
  type has no parameterless constructor; collection members whose declared type cannot hold a `List<TElement>`
  (`HashSet<>`, `ISet<>`, arrays); a dotted path beneath a string or a value type the framework declares
  (`"CreatedAt.Year"`, `"Code.Length"`). A typed row cannot hold the year apart from the date, and binding the
  date whole would return more than the path names: a policy allowing `CreatedAt.Year` alone would hand back the
  whole date. `SelectDynamic` and `ToListDynamic` carry such a path as it is named.
- A dotted path beneath an application's own struct (a value type outside the `System` namespaces), `"Name.Ar"` on
  a `LocalizedText Name`, builds the struct member by member, as a class navigation is (3.4.0). The row carries
  what was named and nothing beside it: `Name.En` keeps its default when only `Name.Ar` is named, and no `Id` is
  added. A struct inside a struct is built level by level (`"Card.Title.En"`), and a collection inside one is
  carried (`"Card.Tags"`). The struct is read with a plain member access, so it works on EF Core, through the
  projection's initializer or evaluated on the client, and in memory. The same holds for a `Filter`'s or a
  `Segment`'s `Selects` on the typed terminals. Until 3.4.0 every value-typed member a path went beneath was
  skipped, so `Select(["Name.Ar"])` returned the struct's default, an empty name, with nothing refused, guarded or
  not.
  - A nullable struct is named through `Value`, as the path validator reads it: `"Alias.Value.Ar"` builds the
    struct where it has a value and leaves the member null where it has none. `"Alias.Value"` named whole, or
    `"Alias.HasValue"` alone, leaves the member unbound, as before.
  - Still unbound: a class navigation inside a struct, whose siblings are built; and a struct in which nothing
    named can be set, which is left unbound rather than built empty.
  - A collection of an application's own structs is built element by element the same way (3.4.0):
    `"Pairs.Shown"` on a `List<Pair>` builds `Pairs.Select(v => new Pair { Shown = v.Shown }).ToList()`, into a
    `List<T>`, any member type a `List<T>` can be assigned to, or a `T[]`. A null collection stays null. A
    collection of nullable structs, a collection of another shape, and an element in which nothing named can be
    set are left unbound: nothing is carried rather than everything. A collection of scalars (strings, numbers,
    dates) is still bound whole. Until 3.4.0 the collection was bound whole, so each element came back with every
    member.
  - On EF Core that works where the projection reads the list from a query,
    `o.Lines.Select(l => new Pair { … }).ToList()`, and in memory. A list the projection builds with a collection
    initializer, `new List<Pair> { new Pair { … } }`, is one EF Core cannot select from again: a selection beneath
    it fails with `InvalidOperationException` ("could not be translated"), as the dynamic terminals always did
    (section 34, limits).
- If `"Category"` and `"Category.Name"` are both listed, the dotted projection wins. Duplicate paths collapse.
- **EF Core only for reference navigations:** a dotted reference-navigation path reads `EF.Property<T>`, so on an
  in-memory source it throws `InvalidOperationException("The EF.Property<T> method may only be used within Entity
  Framework LINQ queries.")`. Scalar and collection paths work in memory.

### SelectDynamic<T>

- Validation and errors as `Select<T>`, without the constructor requirement; `Id` is never added.
- Emits one Dynamic LINQ `new(...)` selector. Each row is an instance of a runtime-generated class deriving from
  `System.Linq.Dynamic.Core.DynamicClass`, with real public properties. Read it as `dynamic` (`row.Category.Name`)
  or by reflection.
- Property names are the path segments, nested like the path; nothing is flattened: `"Category.Name"` is
  `row.Category.Name`, never `row.CategoryName`.

```
fields                           emitted selector                                                         row
"Id", "Name"                     new(Id, Name)                                                            { Id, Name }
"Category"                       new(Category)                                                            { Category: <whole entity or null> }
"Category.Name"                  new(new(Category.Name as Name) as Category)                              { Category: { Name } }
"Category.Name", "Category.Id"   new(new(Category.Name as Name, np(Category.Id) as Id) as Category)       { Category: { Name, Id } }
"OrderItems.Quantity"            new(OrderItems.Select(v0 => new(v0.Quantity as Quantity)) as OrderItems) { OrderItems: [ { Quantity } ] }
"Category.Vendors.Id"            new(new(Category.Vendors.Select(v0 => new(v0.Id as Id)) as Vendors) as Category)
```

- Nested collections get lambda parameters `v0`, `v1`, … one per level.
- On EF Core a missing reference navigation still produces the nested object with null members
  (`"category": { "name": null }`); a non-nullable value type directly under a reference navigation (outside a
  collection) is wrapped in `np()` and comes back nullable. Inside a collection it is read as its nullable type too
  (`"Lines.Product.Price"`, 3.6.0; before, a line with no product threw `InvalidOperationException("Nullable object must have
  a value.")`). A whole-navigation entry (`"Category"`) is null when the navigation is null. In memory the same paths give
  the same nested object with null members (3.6.0).
- If `"Category"` and `"Category.Name"` are both listed, the whole-object entry is dropped.

### From<T> and the dictionary overloads (`From`, 3.8.0)

One endpoint for several tables. The host lists the sources a request may read in an
`IReadOnlyDictionary<string, IQueryable>`, and `Filter.From`, `Summary.From` or `Segment.From` names the root.

```
On IReadOnlyDictionary<string, IQueryable> sources — composable (validates and builds, executes nothing)
  From<T>(string? from = null)  where T : class                                               -> IQueryable<T>
  FilterDynamic(Filter filter)                                                                -> IQueryable
  Summary(Summary summary)                                                                    -> IQueryable

On IReadOnlyDictionary<string, IQueryable> sources — terminal
  ToListDynamic(Filter filter, bool getQueryString = false)                                   -> FilterResult<dynamic>
  ToListAsyncDynamic(Filter filter, bool getQueryString = false)                              -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken)                      -> Task<FilterResult<dynamic>>
  ToListAsyncDynamic(Filter filter, bool getQueryString, CancellationToken cancellationToken) -> Task<FilterResult<dynamic>>
  ToList(Summary summary, bool getQueryString = false)                                        -> SummaryResult
  ToListAsync(Summary summary, bool getQueryString = false)                                   -> Task<SummaryResult>
  ToListAsync(Summary summary, CancellationToken cancellationToken)                           -> Task<SummaryResult>
  ToListAsync(Summary summary, bool getQueryString, CancellationToken cancellationToken)      -> Task<SummaryResult>
  ToListAsync(Segment segment)                                                                -> Task<SegmentResult<dynamic>>
  ToListAsync(Segment segment, CancellationToken cancellationToken)                           -> Task<SegmentResult<dynamic>>
```

These do not exist: a `From` without a type argument, or one returning a plain `IQueryable`; a typed `Filter`,
`ToList(Filter)` or `ToListAsync(Filter)` on the dictionary (the row type is not known at compile time, so the rows
are dynamic); a synchronous Segment; `Select`, `Where`, `Order`, `Page`, `Group` or `Join` on the dictionary (call
`From<T>` first). Under a policy the same thirteen are on `PolicySources`, from `sources.ApplyPolicy(context)`
(section 13).

- The twelve shape methods find the root and then call the typed method a host would have called on that source, so
  the validation, SQL, result and errors are those of `source.ToListDynamic(filter)` and its siblings. With `Joins`,
  they call the `joinSources` overload with the same dictionary: every key is a root a request may name and a target
  it may join (below).
- How a name finds its source, the rule a join target follows too:
  - `From` is trimmed. A name longer than 256 characters is refused as no name: `FromMustHasValidSource`.
  - A key the dictionary itself finds for the name ends the lookup, a null beneath it included (not found).
  - Otherwise the name stands for the one key equal to it once the key is trimmed, ignoring case, whatever comparer
    the dictionary was built with: `"orders"` finds `"Orders"` in a `StringComparer.Ordinal` dictionary. Two such keys
    (`"dup"` and `"DUP"` asked for as `"Dup"`) are refused as not found, so the order the dictionary was filled in
    never decides which source is read.
  - A null, empty or blank `From` names the sole source of a one-entry dictionary. With any other count it is
    `FromMustHasValidSource`.
  - These methods read no policy configuration. `DwPolicyOptions.RequireFrom`, `DefaultFrom` and
    `RequireCatalogForFrom` belong to `PolicySources` alone (section 12).
- A source is an `IQueryable<TRow>` whose `TRow` is a class other than `string` and `object`. A value type, an
  interface, an `IQueryable<object>` (what `Cast<object>()` makes), a wrapper that is not an `IQueryable<T>` of its
  own element type and a source whose `ElementType` is null are refused with
  `FromSource[<from>]ElementTypeMustBeReferenceType`.
- The row type is the source's own element type, and it alone decides which `[DwEntity]` and which field policies
  apply. A source typed as a base class, by `Cast<BaseRow>()` or as an `IQueryable<BaseRow>`, is a source of
  `BaseRow`, whatever rows it holds (section 13, PolicySources).
- `From<T>` hands back the query the host put in the dictionary, as `IQueryable<T>`, to start a chain of `Where`,
  `Order`, `Select`, `Page` or `Join`. `T` must be the source's exact element type: a base type, an interface or
  `object` is `FromSource[<from>]NotFound`.
- Errors, in the order they are checked: a null shape, then null `sources` → `ArgumentNullException`;
  `FromMustHasValidSource`; `FromSource[<from>]NotFound`; `FromSource[<from>]ElementTypeMustBeReferenceType`; the
  `[DwEntity(RequirePolicy = true)]` guard for the source's row type → `PolicyRequired`; then everything the typed
  method checks. `<from>` is the trimmed name as the request sent it.
  - In the two messages that carry `<from>`, every character of the name in Unicode category Control (Cc), Format
    (Cf), Line Separator (Zl) or Paragraph Separator (Zp), and since 3.9.0 a surrogate with no other half, is written as `\u` and four lowercase hex digits, as the
    refusal audit writes a path (section 22): a line feed as `\u000a`, a NUL as `\u0000`. The name is text a
    caller wrote, and a line break in it would start a line of its own in a log that writes the message. A name
    with no such character is answered as it was sent.
  - That `PolicyRequired` carries the name the request sent as `FieldPath` (the sole key when it sent none), never
    the CLR type name: the caller chose a key and never saw the type behind it. A joined target that requires a
    policy is named the same way, by the `Target` the request wrote, here and by the `joinSources` overloads
    (section 13).
  - The asynchronous methods are `async`: a null argument, an unknown `From` and every refusal arrive in the task.
- `ToListAsync(Segment)` returns `SegmentResult<dynamic>`, and its rows are whole entities of the source's type,
  exactly the rows of the typed `ToListAsync<T>(Segment)`: with `Selects`, a member not named holds its default
  (section 9). They are not the nested rows `ToListDynamic` projects.
- A typed call never reads `From`: `db.Orders.ToListAsync(filter)` queries orders whatever `filter.From` says, and
  refuses nothing. So do the `IEnumerable<T>` methods, `PolicyQueryable<T>` and a joined query. Bind a request to a
  typed method only where the host chose the table.
- Build the dictionary for each request, from that request's own `DbContext`. A dictionary of `db.Orders` built once
  for the application shares one context between concurrent requests, and EF Core refuses the second query ("A
  second operation was started on this context instance").
- Without a policy the dictionary is the whole allow-list: a caller reads every row of every key, as a root or
  through a join. Guard a public endpoint with `sources.ApplyPolicy(context)` (section 13).

