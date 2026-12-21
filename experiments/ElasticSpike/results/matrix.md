# DynamicWhere.ex over LINQ to ES|QL — coverage matrix

Generated 2026-12-21 01:12 UTC. Elasticsearch server 9.6.0; Elastic.Clients.Elasticsearch 9.5.4; Elastic.Esql 0.11.0; DynamicWhere.ex 3.7.0.0 (unchanged, project reference); oracle EF Core Sqlite in memory. 500 rows per type, fixed seed.

Stages: **translate** = `ToEsqlString` renders the composable form; **execute** = Elasticsearch answers; **match** = rows equal EF Core on Sqlite for the same request (count, order when ordered, every column). `ok` pass, `FAIL` fail, `n/a` no composable form, `skip` an earlier stage failed.

## Summary

Workaround cases are counted only under *Workarounds*, and *FullText* cases are informational: neither is counted in an area or the overall line.

| Area | Cases | Translate | Execute | Match | Fail on EF Core too |
|---|---:|---:|---:|---:|---:|
| Condition: Text | 23 | 23/23 (100%) | 23/23 (100%) | 23/23 (100%) | 0 |
| Condition: Number | 12 | 12/12 (100%) | 12/12 (100%) | 12/12 (100%) | 0 |
| Condition: Boolean | 3 | 3/3 (100%) | 3/3 (100%) | 3/3 (100%) | 0 |
| Condition: Date | 13 | 0/13 (0%) | 0/13 (0%) | 0/13 (0%) | 0 |
| Condition: Enum | 6 | 4/6 (67%) | 4/6 (67%) | 4/6 (67%) | 2 |
| Condition: Null | 9 | 9/9 (100%) | 9/9 (100%) | 9/9 (100%) | 0 |
| ConditionGroup | 4 | 3/4 (75%) | 3/4 (75%) | 3/4 (75%) | 0 |
| Order | 6 | 6/6 (100%) | 6/6 (100%) | 5/6 (83%) | 0 |
| Page | 2 | 0/2 (0%) | 0/2 (0%) | 0/2 (0%) | 0 |
| Select | 3 | 3/3 (100%) | 3/3 (100%) | 3/3 (100%) | 0 |
| Filter | 9 | 5/9 (56%) | 4/9 (44%) | 4/9 (44%) | 0 |
| Group | 4 | 3/4 (75%) | 3/4 (75%) | 1/4 (25%) | 0 |
| Summary | 5 | 3/4 (75%) | 1/5 (20%) | 1/5 (20%) | 0 |
| Segment | 3 | 0/3 (0%) | 0/3 (0%) | 0/3 (0%) | 0 |
| Join | 1 | 0/1 (0%) | 0/1 (0%) | 0/1 (0%) | 0 |
| **Overall** | 103 | 74/102 (73%) | 71/103 (69%) | 68/103 (66%) | 2 |
| Workarounds | 20 | 15/20 (75%) | 15/20 (75%) | 15/20 (75%) | 0 |
| FullText (informational) | 3 | 3/3 (100%) | 3/3 (100%) | 3/3 (100%) | 0 |

Translate counts only cases that have a composable form; execute and match count every case. *Fail on EF Core too* counts cases the library refuses on Sqlite as well: no gap of Elastic, but still counted as failures above.

## Failure causes, by cases blocked

The first failing stage of each case (workarounds and informational cases excluded).

| Cases | Cause | Examples |
|---:|---|---|
| 9 | translate: date literals arrive as DateTime.Parse(...), which LINQ to ES\|QL does not evaluate (EF Core folds it to a constant) | DateTime Equal (instant), DateTime NotEqual, DateTime GreaterThan |
| 7 | translate: Skip is not supported, so Page (any page, even page 1: Skip(0)) cannot translate | Page 1 of 10 (ordered), Page 3 of 10 (ordered), Filter composable (page 3) |
| 5 | translate: a member of a DateTime or Nullable (.Date, .Value, .Year) cannot be translated | Date Equal (by day), Date GreaterThan (by day), Date Between (by day) |
| 3 | translate: set operators Union/Intersect/Except are not supported (Segment) | Segment Union, Segment Intersect, Segment Except |
| 2 | execute: Count() over a grouped (STATS) query does not return a number, so Summary terminals fail | ToList(Summary) no page, ToList(Summary) page 1 of 2 |
| 2 | library, not Elastic (fails on EF Core too): Contains/StartsWith on an enum member: Dynamic LINQ refuses it | Enum Contains, Enum StartsWith |
| 2 | match: CountDistinct and FirstOrDefault are rendered as COUNT(*): wrong numbers, no error | Group by enum with CountDistinct, Group with FirstOrDefault |
| 1 | execute: a member of a DateTime or Nullable (.Date, .Value, .Year) cannot be translated | ToList(Summary) group by date year |
| 1 | execute: ToListAsync(Filter) calls EF Core's async operators directly, with no fallback for a non-EF provider | ToListAsync(Filter) no page |
| 1 | match: null ordering differs: ES\|QL puts nulls first on DESC, SQLite last (no NULLS FIRST/LAST in the request) | Order by nullable desc, Id |
| 1 | translate: GroupBy on a composite key (more than one field) is not supported | Group by two fields (Category, IsActive) |
| 1 | translate: Join: the joined row's parameter expression is not supported | Join Orders -> Customers (ToListDynamic) |

