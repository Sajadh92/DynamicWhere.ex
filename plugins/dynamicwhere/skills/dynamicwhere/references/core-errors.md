<!-- Generated from llms.txt section 8 by build/skill/generate.mjs. Do not edit. -->

## 8. Validation and core error strings

A broken rule throws `LogicException` (`DynamicWhere.ex.Exceptions`). The error string is `Message`; there is no
separate code property. Two constructors: `LogicException(string message)` and, since 3.1.0,
`LogicException(string message, string? subject)`, whose `Subject` carries what the refusal is about — a type
name, a field — so the message stays one of the fixed strings a caller matches on. Under `ApplyPolicy` a field is
named as the caller wrote it, so a `[DwAlias]` name is never replaced by the member behind it. `PolicyException`
derives from it, so catch `PolicyException` first.

### Every core error string

```
String                                                                 Raised when
ConditionMustHasValidFieldName                                         a Condition / OrderBy / GroupBy / AggregateBy / Having / Summary.Orders
                                                                       field is null or blank, or a path does not resolve on T; also a
                                                                       Selects entry that is null or blank (3.3.0; it was an
                                                                       ArgumentNullException). Under ApplyPolicy in the Strict tier,
                                                                       outside dry run, an unresolved path is a PolicyException
                                                                       instead (3.1.0, section 17)
ListOf[<list>]MustNotHasNullEntry                                      a list of the request shape holds a null entry (3.3.0). <list> is
                                                                       Conditions, SubConditionGroups, ConditionSets, Orders,
                                                                       AggregateBy, Joins or On, spelled as the shape declares it. Before 3.3.0 a
                                                                       null entry was a NullReferenceException from wherever it was
                                                                       first touched
FieldPath[<path>]StartsWithReservedName                                a Condition / OrderBy / GroupBy / AggregateBy / Selects path, or a
                                                                       [DwAlias] target, whose first segment is one of the parser's own
                                                                       words — new, iif, np, isnull, is, as, cast, true, false, null,
                                                                       whatever the letter case. Subject = that segment, trimmed. Not a
                                                                       member of ErrorCode: the string is built where the path is
                                                                       validated. 3.1.0, section 5. Since 3.6.0 also any segment that is
                                                                       a word the parser reads as an operator (and, not, mod, equal,
                                                                       ...), in every clause but a typed Selects
MustHasFields                                                          Select / SelectDynamic / Selects given an empty list
SelectTypeMustHaveParameterlessConstructor                             Select<T> / Filter.Selects on a T with no parameterless
                                                                       constructor — a positional record, most often. Also a
                                                                       guarded query where a member carries [DwNoSelect],
                                                                       because deny-select projects. Subject = T.Name.
                                                                       3.1.0; before it, an English sentence
JoinMustHasValidType                                                   Type is a number naming no JoinType
JoinSourcesRequiredWhenJoinsAreSpecified                               non-empty Joins passed to overload without joinSources
ListOfJoinsMustHasUniqueSortValue                                      duplicate Sort in Joins
JoinMustHasValidAlias                                                  Alias empty, non-identifier, or a word the parser keeps
                                                                       (any letter case): new iif np isnull is as cast true
                                                                       false null and andalso or orelse not mod eq equal ne
                                                                       neq notequal lt lessthan le lessthanequal gt
                                                                       greaterthan ge greaterthanequal
JoinAlias[<alias>]CollidesWithRootMember                               Alias matches a root property or [DwAlias]; not raised
                                                                       under DwTier.Strict for a value the caller may use in
                                                                       no clause
JoinAlias[<alias>]MustBeUnique                                         duplicate JoinBy.Alias (case-insensitive). <alias> is cut
                                                                       and escaped as <target> below (3.9.0)
JoinMustHasValidTarget                                                 Target null or whitespace
JoinTarget[<target>]NotFound                                           Target missing from joinSources (or ambiguous case match).
                                                                       <target> is at most the first 256 characters of the name,
                                                                       then … when it was longer, with its control, format and
                                                                       separator characters and any unpaired surrogate written
                                                                       as escapes: under ApplyPolicy since 3.8.0, everywhere
                                                                       since 3.9.0
JoinSource[<target>]ElementTypeMustBeReferenceType                     joinSources entry element type is a value type, or an
                                                                       entry that states no element type (3.9.0; a
                                                                       NullReferenceException until then). Under ApplyPolicy,
                                                                       also an entry that is not an IQueryable<T> of its own
                                                                       element type (3.8.0, section 17); DwTier.Strict answers
                                                                       each of these with JoinTargetDenied instead (3.9.0)
JoinSource[<target>]QueryProviderMismatch                              mixes EnumerableQuery and EF Core database IQueryable
JoinMustHasAtLeastOneOnCondition                                       JoinBy.On null or empty
JoinMustHasAtMost[8]OnConditions                                       more than eight On conditions
JoinConditionFieldCannotCrossCollection                                On key path traverses a collection
JoinConditionFieldMustBeComparableType                                 On key path ends on a non-scalar/complex type
JoinKeyTypes[<l>:<lt>]And[<r>:<rt>]AreIncompatible                     LeftField and RightField types cannot be unified
JoinSource[<target>]QueryFiltersMismatch                               IgnoreQueryFilters() on some joined queries and not others
TypedSelectField[<field>]CannotReferenceJoinedAlias                    typed Filter<T>/ToList<T>/ToListAsync<T> selects joined alias
JoinSource[<target>]MustBeOneQuery                                     two Join calls of one joined query hand over different
                                                                       queries under one target name, ignoring case. 3.7.0
JoinedQueryTakesNoClauseAfterPage                                      a joined query given Join, Where, Order, Page, Group or a
                                                                       summary after Page, or a filter bringing a condition, an
                                                                       order or a page. 3.7.0
JoinedQueryTakesJoinsThroughJoin                                       a filter or summary ending a joined query carries Joins.
                                                                       3.7.0
FromMustHasValidSource                                                 a request run on a dictionary of named sources names no
                                                                       source: From is null or blank and nothing stands in for it
                                                                       (the sole source of a one-entry dictionary; under
                                                                       ApplyPolicy, DefaultFrom, unless RequireFrom is set), or
                                                                       From is longer than 256 characters. 3.8.0, section 6
FromSource[<from>]NotFound                                             no source answers to From: no key matches, the key holds
                                                                       null, two keys equal it ignoring case, or From<T> asks for
                                                                       another row type than the source's. Under ApplyPolicy in
                                                                       the Strict tier, outside a dry run, a PolicyException
                                                                       FromSourceDenied instead (section 13). 3.8.0
FromSource[<from>]ElementTypeMustBeReferenceType                       the source From names has rows no request can run on: its
                                                                       element type is not a class, or is string or object, or
                                                                       the source is not an IQueryable<T> of its own element
                                                                       type. A host's mistake. Under ApplyPolicy in the Strict
                                                                       tier, outside a dry run, a PolicyException
                                                                       FromSourceDenied instead (section 13). 3.8.0
ConditionWithOperator[<Operator>]MustHasOnlyOneValue                   an operator other than those below has 0 or 2+ values
ConditionWithOperator[Between-NotBetween]MustHasOnlyTwoValues          Between / NotBetween without exactly 2 values
ConditionWithOperator[In-IIn-NotIn-INotIn]MustHasOneOrMoreValues       an In-family operator with no values
ConditionWithOperator[IsNull-IsNotNull]MustHasNoValues                 IsNull / IsNotNull with any value
InvalidFormat                                                          a Guid / Boolean / Date / DateTime value fails its check, or a
                                                                       Number value is not a literal the expression parser reads, or is
                                                                       one it cannot compare with the member (3.3.0, section 4)
AmbiguousDateFormat                                                    a Date / DateTime value that leads with a day or a month
                                                                       ("01/09/2026") and matches no declared format, or one two
                                                                       accepted formats read differently (section 4, Date formats).
                                                                       Subject = the field. 3.1.0
ConditionValuesAreNullOrWhiteSpace                                     defined but never thrown
AnyListOfConditionsMustHasUniqueSortValue                              two Conditions of one group (or Having group) share Sort
AnyListOfSubConditionsGroupsMustHasUniqueSortValue                     two SubConditionGroups of one group share Sort
GroupByMustHasAtLeastOneField                                          GroupBy.Fields empty; also a Summary whose GroupBy is null
                                                                       (3.5.0; it was an ArgumentNullException)
GroupByFieldsMustBeUnique                                              a group field repeated (case-insensitive), or two fields
                                                                       that are one column without their dots (3.6.0)
GroupByFieldCannotBeComplexType                                        a group field ends on a navigation or entity collection
GroupByFieldCannotBeCollectionType                                     a group field ends on a collection of collections
AggregationMustHasValidAlias                                           Alias is not an identifier, or (3.6.0) is a word the parser
                                                                       reads as an operator: and andalso or orelse not mod eq
                                                                       equal ne neq notequal lt lessthan le lessthanequal gt
                                                                       greaterthan ge greaterthanequal; or is new iif np isnull
                                                                       is as cast true false null while Having or Orders reads it
AggregationFieldMustBeSimpleType                                       an aggregate field ends on a navigation or entity collection
AggregationFieldCannotBeCollectionType                                 an aggregate field ends on a collection of collections
Aggregator[<Aggregator>]IsNotSupportedForFieldType[<TypeName>]         Sumation / Average on a non-numeric type, Minimum / Maximum on bool;
                                                                       <TypeName> is Type.Name, so a bool? member shows Nullable`1
