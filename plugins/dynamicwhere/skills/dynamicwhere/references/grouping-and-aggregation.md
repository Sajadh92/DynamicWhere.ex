<!-- Generated from llms.txt section 7 by build/skill/generate.mjs. Do not edit. -->

## 7. Grouping and aggregation — Group<T>, Summary<T>, ToList(Summary)

```
Summary<T>            validate -> Where(ConditionGroup) -> GroupBy + aggregates -> Having -> order -> Skip/Take  -> IQueryable
ToList, ToListAsync   validate -> Where -> GroupBy + aggregates -> Having -> COUNT(groups) -> order -> Skip/Take -> SummaryResult
Group<T>              validate GroupBy -> GroupBy + aggregates                                                     -> IQueryable
```

```
GroupBy.Fields                  emitted                                                             row properties
["IsActive"]                    GroupBy("IsActive").Select("new (Key as IsActive, …)")              IsActive
["CreatedAt.Year"]              GroupBy("CreatedAt.Year").Select("new (Key as CreatedAtYear, …)")   CreatedAtYear
["IsActive", "Category.Name"]   GroupBy("new (IsActive, Category.Name)")
                                  .Select("new (Key.IsActive as IsActive, Key.Name as CategoryName, …)")
                                                                                                    IsActive, CategoryName
```

- Each row has one property per group field, named by the normalized path with the dots removed, holding the
  key's own type (an enum key stays an enum), then one property per `AggregateBy.Alias`, in list order. Rows are
  `DynamicClass` objects; `SummaryResult.Data` is `List<dynamic>`.
- **More than 1,000 sets of aliases (3.6.0).** The parser emits a type for each new set of column names and never unloads
  it, about 25 KB each. The first 1,000 sets of aggregate and join aliases a process meets are used as they are. A new set
  after that runs under fixed names (`QueryString` shows them) and its rows come back under the caller's, with the same
  columns in the same order through `dynamic`, `row["Total"]` and JSON, and no CLR property to find by reflection; such a row
  is not a `DynamicClass`. Applies to `ToList` / `ToListAsync` with a `Summary`, and with `Joins` to `ToListDynamic` /
  `ToListAsyncDynamic`, guarded or not. The composable `Summary`, `Group` and `FilterDynamic` still emit a type per set: do
  not give them aliases a caller chose.
- A null group key is its own group (`{ "categoryName": null, … }`).
- `ToListAsync(Summary)` counts and reads through EF Core's `CountAsync` and `ToListAsync` (3.2.0; it used to count
  synchronously). On a provider that is not EF Core's, rows in memory among them, it counts and reads synchronously.

```
Aggregator      Emitted per group                                  Field accepted                       Result type
Count           Count()                                            optional; validated if given, unused int
CountDistinct   Select(f).Distinct().Count()                       any simple type                      int
Sumation        Sum(f)                                             numeric                              as Sum(f): int -> int, decimal -> decimal
Average         Average(f)                                         numeric                              as Average(f): int -> double, decimal -> decimal
Minimum         Min(f)                                             simple, not bool / bool?             the field's type
Maximum         Max(f)                                             simple, not bool / bool?             the field's type
FirstOrDefault  Select(f).OrderBy($).FirstOrDefault()              any simple type                      the field's type: the SMALLEST value
LastOrDefault   Select(f).OrderByDescending($).FirstOrDefault()    any simple type                      the field's type: the LARGEST value
```

- **numeric** = byte, sbyte, short, ushort, int, uint, long, ulong, float, double, decimal and their nullable forms.
- **simple** = any primitive, string, decimal, DateTime, DateOnly, TimeOnly, DateTimeOffset, TimeSpan, Guid, enum,
  and their nullable forms.
- **Alias** must be an identifier: a letter (any script) or `_`, then letters, digits or `_`. Valid: `Total_Sales`,
  `Total2`, `المجموع`. Invalid (`AggregationMustHasValidAlias`): `Total Sales`, `Total-Sales`, `Total.Sales`,
  `1Total`, `""`. The Alias is checked before the Field, so an entry without an Alias always fails on the Alias.
- **Group and aggregate fields** must end on a simple type. A navigation, or a collection of entities, throws
  `GroupByFieldCannotBeComplexType` / `AggregationFieldMustBeSimpleType` (the element type is what is checked, so the
  `…CannotBeCollectionType` strings fire only for a collection of collections). A path through a collection to a
  scalar, or a collection of simple values, passes validation but gets no Any() / Select, so do not group or
  aggregate across a collection.
- **Fields that end in the same name group together (3.6.0).** `"Name"` with `"Category.Name"` is two columns, `Name` and
  `CategoryName`; it threw `InvalidOperationException("Sequence contains more than one matching element")`. What cannot be
  told apart is refused: two fields that become one column (`CategoryName` and `Category.Name`) with
  `GroupByFieldsMustBeUnique`, and an Alias equal to a field without its dots with
  `AggregationAlias[<alias>]CannotBeUsedInGroupByFields`, where one of the two columns used to disappear from the rows.
- **A value beneath an absent navigation is null (3.6.0)**, as a group key and in `Minimum`, `Maximum`, `Average`,
  `FirstOrDefault` and `LastOrDefault`, whose columns are then the nullable type. Grouping by `Category.Rank` with a row that
  has no category threw `InvalidOperationException("Nullable object must have a value.")`, as the first three aggregates did;
  the last two reported the type's default. `Sumation` is 0 where there is nothing to add.
- **Having.** `Summary.Having` is a `ConditionGroup` over the grouped rows. Each condition's Field must be an
  Alias (case-insensitive), else `HavingField[<field>]MustExistInAggregateByAliases`; a group field is not allowed.
  Value count, value format, Sort uniqueness, the null guard and the DataType/Operator table work as in a where.
  With no `AggregateBy`, every Having condition fails.
- **Summary.Orders.** Each Field must be a group field — dotted (`Category.Name`) or with the dots removed
  (`CategoryName`) — or an Alias, case-insensitive; else
  `SummaryOrderField[<field>]MustExistInGroupByFieldsOrAggregateByAliases`. Emitted as `<field without dots> asc|desc`,
  sorted by Sort, with no collection rewriting and no duplicate-Sort check.
- Summary validation order: `GroupBy` null (`GroupByMustHasAtLeastOneField`, 3.5.0) → a null entry in any list
  (3.3.0) → GroupBy and AggregateBy rules → Orders → Page → Having → ConditionGroup → Having DataType/Operator pairs.
  The first two run before anything reads the request, guarded or not; under `ApplyPolicy` at the top of the
  sanitizer.
- A Summary with no `GroupBy` (a body without `"groupBy"`) is refused as one with empty `fields` always was:
  `LogicException` `GroupByMustHasAtLeastOneField`, from `ToList` and `ToListAsync` with a Summary and the composable
  `Summary`, in both tiers. Until 3.5.0 it reached validation and left as `ArgumentNullException` (parameter
  `GroupBy`), which a host answers with a server error. Under a policy it is a `LogicException`, not a
  `PolicyException`, so `AuditRefusals` does not record it, and `PolicySimulator.Simulate` throws it (section 23).
  A null argument to `Group` is still `ArgumentNullException` for `groupBy`, guarded or not: `Group` takes the
  grouping itself, so a null one is a bad call rather than a malformed request.
- Aggregation runs in SQL on stored values. Under `ApplyPolicy`, transformed fields need `AllowAggregate`, every
  guarded summary is subject to the group floor (section 19), and `Caps.MaxAggregates` (default 50, 3.1.0) bounds how
  many `AggregateBy` entries one summary sends (section 12).

---

