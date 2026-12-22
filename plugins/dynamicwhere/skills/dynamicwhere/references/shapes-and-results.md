<!-- Generated from llms.txt section 2 by build/skill/generate.mjs. Do not edit. -->

## 2. Shapes and results

Three request shapes. Each is a plain class with public get/set properties and no JSON attributes.

- `Filter`  — where → order → page → select, one query; returns `FilterResult<T>`
- `Summary` — where → group + aggregate → having → order → page, one query; returns `SummaryResult`
- `Segment` — several condition sets combined with Union / Intersect / Except into one query, then ordered, paged
  and projected like a filter; returns `SegmentResult<T>`

Unset enum properties take member 0. Lists start empty unless the property type has `?`.

```
Core — DynamicWhere.ex.Classes.Core
Class           Property            Type                  Default     Meaning
JoinBy          Sort                int                   0           order in Joins; unique among Joins
                Type                JoinType              Inner       Inner=0 or Left=1
                Target              string?               null        key in joinSources dictionary (case-insensitive when unambiguous)
                Alias               string?               null        valid non-reserved C# identifier; unique (case-insensitive) and not a root member/alias
                On                  List<JoinCondition>   []          1 to 8 equality key pairs combined with AND
JoinCondition   LeftField           string?               null        scalar path on TRoot or an earlier join alias (<alias>.<Path>)
                RightField          string?               null        scalar path on target entity (never prefixed with target's own alias)
Condition       Sort                int                   0           order in its group; unique among that group's Conditions
                Field               string?               null        member path on T; required
                DataType            DataType              Text        predicate form and value parsing (section 4)
                Operator            Operator              Equal
                Values              List<object>          []          operands; count fixed by Operator; null is read as []
ConditionGroup  Sort                int                   0           order among sibling sub-groups; unique among them
                Connector           Connector             And         joins every child of this group
                Conditions          List<Condition>       []
                SubConditionGroups  List<ConditionGroup>  []          nests to any depth
GroupBy         Fields              List<string>          []          >= 1 paths, unique (case-insensitive), each ending on a simple type
                AggregateBy         List<AggregateBy>     []          optional
AggregateBy     Field               string?               null        member path on T (or <alias>.<Path> with Joins); may be omitted only for Count
                Alias               string?               null        required identifier; names the result column
                Aggregator          Aggregator            Count
OrderBy         Sort                int                   0           lower applies first; duplicates allowed, ties keep list order
                Field               string?               null        member path on T; required
                Direction           Direction             Ascending
PageBy          PageNumber          int                   0           1-based; must be >= 1
                PageSize            int                   0           must be >= 1
ConditionSet    Sort                int                   0           order of the set operations; unique in the Segment
                Intersection        Intersection?         null        required on every set but the lowest Sort (ignored there)
                ConditionGroup      ConditionGroup        new()       this set's where
```