AggregationAlias[<alias>]CannotBeUsedInGroupByFields                   an Alias equals a group field path, or the field without
                                                                       its dots (3.6.0), case-insensitive
AggregationAliasesMustBeUnique                                         an Alias repeated (case-insensitive)
OrderField[<field>]CannotEndOnCollectionOfComplexElements              an order path ends on a collection of entities
PageNumberMustBeGreaterThanZero                                        PageNumber <= 0
PageSizeMustBeGreaterThanZero                                          PageSize <= 0
SummaryOrderField[<field>]MustExistInGroupByFieldsOrAggregateByAliases a Summary order field is neither a group field nor an Alias
HavingField[<field>]MustExistInAggregateByAliases                      a Having field is not an Alias. In both, <field> is cut
                                                                       to 256 characters and escaped as a join <target> is (3.9.0)
ListOfConditionsSetsMustHasUniqueSortValue                             two ConditionSets share Sort
ConditionsSetOfIndex[1-N]MustHasIntersection                           a ConditionSet after the first (by Sort) has Intersection null
Unsupported combination of DataType '<DataType>' and Operator '<Operator>'.     a pair outside the section 4 table
```

The last one is a literal message; every other string above is a fixed code. Examples: `ConditionWithOperator[Equal]MustHasOnlyOneValue`,
`Aggregator[Sumation]IsNotSupportedForFieldType[String]`, `HavingField[UnitPrice]MustExistInAggregateByAliases`.

### Other exceptions a caller can see

```
ArgumentNullException          a null query or shape argument; a ConditionSet whose ConditionGroup is null. A null or
                               blank Selects entry was one until 3.3.0; it is ConditionMustHasValidFieldName now. A null
                               Summary.GroupBy (parameter "GroupBy") was one until 3.5.0; it is
                               GroupByMustHasAtLeastOneField now