## Cases

| Case | Area | Translate | Execute | Match | ES\|QL or error | Note |
|---|---|---|---|---|---|---|
| Text Equal | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND name == "vintage 007 desk")` | 1 rows |
| Text IEqual | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND TO_LOWER(name) == "vintage 007 desk")` | 1 rows |
| Text NotEqual | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND name != "vintage 007 desk")` | 499 rows |
| Text INotEqual | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND TO_LOWER(name) != "vintage 007 desk")` | 499 rows |
| Text Contains | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND name LIKE "*Lamp*")` | 33 rows |
| Text IContains | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND TO_LOWER(name) LIKE "*lamp*")` | 71 rows |
| Text NotContains | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND NOT name LIKE "*Lamp*")` | 467 rows |
| Text INotContains | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND NOT TO_LOWER(name) LIKE "*lamp*")` | 429 rows |
| Text StartsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND name LIKE "Smart*")` | 31 rows |
| Text IStartsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND TO_LOWER(name) LIKE "smart*")` | 60 rows |
| Text NotStartsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND NOT name LIKE "Smart*")` | 469 rows |
| Text INotStartsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND NOT TO_LOWER(name) LIKE "smart*")` | 440 rows |
| Text EndsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND name LIKE "*Chair")` | 36 rows |
| Text IEndsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND TO_LOWER(name) LIKE "*chair")` | 61 rows |
| Text NotEndsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND NOT name LIKE "*Chair")` | 464 rows |
| Text INotEndsWith | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND NOT TO_LOWER(name) LIKE "*chair")` | 439 rows |
| Text In | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND ((name == "vintage 007 desk" OR name == "Vintage 042 Phone") OR name == "mini 099 desk"))` | 3 rows |
| Text IIn | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND (TO_LOWER(name) == "vintage 007 desk" OR TO_LOWER(name) == "vintage 042 phone"))` | 2 rows |
| Text NotIn | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND (name != "vintage 007 desk" AND name != "Vintage 042 Phone"))` | 498 rows |
| Text INotIn | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (name IS NOT NULL AND (TO_LOWER(name) != "vintage 007 desk" AND TO_LOWER(name) != "vintage 042 phone"))` | 498 rows |
| Text Equal on text field (Description) | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (description IS NOT NULL AND description == "A wireless and wireless item number 10")` | 1 rows |
| Text Contains on text field (Description) | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (description IS NOT NULL AND description LIKE "*wireless*")` | 120 rows |
| Text IContains on text field (Description) | Condition: Text | ok | ok | ok | `FROM products ⏎ \| WHERE (description IS NOT NULL AND TO_LOWER(description) LIKE "*wireless*")` | 120 rows |
| FullText: words in another order (Contains "wireless premium") | FullText | ok | ok | ok | `FROM products ⏎ \| WHERE (description IS NOT NULL AND description LIKE "*wireless premium*")` | LIKE 0 rows vs DSL match (operator and) 22 rows ⏎ 0 rows |
| FullText: inflected form (Contains "items", text holds "item") | FullText | ok | ok | ok | `FROM products ⏎ \| WHERE (description IS NOT NULL AND description LIKE "*items*")` | LIKE 0 rows vs DSL match (mapping's standard analyzer, no stemmer) 0 rows vs DSL match (english analyzer at query time) 500 rows ⏎ 0 rows |
| FullText: other case (Contains "WIRELESS") | FullText | ok | ok | ok | `FROM products ⏎ \| WHERE (description IS NOT NULL AND description LIKE "*WIRELESS*")` | LIKE 0 rows vs DSL match 120 rows ⏎ 0 rows |
| Number Equal (int) | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (stock IS NOT NULL AND stock == 50)` | 2 rows |
| Number Equal (double) | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (price IS NOT NULL AND price == 799.49)` | 1 rows |
| Number NotEqual | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (stock IS NOT NULL AND stock != 50)` | 498 rows |
| Number GreaterThan | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (price IS NOT NULL AND price > 500)` | 244 rows |
| Number GreaterThanOrEqual | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (stock IS NOT NULL AND stock >= 150)` | 130 rows |
| Number LessThan | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (price IS NOT NULL AND price < 25.5)` | 12 rows |
| Number LessThanOrEqual | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (stock IS NOT NULL AND stock <= 10)` | 25 rows |
| Number Between | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE ((price IS NOT NULL AND price >= 100) AND price <= 200)` | 51 rows |
| Number NotBetween | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (price IS NOT NULL AND (price < 100 OR price > 900))` | 95 rows |
| Number In | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (stock IS NOT NULL AND ((stock == 10 OR stock == 20) OR stock == 30))` | 4 rows |
| Number NotIn | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (stock IS NOT NULL AND ((stock != 10 AND stock != 20) AND stock != 30))` | 496 rows |
| Number GreaterThan on nullable (DiscountPrice) | Condition: Number | ok | ok | ok | `FROM products ⏎ \| WHERE (discountPrice IS NOT NULL AND discountPrice > 300)` | 112 rows |
| Boolean Equal true | Condition: Boolean | ok | ok | ok | `FROM products ⏎ \| WHERE (isActive IS NOT NULL AND isActive == true)` | 321 rows |
| Boolean Equal false | Condition: Boolean | ok | ok | ok | `FROM products ⏎ \| WHERE (isActive IS NOT NULL AND isActive == false)` | 179 rows |
| Boolean NotEqual | Condition: Boolean | ok | ok | ok | `FROM orders ⏎ \| WHERE (isPaid IS NOT NULL AND isPaid != true)` | 267 rows |
| DateTime Equal (instant) | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime Equal (instant) [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE createdAt == "2025-12-09T01:23:24.000Z"` | 1 rows |
| DateTime NotEqual | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime NotEqual [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE createdAt != "2025-12-09T01:23:24.000Z"` | 499 rows |
| DateTime GreaterThan | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime GreaterThan [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE createdAt > "2025-06-01T00:00:00.000Z"` | 103 rows |
| DateTime GreaterThanOrEqual | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime GreaterThanOrEqual [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE createdAt >= "2025-06-01T12:00:00.000Z"` | 103 rows |
| DateTime LessThan | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime LessThan [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE createdAt < "2023-03-01T00:00:00.000Z"` | 19 rows |
| DateTime LessThanOrEqual | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime LessThanOrEqual [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE createdAt <= "2023-03-01T06:30:00.000Z"` | 19 rows |
| DateTime Between | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime Between [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE (createdAt >= "2024-01-01T00:00:00.000Z" AND createdAt <= "2024-03-31T00:00:00.000Z")` | 38 rows |
| DateTime NotBetween | Condition: Date | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| DateTime NotBetween [workaround] | Condition: Date | ok | ok | ok | `FROM products ⏎ \| WHERE (createdAt < "2023-06-01T00:00:00.000Z" OR createdAt > "2025-06-01T00:00:00.000Z")` | 172 rows |
| Date Equal (by day) | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date Equal (by day) [workaround] | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date GreaterThan (by day) | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date GreaterThan (by day) [workaround] | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date Between (by day) | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date Between (by day) [workaround] | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| DateTime GreaterThan on nullable (ShippedAt) | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| DateTime GreaterThan on nullable (ShippedAt) [workaround] | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date Equal on nullable (ShippedAt) | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Date Equal on nullable (ShippedAt) [workaround] | Condition: Date | FAIL | FAIL | skip | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. | NotSupportedException: Type 'Nullable`1' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Enum Equal | Condition: Enum | ok | ok | ok | `FROM products ⏎ \| WHERE (status IS NOT NULL AND status == "Active")` | 176 rows |
| Enum NotEqual | Condition: Enum | ok | ok | ok | `FROM products ⏎ \| WHERE (status IS NOT NULL AND status != "Active")` | 324 rows |
| Enum In | Condition: Enum | ok | ok | ok | `FROM orders ⏎ \| WHERE (status IS NOT NULL AND (status == "Shipped" OR status == "Delivered"))` | 256 rows |
| Enum NotIn | Condition: Enum | ok | ok | ok | `FROM orders ⏎ \| WHERE (status IS NOT NULL AND (status != "Shipped" AND status != "Delivered"))` | 244 rows |
| Enum Contains | Condition: Enum | FAIL | FAIL | skip | ParseException: No applicable method 'Contains' exists in type 'CustomerTier' | fails on EF Core Sqlite too: ParseException: No applicable method 'Contains' exists in type 'CustomerTier' ⏎ ParseException: No applicable method 'Contains' exists in type 'CustomerTier' |
| Enum StartsWith | Condition: Enum | FAIL | FAIL | skip | ParseException: No applicable method 'StartsWith' exists in type 'EmployeeRole' | fails on EF Core Sqlite too: ParseException: No applicable method 'StartsWith' exists in type 'EmployeeRole' ⏎ ParseException: No applicable method 'StartsWith' exists in type 'EmployeeRole' |
| IsNull Text (Phone) | Condition: Null | ok | ok | ok | `FROM customers ⏎ \| WHERE phone IS NULL` | 139 rows |
| IsNotNull Text (Phone) | Condition: Null | ok | ok | ok | `FROM customers ⏎ \| WHERE phone IS NOT NULL` | 361 rows |
| IsNull Number (DiscountPrice) | Condition: Null | ok | ok | ok | `FROM products ⏎ \| WHERE discountPrice IS NULL` | 325 rows |
| IsNotNull Number (DiscountPrice) | Condition: Null | ok | ok | ok | `FROM products ⏎ \| WHERE discountPrice IS NOT NULL` | 175 rows |
| IsNull DateTime (ShippedAt) | Condition: Null | ok | ok | ok | `FROM orders ⏎ \| WHERE shippedAt IS NULL` | 244 rows |
| IsNotNull DateTime (ShippedAt) | Condition: Null | ok | ok | ok | `FROM orders ⏎ \| WHERE shippedAt IS NOT NULL` | 256 rows |
| IsNull int (ManagerId) | Condition: Null | ok | ok | ok | `FROM employees ⏎ \| WHERE managerId IS NULL` | 10 rows |
| Equal on nullable int (ManagerId) | Condition: Null | ok | ok | ok | `FROM employees ⏎ \| WHERE (managerId IS NOT NULL AND managerId == 3)` | 47 rows |
| NotEqual Text skips nulls (Phone) | Condition: Null | ok | ok | ok | `FROM customers ⏎ \| WHERE (phone IS NOT NULL AND phone != "+9647000000")` | 361 rows |
| Group AND of two | ConditionGroup | ok | ok | ok | `FROM products ⏎ \| WHERE ((category IS NOT NULL AND category == "Home") AND (price IS NOT NULL AND price > 300))` | 75 rows |
| Group OR of two | ConditionGroup | ok | ok | ok | `FROM products ⏎ \| WHERE ((category IS NOT NULL AND category == "Toys") OR (stock IS NOT NULL AND stock < 5))` | 108 rows |
| Group AND with nested OR | ConditionGroup | ok | ok | ok | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((status IS NOT NULL AND status == "Draft") OR (price IS NOT NULL AND price < 50)))` | 130 rows |
| Group three levels (OR > AND > OR) mixed types | ConditionGroup | FAIL | FAIL | skip | NotSupportedException: DateTime method Parse is not supported. | NotSupportedException: DateTime method Parse is not supported. |
| Group three levels (OR > AND > OR) mixed types [workaround] | ConditionGroup | ok | ok | ok | `FROM products ⏎ \| WHERE (discountPrice IS NULL OR ((category IS NOT NULL AND (category == "Electronics" OR category == "Office")) AND ((name IS NOT NULL AND TO_LOWER(name) LIKE "*phone*") OR createdAt > "2025-01-01T00:00:00.000Z")))` | 349 rows |
| Order single asc (unique Id) | Order | ok | ok | ok | `FROM products ⏎ \| SORT id` | 500 rows |
| Order single desc (Price, then Id) | Order | ok | ok | ok | `FROM products ⏎ \| SORT price DESC, id` | 500 rows |
| Order multi (Category asc, Price desc, Id asc) | Order | ok | ok | ok | `FROM products ⏎ \| SORT category, price DESC, id` | 500 rows |
| Order by date desc, Id | Order | ok | ok | ok | `FROM orders ⏎ \| SORT orderDate DESC, id` | 500 rows |
| Order by enum, Id | Order | ok | ok | ok | `FROM orders ⏎ \| SORT status, id` | 500 rows |
| Order by nullable desc, Id | Order | ok | ok | FAIL | `FROM products ⏎ \| SORT discountPrice DESC, id` | row 0 differ: elastic [Category=Outdoor\|CreatedAt=2025-04-08T08:03:48\|Description=A budget and wireless item number 1\|DiscountPrice=null\|Id=1\|IsActive=true\|Name=Ultra 001 Speaker\|Pric…] vs sqlite [Category=Toys\|C… |
| Page 1 of 10 (ordered) | Page | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. |
| Page 3 of 10 (ordered) | Page | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. |
| Page 1 of 10 (ordered) [workaround] | Page | ok | ok | ok | `FROM products ⏎ \| SORT price, id ⏎ \| LIMIT 10` | 10 rows |
| Page 3 of 10 (ordered) [workaround] | Page | ok | ok | ok | `FROM products ⏎ \| SORT price, id ⏎ \| LIMIT 30` | 10 rows |
| Select typed (Id, Name, Price) | Select | ok | ok | ok | `FROM products ⏎ \| KEEP id, name, price` | 500 rows |
| SelectDynamic (Id, Category, CreatedAt) | Select | ok | ok | ok | `FROM products ⏎ \| KEEP id, category, createdAt` | 500 rows |
| Select after Where+Order | Select | ok | ok | ok | `FROM products ⏎ \| WHERE (category IS NOT NULL AND category == "Office") ⏎ \| SORT price DESC, id ⏎ \| KEEP id, name, price` | 101 rows |
| Filter composable (no page) | Filter | ok | ok | ok | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((price IS NOT NULL AND price >= 50) AND price <= 400)) ⏎ \| SORT price DESC, id` | 111 rows |
| Filter composable (page 3) | Filter | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. |
| ToList(Filter) no page | Filter | ok | ok | ok | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((price IS NOT NULL AND price >= 50) AND price <= 400)) ⏎ \| SORT price DESC, id` | 111 rows, total=111 pages=1 |
| ToList(Filter) page 1 | Filter | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. |
| ToList(Filter) page 3 | Filter | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. |
| ToListAsync(Filter) no page | Filter | ok | FAIL | skip | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((price IS NOT NULL AND price >= 50) AND price <= 400)) ⏎ \| SORT price DESC, id` | InvalidOperationException: The provider for the source 'IQueryable' doesn't implement 'IAsyncQueryProvider'. Only providers that implement 'IAsyncQueryProvider' can be used for Entity Framework asynchronous operations. |
| ToListAsync(Filter) page 3 | Filter | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | InvalidOperationException: The provider for the source 'IQueryable' doesn't implement 'IAsyncQueryProvider'. Only providers that implement 'IAsyncQueryProvider' can be used for Entity Framework asynchronous operations. |
| ToList(Filter) with Selects | Filter | ok | ok | ok | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((price IS NOT NULL AND price >= 50) AND price <= 400)) ⏎ \| SORT price DESC, id ⏎ \| KEEP id, name, price, status` | 111 rows, total=111 pages=1 |
| ToListDynamic(Filter) with Selects | Filter | ok | ok | ok | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((price IS NOT NULL AND price >= 50) AND price <= 400)) ⏎ \| SORT price DESC, id ⏎ \| KEEP id, name, price, status` | 111 rows, total=111 pages=1 |
| ToList(Filter) page 3 [workaround] | Filter | ok | ok | ok | `FROM products ⏎ \| WHERE ((isActive IS NOT NULL AND isActive == true) AND ((price IS NOT NULL AND price >= 50) AND price <= 400)) ⏎ \| SORT price DESC, id ⏎ \| LIMIT 30` | 10 rows, total=111 pages=12 |
| Group by one field, five aggregates | Group | ok | ok | ok | `FROM products ⏎ \| STATS cnt = COUNT(*), total = SUM(price), avg = AVG(price), low = MIN(price), high = MAX(stock) BY category` | 5 rows |
| Group by two fields (Category, IsActive) | Group | FAIL | FAIL | skip | NotSupportedException: GroupBy key expression type MemberInitExpression is not supported. | NotSupportedException: GroupBy key expression type MemberInitExpression is not supported. |
| Group by enum with CountDistinct | Group | ok | ok | FAIL | `FROM orders ⏎ \| STATS buyers = COUNT(*) BY status` | rows differ: elastic [Buyers=117\|Status=Pending] vs sqlite [Buyers=110\|Status=Delivered] |
| Group with FirstOrDefault | Group | ok | ok | FAIL | `FROM employees ⏎ \| STATS count = COUNT(*) BY department` | rows differ: elastic [AnyLevel=0\|Department=Finance] vs sqlite [AnyLevel=1\|Department=Finance] |
| Summary composable (Where, Having, Order) | Summary | ok | ok | ok | `FROM products ⏎ \| WHERE (price IS NOT NULL AND price > 10) ⏎ \| STATS cnt = COUNT(*), total = SUM(price), avg = AVG(price), low = MIN(price), high = MAX(stock) BY category ⏎ \| WHERE (cnt IS NOT NULL AND cnt > 50) ⏎ \| SORT total DESC` | 5 rows |
| ToList(Summary) no page | Summary | ok | FAIL | skip | `FROM products ⏎ \| WHERE (price IS NOT NULL AND price > 10) ⏎ \| STATS cnt = COUNT(*), total = SUM(price), avg = AVG(price), low = MIN(price), high = MAX(stock) BY category ⏎ \| WHERE (cnt IS NOT NULL AND cnt > 50) ⏎ \| SORT total DESC` | InvalidCastException: Object must implement IConvertible. |
| ToList(Summary) page 1 of 2 | Summary | ok | FAIL | skip | `FROM products ⏎ \| WHERE (price IS NOT NULL AND price > 10) ⏎ \| STATS cnt = COUNT(*), total = SUM(price), avg = AVG(price), low = MIN(price), high = MAX(stock) BY category ⏎ \| WHERE (cnt IS NOT NULL AND cnt > 50) ⏎ \| SORT total DESC ⏎ \| LIMIT 2` | InvalidCastException: Object must implement IConvertible. |
| ToListAsync(Summary) page 2 of 2 | Summary | FAIL | FAIL | skip | NotSupportedException: 'Skip' is not directly supported in ES\|QL. Use SORT with pagination instead. | InvalidCastException: Object must implement IConvertible. |
| ToList(Summary) group by date year | Summary | n/a | FAIL | skip | terminal only: no composable form | NotSupportedException: Type 'DateTime' uses a custom JsonConverter and cannot be used as an ES\|QL entity type. ES\|QL requires property-based serialization. |
| Segment Union | Segment | FAIL | FAIL | skip | NotSupportedException: Method 'Queryable.Union' is not supported in ES\|QL translation. | InvalidOperationException: The provider for the source 'IQueryable' doesn't implement 'IAsyncQueryProvider'. Only providers that implement 'IAsyncQueryProvider' can be used for Entity Framework asynchronous operations. |
| Segment Union [workaround] | Segment | ok | ok | ok | `FROM products ⏎ \| WHERE ((category IS NOT NULL AND category == "Home") OR (price IS NOT NULL AND price > 500)) ⏎ \| SORT id` | 300 rows |
| Segment Intersect | Segment | FAIL | FAIL | skip | NotSupportedException: Method 'Queryable.Intersect' is not supported in ES\|QL translation. | InvalidOperationException: The provider for the source 'IQueryable' doesn't implement 'IAsyncQueryProvider'. Only providers that implement 'IAsyncQueryProvider' can be used for Entity Framework asynchronous operations. |
| Segment Intersect [workaround] | Segment | ok | ok | ok | `FROM products ⏎ \| WHERE ((category IS NOT NULL AND category == "Home") AND (price IS NOT NULL AND price > 500)) ⏎ \| SORT id` | 51 rows |
| Segment Except | Segment | FAIL | FAIL | skip | NotSupportedException: Method 'Queryable.Except' is not supported in ES\|QL translation. | InvalidOperationException: The provider for the source 'IQueryable' doesn't implement 'IAsyncQueryProvider'. Only providers that implement 'IAsyncQueryProvider' can be used for Entity Framework asynchronous operations. |
| Segment Except [workaround] | Segment | ok | ok | ok | `FROM products ⏎ \| WHERE ((category IS NOT NULL AND category == "Home") AND NOT (price IS NOT NULL AND price > 500)) ⏎ \| SORT id` | 56 rows |
| Join Orders -> Customers (ToListDynamic) | Join | FAIL | FAIL | skip | NotSupportedException: Expression type TypedParameterExpression (Parameter) is not supported. | NotSupportedException: Expression type TypedParameterExpression (Parameter) is not supported. |