```
Complex — DynamicWhere.ex.Classes.Complex
Filter          From                string?               null        3.8.0. the root source's name, read only by a call on a dictionary of
                                                                      named sources (section 6, From) or on PolicySources (section 13). A
                                                                      call on IQueryable<T>, IEnumerable<T>, PolicyQueryable<T> or a joined
                                                                      query never reads it
                Joins               List<JoinBy>?         null        null/[] = single-entity fast path; requires joinSources overload when non-empty
                ConditionGroup      ConditionGroup?       null        null = no where
                Selects             List<string>?         null        null = whole entities (with Joins: the root's own columns and included
                                                                      navigations, and each alias whole); [] throws MustHasFields; typed
                                                                      Filter<T>/ToList<T> allows root fields only
                Orders              List<OrderBy>?        null        [] = no ordering; guarded: T's DefaultOrder (section 13)
                Page                PageBy?               null        null = every row
Summary         From                string?               null        3.8.0. as Filter.From
                Joins               List<JoinBy>?         null        optional dynamic joins executed before ConditionGroup, GroupBy and AggregateBy
                ConditionGroup      ConditionGroup?       null        where, before grouping
                GroupBy             GroupBy?              null        required; null is refused (3.5.0) as
                                                                      GroupByMustHasAtLeastOneField; it was
                                                                      ArgumentNullException
                Having              ConditionGroup?       null        each Condition.Field is an AggregateBy.Alias, not a path
                Orders              List<OrderBy>?        null        each Field is a GroupBy field or an Alias
                Page                PageBy?               null        pages the groups
Segment         From                string?               null        3.8.0. as Filter.From
                ConditionSets       List<ConditionSet>    []          [] = runs as ToListAsync(new Filter { Selects, Orders, Page })
                Selects             List<string>?         null        projected last, after ordering and paging
                Orders              List<OrderBy>?        []          applied in SQL to the combined rows; [] as for Filter
                Page                PageBy?               null        applied in SQL after ordering

Clone()         on Filter, Segment and Summary                        public since 3.3.0; deep copy, every node new,
                                                                      a condition's values shared in a new list
                                                                      with the original: the condition tree with its
                                                                      groups and conditions, the Selects list, each
                                                                      OrderBy, the Page, and a Summary's GroupBy with
                                                                      its AggregateBy list and its Having. A null
                                                                      branch stays null, and a null entry inside a
                                                                      list is copied as a null entry (3.3.0), so the
                                                                      refusal is the running method's and reads the
                                                                      same for a copy; it used to throw
                                                                      NullReferenceException. Use it to read one
                                                                      request again with a different page or order
                                                                      without editing what the caller handed in.
                                                                      From is copied with the rest (3.8.0).
```

```
Results — DynamicWhere.ex.Classes.Result
FilterResult<T>   PageNumber:int  PageSize:int  PageCount:int  TotalCount:int  Data:List<T>  QueryString:string?  Policy:PolicyTrace?
SummaryResult     a separate class, not a FilterResult: the same seven members with Data:List<dynamic>
SegmentResult<T>  : FilterResult<T>, no members of its own
FilterResult<dynamic> is what ToListDynamic and ToListAsyncDynamic return
SegmentResult<dynamic> is what ToListAsync(Segment) returns on a dictionary of named sources and on PolicySources
(3.8.0): the rows are whole entities of the source's type, held as dynamic (section 6, From)

PageNumber    Page.PageNumber; 0 when Page is null
PageSize      Page.PageSize; 0 when Page is null
TotalCount    counted before paging: rows matching the where (Filter), groups left after Having (Summary),
              rows left after the set operations (Segment)
PageCount     (int)Math.Ceiling((double)TotalCount / PageSize), or 1 when no Page was sent (0 with no rows),
              on FilterResult, SummaryResult and SegmentResult alike. Before 3.1.0 an unpaged Filter or Summary
              reported PageCount = TotalCount (one page per row) and an unpaged Segment with sets reported 0.
              Unpaged, PageNumber and PageSize stay 0 — except on a guarded query when DwCaps.DefaultPageSize is
              set, which gives it page 1 at min(DefaultPageSize, MaxPageSize); a context declaring a purpose that
              DwCaps.Purposes names takes both caps from that purpose where it sets them (3.4.0, section 12)
Data          the page. Typed rows are whole T objects even with Selects: unselected members keep constructor defaults
QueryString   with getQueryString: true, EF Core ToQueryString() of the data query (after order, page and projection;
              never the count query), otherwise null. Always null for Segment, which has no such parameter.
              On a non-EF source it holds the text "The given 'IQueryable' does not support generation of query strings."
              Under ApplyPolicy in the Strict tier, getQueryString: true throws QueryStringDenied
Policy        PolicyTrace written by the ApplyPolicy terminals (section 21); null otherwise. Under the Strict
              tier null too, unless DwPolicyOptions.IncludeTraceInResult is true (3.1.0); LastTrace still holds it
```

---