NullReferenceException         until 3.6.0, in memory, a null reference navigation inside a path. A null element inside Conditions,
                               SubConditionGroups, ConditionSets, Orders or AggregateBy was one until 3.3.0; it is
                               ListOf[<list>]MustNotHasNullEntry now
PolicyException                PolicyRequired from the [DwEntity(RequirePolicy = true)] guard; every refusal under ApplyPolicy
ParseException                 System.Linq.Dynamic.Core.Exceptions.ParseException for input that passes validation but not
                               the parser: an enum name that is not a member, Contains on an enum-typed member, a Where
                               on a collection of simple values. No Number value reaches it since 3.3.0 (section 4)
InvalidOperationException      async terminal on a non-EF source; typed Select through a reference navigation in memory;
                               ordering by a non-comparable type in memory
EF Core / provider exceptions  unwrapped (for example SQLite NotSupportedException for ORDER BY on decimal)
```

- The engine catches nothing; everything reaches the caller unwrapped.
- Timing: composable methods throw at the call; async terminals at `await`; the dynamic terminals run the COUNT
  query before validating Orders, Page and Selects. A Segment validates every set and clause before its first query
  (3.1.0).

### Checks by shape, in order

```
From             on a dictionary of named sources only, before every other clause (3.8.0): shape not null, sources
                 not null (ArgumentNullException) → a name, of at most 256 characters → one source answers to it →
                 its rows are of a class, in an IQueryable<T> of that class → the RequirePolicy guard for that class
