<!-- Generated from llms.txt section 5 by build/skill/generate.mjs. Do not edit. -->

## 5. Field paths

`Condition.Field`, `OrderBy.Field`, `GroupBy.Fields`, `AggregateBy.Field` and `Selects` entries are dotted paths
from T. Examples with T = Customer:

```
Path                              Where predicate generated
"TotalSpent"                      (TotalSpent != null && TotalSpent > 100)
"ContactInfo.Email"               (ContactInfo.Email != null && ContactInfo.Email == "a@b.c")
"RegisteredAt.Year"               (RegisteredAt.Year != null && RegisteredAt.Year == 2024)       any public property of a CLR type
"Orders.TotalAmount"              (Orders.Any(i1 => i1.TotalAmount != null && i1.TotalAmount > 100))
"Orders.ShippingAddress.Country"  (Orders.Any(i1 => i1.ShippingAddress.Country != null && i1.ShippingAddress.Country == "USA"))
"Orders.OrderItems.Quantity"      (Orders.Any(i1 => i1.OrderItems.Any(i2 => i2.Quantity != null && i2.Quantity > 2)))
```

- **Matching.** Segments are public instance properties, matched case-insensitively and rewritten to the
  declared name (`orders.totalamount` → `Orders.TotalAmount`). Fields and serializer names (`[JsonPropertyName]`,
  `[Column]`) are not recognized: camelCase works, snake_case does not. Spaces around segments and empty segments
  are removed (`"Orders . TotalAmount"`, `"Orders..TotalAmount"`). A path of only dots fails.
- **Names that look reserved.** A member named `Root`, `It` or `Parent`, in any case, is an ordinary segment, and so
  is an alias named `root`, `it` or `parent`. Before 3.1.0 System.Linq.Dynamic.Core read such a name as its context
  keyword: `Root.Name` and `It.Name` addressed the row's own `Name`, `Parent` threw `ParseException`, and an
  `AggregateBy.Alias` named `root`, `it` or `parent` failed in `Having` and `Summary.Orders`. Under `ApplyPolicy`
  the gate decided on the path the caller named while the query read the row's own column, so a denied value could
  be projected and a forced scope reached through such a navigation filtered the wrong column.
  - Expressions are parsed with the context keywords off, so `it`, `root` and `parent` name members like any other
    identifier. The parser's predefined type names name members too: `String`, `Boolean`, `Char`, `Byte`, `SByte`,
    `Int16`, `Int32`, `Int64`, `UInt16`, `UInt32`, `UInt64`, `Single`, `Double`, `Decimal`, `DateTime`,
    `DateTimeOffset`, `TimeSpan`, `Guid`, `Math`, `Convert`, `Uri`, `Object` and `Enum`.
- **Names the library refuses (3.1.0).** A path whose first segment is one of the parser's own functions or
  literals — `new`, `iif`, `np`, `isnull`, `is`, `as`, `cast`, `true`, `false`, `null`, whatever the letter case —
  throws `LogicException("FieldPath[<path>]StartsWithReservedName")`, with that first segment, trimmed, on
  `LogicException.Subject`.
  - Raised where a path is validated, so every clause a caller writes answers alike, guarded or not: condition
    fields, `Orders`, `Selects`, `GroupBy.Fields`, `AggregateBy.Field`, and the target of a `[DwAlias]` the caller
    names.
  - Only the first segment. `Owner.New` names the member, because the parser looks for a member after a dot. An
    alias named after one of these words still works: only the path it stands for is checked.
  - The words the parser reads as operators (3.6.0) — `and`, `andalso`, `or`, `orelse`, `not`, `mod`, `eq`, `equal`, `ne`,
    `neq`, `notequal`, `lt`, `lessthan`, `le`, `lessthanequal`, `gt`, `greaterthan`, `ge`, `greaterthanequal` — give the same
    code as any segment of a path, in conditions, `Orders`, `GroupBy`, `AggregateBy.Field` and a dynamic `Selects`. They used
    to raise `ParseException`. A typed `Selects` is built without the parser and still returns such a member.
  - Under `ApplyPolicy`, the Convenience tier and any dry run give that code. The Strict tier, outside a dry run,
    answers with the clause's `FieldDeniedFor*` code and `FieldPath` `"*"`, as it answers for every name it cannot
    use (section 17).
  - A `DefaultOrder` entry naming one refuses nothing: a guarded query drops it, as it drops an entry it cannot
    read, and `ValidateModel` reports it as an error (sections 13 and 20).
  - The parser used to answer instead, because it reads its own functions and literals before it looks for a
    member: `New`, `Iif`, `Np`, `IsNull`, `Is`, `As` and `Cast` raised its `ParseException`, `True` and `False` an
    `InvalidOperationException`, and `Null` was read as the null literal, so the query returned no rows and no
    error. A typed `Selects` entry naming such a member did work, because a typed projection is built without the
    parser; it is refused now too, so one rule covers every clause.
  - The remedy for such a column: rename the CLR property and map the column with `[Column("New")]`.
- **Errors.** A missing segment or a null / blank path throws `LogicException("ConditionMustHasValidFieldName")`,
  the same string for Condition, OrderBy, GroupBy, AggregateBy and, since 3.3.0, `Selects` paths — a null or blank
  `Selects` entry threw `ArgumentNullException` before. Under `ApplyPolicy` in the Strict tier, outside dry run, a path that matches
  nothing is refused like a denied field instead, with a `PolicyException` (3.1.0, section 17).
- **What counts as a collection:** arrays, `List<>`, `IList<>`, `ICollection<>`, `IEnumerable<>`, `HashSet<>`,
  `ISet<>`. Anything else (`IReadOnlyList<>`, `IReadOnlyCollection<>`, `Collection<>`, `ObservableCollection<>`, a
  class deriving from `List<T>`) is a plain object, so a path continuing past it throws ConditionMustHasValidFieldName.
- **Collections in a where.** The next segment resolves on the element type. Each collection level adds one
  `.Any(iN => ...)`, and the whole predicate (null guard and negation included) sits inside the innermost Any.
  Negation is per element: NotEqual on `Orders.Status` means "some order has a non-null, different status", not
  "no order has it". No `All()` or `!Any()` form exists. Two conditions on the same collection become separate
  Any() calls and can be satisfied by different elements.
- **Null navigations.** Whatever is beneath an absent navigation is null, in every clause. EF Core translates it to SQL
  nulls. In memory (LINQ to Objects) the library asks about each object on the path first, so Where, Order, SelectDynamic,
  Group and Summary answer as the database does (3.6.0; before, a null navigation threw `NullReferenceException`). A
  collection that is null in memory has no element for a condition or an order, and is null in a projection.
- **Ordering.** A path through a collection is reduced per collection segment (section 6, Order). Ordering by a
  whole reference navigation (`"Category"`) is accepted; EF Core orders by its key, while in memory it throws
  `InvalidOperationException("Failed to compare two elements in the array.")`.
- Having fields (aliases) and `Summary.Orders` fields (group fields or aliases) are result columns, not paths.

---

