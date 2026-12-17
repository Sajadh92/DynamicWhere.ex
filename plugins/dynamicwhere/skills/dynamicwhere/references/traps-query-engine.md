<!-- Generated from llms.txt section 11 by build/skill/generate.mjs. Do not edit. -->

## 11. Traps — query engine

Each of these compiles, passes validation, and returns something other than what was meant.

1. **A `Segment` over a type with no primary key compares whole rows.** A keyed entity combines by row. A keyless
   entity type, or a query EF Core does not map to T, uses SQL `UNION` / `INTERSECT` / `EXCEPT`: identical rows
   collapse into one, and a column the database cannot compare (PostgreSQL `json`, SQL Server `xml`) fails the
   query even when it is not selected. Give the type a key, or map it without such columns.
2. **Typed `Select` still returns whole T objects.** Unselected members hold defaults and a serializer writes all of
   them (`"price": 0`, `"createdAt": "0001-01-01T00:00:00"`, `"category": {}`). Use `ToListDynamic` for a payload
   holding only the selected members.
3. **Negated operators never match null.** `NotEqual`, `NotIn`, `NotContains`, `NotStartsWith`, `NotEndsWith` and
   `NotBetween` all exclude rows whose member is null. Add an `IsNull` condition in an `Or` group to keep them.
4. **Validation rewrites the request objects you pass.** Paths are re-cased, null lists become empty, the first
   set's `Intersection` is cleared. Call `Clone()` on the shape before reusing it (3.3.0). (Guarded calls work on a clone.)
5. **Enum names in JSON need `JsonStringEnumConverter`.** Without it the body fails to bind. An omitted enum
   property silently becomes member 0: `Text`, `Equal`, `And`, `Ascending`, `Count`.
6. **A `DateTime` member reads a zoned value as server local time.** A value carrying `Z` or an offset is converted
   to the host's local time before comparing against a `DateTime` column; a `DateTimeOffset` column normalises to
   UTC instead. Send ISO 8601 in the convention the column stores. (Before 3.1.0 this trap was worse: dates were
   parsed in the server's culture, so `"01/02/2024"` meant different days on different servers. A day/month-first
   date is now refused with `AmbiguousDateFormat` unless the deployment declares its order.)
7. **`FirstOrDefault` and `LastOrDefault` return the minimum and maximum value**, not the first and last row.
8. **Each `Order(...)` call replaces the previous ordering.** Put every key in one `List<OrderBy>`.
9. **Some requests pass validation and then fail in the parser** with `System.Linq.Dynamic.Core.Exceptions.ParseException`:
   `Contains` / `StartsWith` / `EndsWith` on an enum-typed member, a `Where`
   directly on a `List<string>`, an enum name that is not a member.
   Treat `ParseException` as a 400 too. Number values no longer reach it (3.3.0, section 4): one the parser cannot read,
   or cannot compare with the member, is `InvalidFormat` at validation.
10. **Summary column names collide silently.** Two group fields ending in the same segment (`Name`, `Category.Name`)
    throw `InvalidOperationException` at run time, and an alias equal to a dot-stripped group field (`CategoryName`
    beside `Category.Name`) silently drops a column.
11. **In-memory sources behave differently from EF Core.** The async Filter and Segment terminals throw; typed `Select` through a
    reference navigation throws; a null navigation inside a path throws `NullReferenceException`; ordering by a
    navigation throws; `getQueryString` returns a placeholder sentence instead of SQL.
12. **`ToListAsync(filter, default)` is ambiguous (3.2.0).** `default` fits both `getQueryString` and the new
    `CancellationToken` overload, and the call does not compile. Write `false`, a token, or a named argument.
13. **`Selects: []` throws `MustHasFields`.** Omit the property (null) to return whole entities.
14. **A null inside `Values` is the empty string, not NULL.** Test for NULL with `IsNull` / `IsNotNull` and no values.
15. **`Page` does not order.** Paging without `Orders` returns whatever order the database chooses; always send an
    order with a page. `[DwEntity(DefaultOrder = ...)]` changes that only for a guarded query (3.1.0, section 13).
16. **Validation is not one pass before the query.** Each clause is checked as it is composed, so some invalid input is
    refused only after the database has been hit: `ToListDynamic` / `ToListAsyncDynamic` run the `COUNT` query before
    `Orders`, `Page` and `Selects` are validated. The `LogicException` is the same one either way; the round trip is
    not undone.
17. **A filter on a whole struct-typed member throws in the builder.** A condition whose `Field` is the struct itself
    (`"Name"` on a `LocalizedText` struct, not `"Name.Ar"`) fails with `InvalidOperationException` ("The binary
    operator NotEqual is not defined for the types '<the struct>' and 'System.Object'."): the null guard compares
    the struct with null. Guarded or not, in both tiers, in memory and on EF Core. Filter on the struct's members.
    Under a policy `[DwNoWhere]` on the member turns the error into a refusal, and since 3.4.0 it refuses a filter
    on the parts too (section 14); to keep the parts filterable, deny the member with
    `[DwDeny(PolicyFeature.Where, Overridable = true)]` and allow each part with a rule.
18. **`TextMatching.ILike` is a choice for the whole process (3.5.0).** `DwText.Configure` sets it once, and from then
    on the six pattern operators are rewritten in every condition this library adds to an EF Core query, whatever
    database the query reaches. A test suite running the same startup against SQLite, or a service that also reads
    another database through EF Core, fails translation with `InvalidOperationException` on every `IContains`,
    `IStartsWith` or `IEndsWith` and their negations. Choose it only in a process whose EF Core queries all go to
    PostgreSQL through Npgsql. Rows in memory and a provider wrapping EF Core's keep lowering, so they do not fail,
    and they do not use `ILIKE` either.
19. **A join changes what a row is (3.6.0).** `TotalCount`, paging and every aggregate run over joined rows. Order by a key
    of the side that repeats as well as the root's, and do not sum a root field across a one-to-many join.
20. **A joined query's orders do not reach a summary (3.7.0).** `joined.Order(...).ToList(summary)` and `.Group(...)`
    leave the chain's orders out, because they order rows; put the order in `Summary.Orders`. And under `ApplyPolicy`,
    `SelectRoot`, `Select` and `SelectDynamic` take `DwCaps.DefaultPageSize` when the chain has no `Page`, so
    `guarded.SelectRoot()` read whole is one page, not every row.

---

