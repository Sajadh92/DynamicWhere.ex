<!-- Generated from llms.txt section 9 by build/skill/generate.mjs. Do not edit. -->

## 9. JSON wire format

The shapes and results carry no JSON attributes or converters, and the query path serializes nothing: the host's
serializer binds the request and writes the result.

```
JSON body                                                   Bind to                   Pass to
["Id", "Category.Name"]                                     List<string>              Select, SelectDynamic
{ sort, field, dataType, operator, values }                 Condition                 Where
{ sort, connector, conditions, subConditionGroups }         ConditionGroup            Where
{ sort, field, direction } / [ … ]                          OrderBy / List<OrderBy>   Order
{ pageNumber, pageSize }                                    PageBy                    Page
{ fields, aggregateBy: [ { field, alias, aggregator } ] }   GroupBy                   Group
{ conditionGroup, selects, orders, page }                   Filter                    Filter, FilterDynamic, ToList, ToListAsync,
                                                                                      ToListDynamic, ToListAsyncDynamic
{ conditionGroup, groupBy, having, orders, page }           Summary                   Summary, ToList, ToListAsync
{ conditionSets: [ { sort, intersection, conditionGroup } ],
  selects, orders, page }                                   Segment                   ToListAsync
```

Each of the three shapes also takes `from` (3.8.0), a string naming the root source, and `Filter` and `Summary` take
`joins` (3.6.0, section 10). Only a call on a dictionary of named sources reads `from` (section 6):
`sources.ToListAsyncDynamic(filter)`, or `sources.ApplyPolicy(context).ToListAsyncDynamic(filter)` under a policy.

```jsonc
{ "from": "Products",                   // a key of the host's dictionary; trimmed, case ignored
  "selects": ["Id", "Name"],
  "page": { "pageNumber": 1, "pageSize": 25 } }
```

### Property names

- Keys are the C# property names. ASP.NET Core's defaults (`JsonSerializerDefaults.Web`) bind them
  case-insensitively, so `conditionGroup` and `ConditionGroup` both work, and write camelCase.
- Path strings (`field`, `fields`, `selects`) are case-insensitive per segment and trimmed; they are rewritten to
  the exact CLR names, and results use the rewritten names.
- `alias` becomes an output member name exactly as sent.

### Enums need a converter for names

The library ships no enum converter. Without one, `System.Text.Json` refuses enum names with `JsonException`
("The JSON value could not be converted to DynamicWhere.ex.Enums.Connector") — a 400 in ASP.NET Core. Either send
the numbers of section 3, or register `JsonStringEnumConverter`, which then accepts names in any case
(`"IContains"`, `"icontains"`) as well as numbers:

```csharp
// MVC controllers
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// minimal APIs
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
```

The same setting decides how results write enums: `policy.tier`, `decisions[].feature`, `decisions[].action`,
and enum-typed members and group keys in `data`.

### Omitted and empty values

- An omitted enum property silently takes member 0: `dataType` Text, `operator` Equal, `connector` And,
  `direction` Ascending, `aggregator` Count. An omitted `sort` is 0.
- Omitted or null `values` means `[]`. An `aggregateBy` entry may omit `field` only for Count.
- In Filter, Summary and Segment an omitted or null `conditionGroup`, `selects`, `orders`, `page` or `having` is
  skipped; an omitted `intersection` is null.
- An omitted, null or blank `from` (3.8.0) names nothing. A typed call never reads it. A dictionary call then takes
  the sole source of a one-entry dictionary, or under a policy `DefaultFrom`, and otherwise throws
  `FromMustHasValidSource` (sections 6 and 12).
- A shape written back as JSON carries the new member: `"from": null` when unset (3.8.0), as `"joins": null` has
  been since 3.6.0. A client that rejects unknown members of a stored or echoed request has to know it.
- `"selects": []` throws `MustHasFields` — omit the key instead. `"fields": []` throws `GroupByMustHasAtLeastOneField`.
- `"orders": []` and a group with no conditions change nothing. `"conditionSets": []` runs the segment as a plain filter.
  Under `ApplyPolicy` a Filter or Segment with no orders takes the type's declared `DefaultOrder`, if any
  (3.1.0, section 13); unguarded, no orders means no ordering.
- Inside a Segment, a set whose group has no conditions stands for every row: a `Union` with it returns every row, an
  `Intersect` with it changes nothing, and an `Except` of it returns nothing.
- A Summary with no `groupBy`, or `"groupBy": null`, throws `GroupByMustHasAtLeastOneField`, as `"fields": []` does
  (3.5.0). It used to throw `ArgumentNullException`, which a host answers as a server error.
- A `null` inside `values` is `""`, not SQL NULL (section 4).

### Results as JSON

```jsonc
{
  "pageNumber": 1,      // 0 when the request had no page, unless DwCaps.DefaultPageSize, or the DefaultPageSize of
                        // the purpose the context declares (3.4.0), gave a guarded query one
  "pageSize": 10,       // 0 when the request had no page, with the same exception
  "pageCount": 5,       // no page: 1, or 0 with no rows
  "totalCount": 42,     // before paging
  "data": [ ],
  "queryString": null,  // SQL only with getQueryString: true
  "policy": null        // ApplyPolicy terminals only; under the Strict tier only with IncludeTraceInResult (3.1.0):
                        // { "tier": "Convenience", "dryRun": false,
                        //   "decisions": [ { "fieldPath": "Email", "feature": "Select", "action": "Masked", "reason": "Mask" } ] }
}
```

```
data rows by method
ToList, ToListAsync (Filter)       T with every member. With selects, unselected members hold defaults (0, "", null,
ToListAsync (Segment)              "0001-01-01T00:00:00"); a selected reference navigation also carries its Id and is an
                                   empty object, not null, when missing. The same rows come from ToListAsync (Segment)
                                   on a dictionary of named sources (3.8.0), whose row type is the source's
ToListDynamic, ToListAsyncDynamic  no selects: the entity. With selects: only what was asked, nested by path —
                                   "Category.Name" -> { "category": { "name": … } }, "OrderItems.Quantity" ->
                                   { "orderItems": [ { "quantity": … } ] }; no Id added
ToList, ToListAsync (Summary)      one flat row per group: each group field with dots removed ("Category.Name" ->
                                   categoryName), then each alias
```

- Typed rows and `DynamicClass` rows (dynamic filters, unguarded summaries) are objects with properties, so the
  host naming policy applies: camelCase under ASP.NET Core defaults (`CategoryName` → `categoryName`).
- Under `ApplyPolicy`, a dynamic or summary row is rebuilt as an `ExpandoObject` when it carries a `[DwAlias]`
  column or the group floor applied (every guarded `ToList(Summary)` with the default floor). System.Text.Json writes
  `ExpandoObject` keys as they are, so those rows keep PascalCase and alias spelling (`{ "Name": "Ann", "dept": "Eng" }`)
  while the envelope is camelCase.

---

