<!-- Generated from llms.txt section 34 (part 2 of 2, start with version-history.md) by build/skill/generate.mjs. Do not edit. -->

### Limits by design

- `Segment` is async only. On a type with a primary key, `Except` needs a provider that translates a correlated
  `EXISTS`. A type with no primary key is combined with SQL `UNION` / `INTERSECT` / `EXCEPT`: it needs the operators
  the request uses, and every column to be comparable (section 6).
- `Select<T>` needs a public parameterless constructor on T. Records with only positional constructors, and
  classes whose constructors all take arguments, cannot be targets; use `SelectDynamic`.
- The I-variants call `ToLower()` on both sides. On a case-sensitive collation (PostgreSQL with the `C` locale) the
  database may not use an index for `LOWER(column)`; add a functional index or use the plain operators. On
  PostgreSQL, `TextMatching.ILike` (3.5.0, section 4) compiles the six pattern I-variants to `ILIKE`, which a
  `pg_trgm` index serves; `IEqual`, `INotEqual`, `IIn`, `INotIn` and `Having` stay lowered.
- `TextMatching` is one choice for the whole process (3.5.0, section 4). With `ILike`, the six pattern operators are
  rewritten in every condition the library adds to an EF Core query, whatever database the query reaches, so a process
  whose EF Core queries also reach a database other than PostgreSQL cannot use it: there they fail translation with
  `InvalidOperationException`. There is no per-query or per-context setting.
- A `ConditionSet` whose `ConditionGroup` is null is still an `ArgumentNullException`, not a `LogicException`
  (section 8). A `Summary` whose `GroupBy` is null is refused as a malformed request since 3.5.0.
- `[DwEntity(RefuseSelects = true)]` is read by guarded queries only (3.5.0, section 13): an unguarded query on such
  a type honours `Selects`, so pair the flag with `RequirePolicy`. So is `RefuseJoins` (3.6.0).
- `From` is read by the dictionary methods and `PolicySources` only (3.8.0, section 6). A typed call ignores it and
  refuses nothing, so a request bound to `db.Orders.ToListAsync(filter)` reads orders whatever its `from` says.
- A `Segment` run by `From` returns whole rows of the source's type, as the typed segment does (3.8.0). There is no
  dynamic projection of a segment: a member outside `Selects` holds its default.
- One dictionary is the list of roots and the list of join targets of a `From` request (3.8.0). To keep a table
  joinable and not a root, declare `[DwEntity(RefuseFrom = true)]`; for two separate lists, call `From<T>` and pass
  another dictionary to the `joinSources` overloads.
- `[DwEntity(RefuseFrom = true)]` hides nothing a join reaches, and only `PolicySources` reads it (3.8.0, section
  13). Pair it with `RequirePolicy`, and with `RefuseJoins` to close the type to callers.
- A source is governed by its own element type (3.8.0, section 13). One typed as a base class is read under the
  base type's policy, and nothing a derived type declares applies to it, whatever rows it holds.
- Each new choice or order of `Selects` in a dynamic projection, and of grouping fields, makes the parser emit a type that
  is never unloaded. These are bounded by the entity's members, not by the limit on aliases (section 6).
- Values are inlined as escaped literals, not SQL parameters. EF Core escapes them for SQL, so this is not an
  injection path, but every distinct value is a distinct statement and a separate plan-cache entry.
- A path through a collection means "any element matches". There is no `All()` and no negated `Any()`.
- A member whose name is one of the parser's own words — `new`, `iif`, `np`, `isnull`, `is`, `as`, `cast`, `true`,
  `false`, `null` — cannot be queried at all. No clause can name it as a path's first segment: the path is refused
  with `FieldPath[<path>]StartsWithReservedName` (section 5). Rename the CLR property and map the column with
  `[Column]`. Reached through a navigation (`Owner.New`) it is an ordinary member. A member named like one of the
  parser's operators (`Mod`, `Not`, `Equal`, ...) is refused wherever it stands in a path, and only a typed `Selects` reads it.
- A declared date format may not write text ISO 8601 or a year-first date already reads; `DwDates.Configure`
  refuses one (section 4). ISO 8601 and year-first dates are read on every deployment and cannot be turned off.
- A shadow property cannot be named by any clause, guarded or not: a field path names CLR members, and a shadow
  property has none, so the name matches nothing and is refused as an unknown name. Map it to a property, or reach
  it through a projection that assigns it with `EF.Property`.