Selects          list not null (ArgumentNullException) → not empty → no null or blank entry → each resolves →
                 constructor (Select<T>)
Joins            before the other clauses: no null join or On entry → Type named → joinSources given →
                 Sort unique → then each join in Sort order: Alias identifier → not a root member → unique → Target not blank → found → of a class → one provider →
                 On has 1 to 8 pairs → each pair: both fields null/blank, left resolves and is a scalar, right the
                 same, types unify → and last, for the whole list, IgnoreQueryFilters on all or none
Condition        Field null/blank → Field resolves → value count → value format → DataType/Operator pair
ConditionGroup   Sort unique among Conditions → Sort unique among SubConditionGroups → each Condition in Sort order →
                 each sub-group in Sort order (recursively)
GroupBy          Fields not empty → each field: null/blank, resolves, unique, not complex → each AggregateBy:
                 Alias identifier → Field (unless Count) → simple type → aggregator valid for type → Alias not a group
                 field → Alias unique
OrderBy          Field null/blank → Field resolves → not ending on a collection of entities
PageBy           PageNumber >= 1 → PageSize >= 1
Filter           ConditionGroup → Orders → Page → Selects, each only when not null
Summary          GroupBy not null → GroupBy rules → Orders → Page → Having (count, format) → ConditionGroup → Having pairs
Segment          set Sort unique → Intersection on later sets → each set's ConditionGroup → Orders → Page → Selects
```

- **A null entry in a list is read before any of this (3.3.0).** Every method that takes a shape walks its lists for a
  null entry first: the composables `Where(ConditionGroup)`, `Order(List<OrderBy>)`, `Select`, `SelectDynamic`,
  `Group`, `Summary`, and every terminal for a Filter, a Segment and a Summary, sync and async. `Filter` and
  `FilterDynamic` compose `Where`, `Order` and `Select`, so each list is walked as that clause is reached. Under
  `ApplyPolicy` the walk runs at the top of the sanitizer, before the caps and before the gate, because it is about
  the request's shape and not about a policy decision — so a guarded Filter with a null `Orders` entry is refused
  before its condition group is validated, where an unguarded one reaches the condition group first. Refusals:
  `ListOf[Conditions]MustNotHasNullEntry`, `ListOf[SubConditionGroups]MustNotHasNullEntry`,
  `ListOf[ConditionSets]MustNotHasNullEntry`, `ListOf[Orders]MustNotHasNullEntry`,
  `ListOf[AggregateBy]MustNotHasNullEntry`, `ListOf[Joins]MustNotHasNullEntry` and `ListOf[On]MustNotHasNullEntry`
  (3.6.0), and `ConditionMustHasValidFieldName` for a `Selects` entry that is null
  or blank. A list that is itself null still means what it meant — most readers read it as empty.
- **A Summary's `GroupBy` is read first of all (3.5.0).** The same walk starts by refusing a Summary whose `GroupBy`
  is null with `GroupByMustHasAtLeastOneField`, before its lists, in every method that takes a Summary, guarded or
  not. So `GroupBy not null` above is a refusal, not an `ArgumentNullException`, and comes before any null entry.

---

