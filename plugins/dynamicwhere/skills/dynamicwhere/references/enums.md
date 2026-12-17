<!-- Generated from llms.txt section 3 by build/skill/generate.mjs. Do not edit. -->

## 3. Enums — `DynamicWhere.ex.Enums`

Values are implicit, in declaration order. None is `[Flags]`. Numbers are what a JSON body sends when the
host has no string enum converter (section 9).

```
JoinType       Inner=0 Left=1
DataType       Text=0 Guid=1 Number=2 Boolean=3 DateTime=4 Date=5 Enum=6
Operator       Equal=0 IEqual=1 NotEqual=2 INotEqual=3
               Contains=4 IContains=5 NotContains=6 INotContains=7
               StartsWith=8 IStartsWith=9 NotStartsWith=10 INotStartsWith=11
               EndsWith=12 IEndsWith=13 NotEndsWith=14 INotEndsWith=15
               In=16 IIn=17 NotIn=18 INotIn=19
               GreaterThan=20 GreaterThanOrEqual=21 LessThan=22 LessThanOrEqual=23
               Between=24 NotBetween=25 IsNull=26 IsNotNull=27
Connector      And=0 Or=1
Aggregator     Count=0 CountDistinct=1 Sumation=2 Average=3 Minimum=4 Maximum=5 FirstOrDefault=6 LastOrDefault=7
Direction      Ascending=0 Descending=1
Intersection   Union=0 Intersect=1 Except=2
TextMatching   Lower=0 ILike=1                                          (3.5.0; process configuration, never sent)
```

- `Sumation` has one `m`. There are no `Sum`, `Avg`, `Min` or `Max` members.
- The `I` prefix means case-insensitive and exists only for text operators (`IEqual`, `IContains`, `IIn` …).
- `TextMatching` is not part of any request. It is set once for the process with `DwText.Configure`, and decides how
  the six case-insensitive pattern operators match: `Lower` (the default) lowers both sides, `ILike` uses PostgreSQL's
  `ILIKE` (section 4, Case-insensitive matching).
- `FirstOrDefault` / `LastOrDefault` return the smallest / largest value in the group, not the first / last row.

---