- An alias spelled like another member of the same type is reported by `ValidateModel` (3.3.0). A generated row
  cannot carry one name twice, so the rename is not applied there and both columns keep their own names.
- A member no database can compute — a getter over columns, or an unmapped getter on an entity — cannot be
  filtered, ordered, grouped or aggregated under `Strict` on a source the library can read (3.3.0, section 17). Map
  it, or name the columns beneath it. A projection may still name it, because EF Core evaluates the last projection
  on the client. Under `Convenience` every clause still reaches the provider and still throws there.
- A column the model maps only on a subtype cannot be filtered, ordered, grouped or aggregated through the base type
  (3.3.0, section 17). EF Core translates a member against the type the query is over, so it fails there too: query
  the derived type, `Set<Merchant>()`.
- A second host configuring the same posture runs with the first host's `TokenVault`, `Services` and rule store
  instances (3.3.0, section 12). They are not compared and not replaced.
- A simulation has no source, so `PolicySimulator` and `/simulate` cannot refuse a path no database can compute;
  they show such a request running where the strict query refuses it (3.3.0, section 17).
- A condition's values are read once to validate their format and again to build the predicate. A value whose
  `ToString()` answers differently each time is validated as one value and queried as another; pass values that do
  not change. No policy decision reads a value's content — only how many there are.
- Summary rows flatten dotted group fields (`CategoryName`); `SelectDynamic` rows nest them (`Category.Name`).
- `Filter` applies `Orders` and `Page` on T before the projection, so order fields need not be selected.
- `getQueryString` needs an EF Core provider.
- Enum filtering works whether the column stores names or numbers: the parser converts the name to the enum value
  before EF Core translates it. `Contains` / `StartsWith` / `EndsWith` work only on string members.
- Cache configuration changes are eventually consistent: calls already running finish with the options they read.
- With no `Selects`, a guarded query over an entity leaves out every navigation EF Core does not own once a denial
  needs a projection (section 17), an included one too. Under Convenience, name the navigation in `Selects` to get
  it narrowed; under Strict, name its allowed fields.
- A forced scope declared on a list's element type filters the rows that hold the list, never its elements. Selects
  naming the list returns every element, those the scope excludes included, as in every release; a synthesized
  projection leaves such a list out. Scope the elements where the row is built.
- A member typed `object`, a framework interface or a collection that is not generic (`IEnumerable`, `ArrayList`,
  `Array`, an application's own) is opaque to the policy. It never asks for a projection; when one is needed anyway,
  a projected row, a row in memory, and an entity's converted column leave it out, and an entity's other columns
  keep it (what EF Core materializes itself holds no application object); and naming it
  returns whatever it holds. A converted column counts as able to hold anything when its type can: `object`, a
  `Dictionary<string, object>`, or a type with such a member. `BitArray`, `StringCollection`, `StringDictionary` and
  `NameValueCollection` hold values. A value converter that returns an application type through a column typed
  `object`, and an unmapped getter typed `object` over a private navigation, are opaque the same way: with nothing
  else denied the row comes back as loaded. Type the member as what it holds.
  A framework generic holding a policed type (`Dictionary<string, LineDto>`) has no paths beneath it: naming it is
  refused in both tiers where the core cannot narrow it (at the top of T, or on a row in memory), narrowed away
  under Convenience beneath a navigation, and a synthesized projection leaves it out.
- A projection builds the declared type. A query over the root of a hierarchy whose derived type declares a denied
  field comes back as root-type rows, the derived types' allowed fields dropped too; over an abstract root the typed
  terminals fail with `SelectTypeMustHaveParameterlessConstructor` and the dynamic ones return the root's members.
  Query the derived type (`OfType<T>()`) to keep its fields. Subtypes are read from the assemblies loaded
  when the query runs, which hold every type a row can have.
- Under a `"*"` deny, a member is kept whole only when every path beneath it the walk skips, one with no setter,
  on a subtype or past four segments, is one the policy names; around a cycle it never is. Otherwise it is
  narrowed, left out or refused.
- A member EF Core does not map counts as loaded and is read as its type, since its getter can hand out what EF
  Core loaded: a denied field in its type asks for a projection, which leaves the member out, since the projection
  cannot assign it. A getter that copies a denied column into a type with no denial is the application's to
  withhold.
- Rows in memory can be any loaded subtype, and the policy does not look at the rows. When a subtype of T declares
  a denied field, or a subtype or implementation of a member's type does, the rows are projected and their objects
  left out, even if no row is that subtype.
- A deny-family attribute on an override, or on a member a subtype hides with `new`, denies the base path for every
  subtype loaded, not only those the EF Core model maps: a view model deriving from an entity and overriding one of
  its members decides the entity's own path. Declare such a class apart from the entity to keep the path open.
- Types from an unloadable `AssemblyLoadContext` stay referenced by the policy's caches, so the context is not
  collected while the process runs.
- A method or property in a reshaping lambda that builds a query from captured values (a repository's query, a
  specification) runs once more per guarded read, when the guard reads what it returns; one that returns a different
  query on each call is enforced as it answered the guard.
- A provider that wraps EF Core's gets `AsNoTracking` only when its query's expression shows the EF Core root, as
  LinqKit's and DelegateDecompiler's do; one that hides it behind its own expression runs tracking.
- A member declared as a framework collection (`IEnumerable<string>`, `List<string>`) that holds an application's own
  collection class at run time is read as the framework type, so that class's own members are not read. Serializers
  write only the elements.
- On EF Core 6, a reshaped query whose projection EF Core 6 cannot translate (a count over `GroupBy`/`First`, a
  `SelectMany` over a captured query that builds its rows) fails guarded, where it ran unguarded; EF Core 7 and later
  translate it.
- A default order reaches a projected row only through columns of the entity its `Select` reads: a projection over
  an anonymous or other intermediate row takes no default.
- A path beneath a member whose type the framework declares (`Salary.Value`, `Born.Year`) can carry no
  attribute of its own. It takes that member's deny effects, operator restriction, cost and audit, and never its
  alias, required filter, forced scope or description (3.3.0, section 14); a rule naming the path itself still
  applies alongside. Where the member is transformed, such a path cannot be selected, grouped or aggregated at
  all: there is no member beneath it to apply the chain to.
- Past the attribute walk's four segments, which only a raised `Caps.MaxNavigationDepth` lets a request name, the
  member at a path's end is read for its own attributes (3.3.0, section 14), and what is declared about the
  queried entity itself is not read there, as it is not around a cycle: `[DwAlias]`, `[DwRequireWhere]`,
  `[DwForceWhere]`. A transformed member there cannot be a grouping key or an aggregated field, because a
  summary's own transform finds a generated row's columns by the type's list, which stops at four segments.
- A sort on a whole struct-typed member fails on EF Core however the projection builds it, since EF Core cannot
  order by a composite value; under `Strict` a constructor-built one is refused first (3.4.0). `[DwNoOrder]` on the
  member keeps it out of the query in both tiers.
- A transform the policy names no path to is applied to the rows by run-time type (3.3.0, section 18). A member
  typed `object`, or a collection that is not generic, says nothing about what it holds and is not read into.
  Type the member as what it holds.
- A simulation reads T as a source it cannot see into (section 23): every denial beneath a member counts, and a
  synthesized `Clause.Selects` keeps only members holding a value.
- A filter on a whole struct-typed member throws `InvalidOperationException` from the builder, guarded or not, in
  both tiers (section 11, trap 17). Filter on its members; under a policy `[DwNoWhere]` on the member makes it a
  refusal.
- A path through a member an application type's constructor builds with arguments cannot be filtered, ordered,
  grouped or aggregated on EF Core: under `Strict` it is refused (3.4.0, section 17), and elsewhere EF Core throws.
  Build the member with an initializer, which EF Core follows to the column.
- A typed selection leaves unbound a class navigation inside a struct, and a path beneath a framework-typed member
  (`Born.Year`, `Code.Length`), which a typed row cannot hold apart from the value above it (section 6). The dynamic
  terminals carry both as they are named.
- A struct a transform changed is written back where it was read from (3.4.0, section 18), so one that cannot be
  fails the query with `InvalidOperationException`: a struct held by a member with no setter, structs in a
  collection that cannot be written by position (`HashSet<T>`), a struct that is a dictionary's value. Give the
  member a setter, and hold such structs in a list or an array.
- A selection beneath a collection of structs that a projection builds with a collection initializer
  (`Pairs = new List<Pair> { new Pair { Shown = t.A, Hidden = t.B } }`) fails on EF Core with
  `InvalidOperationException` ("could not be translated"), guarded or not: the dynamic terminals always did, and
  since 3.4.0 the typed ones do too, where they returned each element whole (section 6). A list the projection
  reads from a query (`o.Lines.Select(l => new Pair { … }).ToList()`) is narrowed as named. Build the list from a
  query, or name the collection whole where nothing in it is denied.

---

