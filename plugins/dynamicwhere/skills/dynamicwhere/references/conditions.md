<!-- Generated from llms.txt section 4 by build/skill/generate.mjs. Do not edit. -->

## 4. Conditions: operators, values, generated predicates

### DataType × Operator

A pair not listed throws `LogicException("Unsupported combination of DataType 'Guid' and Operator 'GreaterThan'.")`
when the predicate is built, after the value checks have passed.

```
DataType   Operators accepted
Text       Equal NotEqual Contains NotContains StartsWith NotStartsWith EndsWith NotEndsWith In NotIn,
           the I-variant of each of those ten, IsNull IsNotNull                        (no ranges)
Guid       Equal NotEqual In NotIn IsNull IsNotNull
Number     Equal NotEqual GreaterThan GreaterThanOrEqual LessThan LessThanOrEqual Between NotBetween
           In NotIn IsNull IsNotNull
Boolean    Equal NotEqual IsNull IsNotNull
DateTime   Equal NotEqual GreaterThan GreaterThanOrEqual LessThan LessThanOrEqual Between NotBetween
           IsNull IsNotNull                                                            (no In / NotIn)
Date       same as DateTime
Enum       Equal NotEqual In NotIn IsNull IsNotNull
           Contains NotContains StartsWith NotStartsWith EndsWith NotEndsWith          (no I-variants)
```

Pick the DataType from the member's CLR type. It is never checked against the member, so a mismatch is not
refused: `Guid` on a `string` member matches nothing, `Text` on a numeric member is converted by the parser.

```
Member type                              DataType    Notes
string                                   Text        also Enum, for a string column holding enum names
int long short byte decimal double …     Number      also works on an enum-typed member with its numeric value
bool / bool?                             Boolean
Guid / Guid?                             Guid
DateTime                                 DateTime    exact instant comparison
DateTime                                 Date        compares .Date on both sides
DateTime? / DateTimeOffset / DateTimeOffset? / DateOnly / DateOnly?
                                         DateTime    also Date; the predicate is built from the member's type
                                                     (3.1.0; before it, DataType.Date on DateTime? threw)
enum (stored as int or as string)        Enum        Equal NotEqual In NotIn IsNull IsNotNull; value by member name (any
                                                     case) or by number. Contains/StartsWith/EndsWith on an enum-typed
                                                     member throw ParseException ("No applicable method 'Contains' exists
                                                     in type '<Enum>'") whatever the storage
List<string> and other simple-value      —           a Where on the collection itself throws ParseException ("Operator '=='
collections                                          incompatible with operand types 'List`1' and 'String'"); ordering by it works
```

### Generated predicate

The predicate is a System.Linq.Dynamic.Core string. `f` is the member access, `V` the value after trimming and escaping.

```
Operator                         Predicate
Equal / NotEqual                 f != null && f == V                 f != null && f != V
Contains / NotContains           f != null && f.Contains(V)          f != null && !f.Contains(V)
StartsWith / NotStartsWith       f != null && f.StartsWith(V)        f != null && !f.StartsWith(V)
EndsWith / NotEndsWith           f != null && f.EndsWith(V)          f != null && !f.EndsWith(V)
I-variants (Text only)           f.ToLower() in place of f; V lowered in C# with string.ToLower() (server culture);
                                 under TextMatching.ILike (3.5.0) the six pattern I-variants then compile to ILIKE
                                 on EF Core (Case-insensitive matching, below)
In                               f != null && (f == V1 || f == V2 || ...)
NotIn                            f != null && (f != V1 && f != V2 && ...)
GreaterThan … LessThanOrEqual    f != null && f > V                  (>=, <, <=)
Between                          f != null && f >= V1 && f <= V2     inclusive; bounds used in the order given
NotBetween                       f != null && (f < V1 || f > V2)
IsNull / IsNotNull               f == null                           f != null

V by DataType   Text, Guid, Enum    "v"                 Number, Boolean   v (unquoted)
                DateTime            DateTime.Parse("canonical") for a DateTime member;
                                    DateTimeOffset.Parse("canonical") for a DateTimeOffset member
                Date                the same call with .Date on both sides; f becomes f.Date, or f.Value.Date
                                    where the member is nullable
```

- Every operator except IsNull / IsNotNull starts with `f != null &&`. Negated
  operators (NotEqual, NotIn, NotContains, NotBetween …) therefore never return rows whose member is null.
- The date types are the exception: since 3.1.0 they resolve the member's type first and emit the guard only
  where the member is actually nullable (section 4, Date / DateTime). Every other DataType still guards
  unconditionally.
- IsNull on a non-nullable value member matches nothing; IsNotNull matches everything. On a non-nullable date
  member of the entity itself the predicate is now the constant `false` / `true` rather than a comparison with
  null. Reached through a navigation, IsNull / IsNotNull test the navigation instead (Date / DateTime below).
- Values are trimmed; `\` and `"` are escaped. A value matches literally and cannot close the literal or inject
  predicate text. Values are inlined as literals, not SQL parameters.
- A list of more than 32 values (3.1.0) is nested as a balanced tree of flat chains of at most 32 terms, all joined by
  the same operator: 50 values of an `In` become `f != null && ((f == V1 || … || f == V25) || (f == V26 || … || f == V50))`.
  This covers `In`, `NotIn`, `IIn` and `INotIn` on Text and `In` / `NotIn` on Guid, Number and Enum. A list of 32 or
  fewer is written exactly as the table shows, so its predicate and SQL are unchanged, and a longer list returns the
  same rows.
  - Security fix. Before 3.1.0 every list was one flat chain, one level of nesting per value, and EF Core and the
    expression compiler walk that tree recursively: a condition carrying about seven hundred values overflowed the
    request thread's stack. A stack overflow ends the process, and no `catch` can stop it. Guarded and unguarded
    queries alike, since before 3.0.0.
  - Under `ApplyPolicy`, `Caps.MaxConditionValues` (default 1000) also bounds the values of one condition (section 12).
- `Between` with V1 > V2 matches nothing; `NotBetween` with V1 > V2 matches every non-null row.
- Plain text operators add no case handling: in memory they are ordinal; in SQL the provider and collation
  decide (SQLite: `==` and Contains case-sensitive, StartsWith/EndsWith case-insensitive for ASCII). The
  I-variants are case-insensitive everywhere. `ToLower()` on the column can defeat an index. On PostgreSQL,
  `TextMatching.ILike` (3.5.0) lets a `pg_trgm` index serve the six pattern I-variants (Case-insensitive matching,
  below).

### Values

Each element of `Values` is first normalized to a string:

```
Element                           Normalized to
null, JsonElement Null            ""
string                            itself
bool                              "true" / "false"
JsonElement String                its string
JsonElement Number                the raw token as sent ("1.50" stays "1.50")
JsonElement True / False          "true" / "false"
JsonElement Array / Object        the raw JSON text
DateTime                          "yyyy-MM-ddTHH:mm:ss.FFFFFFF", no zone marker (3.1.0; was "MM/dd/yyyy HH:mm:ss");
                                  "yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz" for a Kind Local value compared under DataType.DateTime
                                  with a DateTimeOffset member (3.1.0; see Date / DateTime below)
DateTimeOffset                    "yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz" (3.1.0)
DateOnly                          "yyyy-MM-dd" (3.1.0)
other IFormattable                ToString(null, InvariantCulture): 12.5 -> "12.5", Guid -> "D" form, enum -> member name
anything else                     ToString()
```

Then checked per DataType. A failed check throws `InvalidFormat` — or, for a date, `AmbiguousDateFormat`.

```
DataType   Check                                                    Send
Text       none                                                     a string; a null element is "" and matches empty strings only
Enum       none                                                     member name in any case ("Pending", "pending") or its number
Guid       Guid.TryParse                                            any Guid format: "D", upper-case, "N" (no hyphens)
Number     the parser's own grammar, then the member's type         a JSON number or numeric string: 12, -3.5, "15.5", "1e3";
           (3.3.0); invariant, not the server's culture             see the Number bullet below for what is refused
Boolean    bool.TryParse                                            true / false as JSON booleans or strings in any case; 1 and 0 fail
DateTime   ISO 8601 / year-first / a declared format (3.1.0)       ISO 8601: "2024-06-15T14:30:00", or with Z / an offset
Date       ISO 8601 / year-first / a declared format (3.1.0)       ISO 8601 date: "2024-06-15"; the time is dropped on both sides
```

- **Null:** a null element is `""`. Text and Enum compare with the empty string; every other DataType throws
  `InvalidFormat`. To test for NULL use `IsNull` / `IsNotNull` with `"values": []`.
- **Number (3.3.0 rewrote this):** the token is embedded unquoted exactly as sent, so a value is read the way the
  parser reads it rather than the way the host's culture does. Two steps.
  - **The grammar**, in the invariant culture, ASCII digits only: optional white space around it (space, tab, LF,
    VT, FF, CR, exactly what `TryParse` allowed), an optional minus, digits, an optional fraction (a point with a
    digit on both sides), an optional exponent (`e` or `E`, an optional sign, digits). No leading plus, no
    thousands separator, no trailing sign, no parentheses, no `NaN` and no `Infinity`. An integer — no fraction,
    no exponent — must fit `UInt64`, or `Int64` when negative. A real has no bound: `1e400` still reads as
    infinity.
    - A suffix (`5L`, `5m`, `5f`, `5d`), hex (`0x1F`), parentheses (`(5)`) and a minus standing apart from its
      digits (`- 5`) are refused as they always were, though the parser would read them. Nothing is accepted now
      that was not accepted before.
  - **The member**, in a `WHERE` condition only, for `Equal`, `NotEqual`, `In`, `NotIn`, `GreaterThan`,
    `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`, `Between` and `NotBetween`: the literal has to compare
    with the member the condition names. The parser itself is asked, against the member's **declared** type — a
    collection at the end of the path stands for itself, one along the path stands for its elements. Refused now,
    where the parser used to throw:
    - a literal written with a point and no exponent (`1.5`, `0.1`, `1.0`) on a **nullable** integral member
      (`int?`, `long?`, …). A non-nullable `int` still takes `1.5`, exactly as before, and an exponent form
      (`1e5`) still compares with an `int?`;
    - an exponent form (`1e5`, `1E-7`) on `decimal` or `decimal?`, and a real with more digits than a `decimal`
      holds (`79228162514264337593543950335.5`);
    - an integer above `Int64.MaxValue` on a signed integral member (`sbyte`, `short`, `int`, `long`, nullable or
      not): such a literal reads as a `ulong`, which none of them converts to. `byte`, `ushort`, `uint`, `ulong`,
      `float`, `double` and `decimal` take it;
    - a negative number on `ulong` or `ulong?`;
    - any number on a `string`, `bool`, `Guid`, `DateTime` or `char` member, or on a collection of simple values
      (`Scores` where `Scores` is a `List<int>`; `Lines.Quantity` still works, since the path steps through);
    - a nullable enum with an ordering operator. Equality works on it, and a non-nullable enum orders.
  - A `Having` condition reads the grammar and stops there: an alias names an aggregate, so there is no member
    type to ask the parser about.
  - Every refusal is `LogicException` with `InvalidFormat`. Nothing that ran before is refused now: every value
    refused is one the parser refused. Under `ApplyPolicy` it is the same in both tiers, and the gate still
    answers first — a denied field is `FieldDeniedForWhere` before any value is read.
  - Before 3.3.0 the check was `byte` / `short` / `int` / `long` / `float` / `double` / `decimal` `TryParse` in
    the host's culture. `"1,000"`, `"5-"`, `"+5"`, `".5"`, `"5."`, `"-.5"`, `"1.e5"`, `"NaN"`, `"Infinity"`,
    `"-Infinity"` and an integer past `UInt64` (or below `Int64` when negative) all passed validation and then
    threw `System.Linq.Dynamic.Core.Exceptions.ParseException`, which a host maps to a server error. `"1,5"`
    passed on a de-DE host and was refused on an en-US one. And `"NaN"` and `"Infinity"` were written into the
    expression as identifiers, so on a type with a member of that name the condition compared two columns.
  - A number a C# caller places in `Values` is still written in the invariant culture (the normalizer table
    above), so `12.5` is `"12.5"` on every host. `double.NaN` in `Values` is now `InvalidFormat`.
  - JavaScript's `JSON.stringify(0.0000001)` is `1e-7`, which a `decimal` member refuses. Send `"0.0000001"`.
- **Date / DateTime (3.1.0 rewrote this):** the predicate is built from the member's own type.
  - **Which texts are dates (3.1.0).** Read against explicit formats, never the lenient parser; the server's culture
    and calendar decide nothing.
    - Always accepted: ISO 8601 extended calendar dates — `"2026-09-01"` (also `"2026-9-1"`), optionally `T` or a
      space and a time (`"12:30"`, `"12:30:15"`, `"12:30:15.123"`), optionally `Z` or an offset (`"+03:00"`,
      `"+0300"`, `"+03"`) — and year-first dates `"2026/09/01"`, `"2026.09.01"` with the same optional time. A
      lowercase `t` or `z` and a comma before the fraction are accepted, and a fraction longer than seven digits (Go
      and Java write nine) is cut to seven, the 100 ns a `DateTime` holds.
    - The other ISO 8601 forms are `InvalidFormat`: basic (`"20260901"`), week (`"2026-W36-2"`), ordinal
      (`"2026-244"`) and reduced precision (`"2026-09"`, `"2026-09-01T12"`).
    - A numeric date that leads with a day or a month — `"01/09/2026"`, `"15/09/2026"`, `"09/15/2026"`,
      `"01.09.2026"`, `"01-09-2026"`, `"1/9/26"` — throws `AmbiguousDateFormat` whatever its numbers, with the field
      as `LogicException.Subject` (under `ApplyPolicy`, the name the caller wrote, so an alias is not undone). By
      shape, not value: refusing only the values with two readings would fail on the 5th of the month and pass on
      the 15th.
    - Anything else is `InvalidFormat`, including `"12:00"`, `"1/9"`, `"Sep 2026"`, `"1 September 2026"` — which
      the lenient parser used to accept as today at noon, a day of the current year (9 January or 1 September, by
      the host's culture), and 1 September.
    - A deployment declares a local form once at startup, and it is read with the invariant culture alongside ISO:
      `DwDates.Configure(o => o.Formats.Add("dd/MM/yyyy"))` makes `"01/09/2026"` 1 September everywhere. See
      "Date formats" below.
  - Validation and the builder read a value with the same reader and the member's own type, so a value that passes
    validation always builds.
  - A `DateTimeOffset` member is compared against a `DateTimeOffset` literal, normalised to UTC; a value carrying
    no zone is read as UTC, so `DataType.Date` names the day the caller wrote. On Npgsql `DataType.Date` becomes
    `date_trunc('day', col AT TIME ZONE 'UTC')`.
    - The member's day under `DataType.Date` is the provider's: its UTC day on PostgreSQL, where `timestamptz` keeps
      no offset, but the day in its own offset in memory (and on a provider that stores the offset, such as SQL
      Server `datetimeoffset`). A row at `2026-09-01T01:00+03:00` is 31 August on PostgreSQL and 1 September in
      memory. The value's day is always its UTC day, so send a date with no zone for a day comparison.
  - A `DateTime` member is compared against a `DateTime` literal and keeps the older time-zone behaviour: a value
    with `Z` or an offset converts to server local time first (on a +03:00 server `"2024-01-01T10:00:00Z"`
    compares as 13:00). Send it in the convention the column stores.
    - That is a `timestamp without time zone`. Where the column is a `timestamp with time zone` — what Npgsql 6
      and later map every `DateTime` to unless `Npgsql.EnableLegacyTimestampBehavior` is set — the provider takes
      only a UTC value and refuses such a query (`ArgumentException`, "a UTC DateTime is required", or "Cannot
      write DateTime with Kind=Unspecified"). Declare `DwDates.Configure(o => o.UtcDateTime = true)` (3.9.0): a
      `DateTime` member is then read as a `DateTimeOffset` member is and compared with a `DateTime` of `Kind`
      `Utc`. See "Date formats" below.
  - A nullable member is unwrapped under its guard (`f.Value`, `f.Value.Date`). A non-nullable member on the entity
    itself gets no guard, and `IsNull` / `IsNotNull` answer `false` / `true` — `WHERE FALSE` and no predicate on
    Npgsql, for `DateTime` and `DateTimeOffset` alike. Reached through a navigation (`Approval.ApprovedAt`), each
    navigation is guarded instead (`Approval != null && …`), and `IsNull` / `IsNotNull` test the navigation: a
    provider reads the member of a missing approval as NULL, and 3.0.0 answered by it the same way.
  - `Having` names an alias, so the type comes from the aggregate it stands for: `Minimum`, `Maximum`,
    `FirstOrDefault` and `LastOrDefault` have the member's type (nullable if the member is), and the predicate is
    built exactly as for that member. On Npgsql: `HAVING max(col) > TIMESTAMPTZ '…'`. Count, Sumation and Average
    aliases are never dates and keep the unconditional guard.
  - A `DateOnly` member (3.1.0) is compared as a day under both date data types, against a `DateOnly(y, m, d)`
    constructor — never `DateOnly.Parse`, which the runtime evaluates in the host's calendar and reads
    `"2026-09-01"` as the year 1483 on a Thai server. On Npgsql: `WHERE "Day" = DATE '2026-09-01'`.
  - Before 3.1.0 every comparison on a `DateTimeOffset` member threw — `InvalidOperationException` ("The binary
    operator NotEqual is not defined for the types 'System.DateTimeOffset' and 'System.Object'") on a
    non-nullable one, `ParseException` on a nullable one — `DataType.Date` on any nullable date member threw
    `ParseException` ("No property or field 'Date' exists in type 'DateTime?'"), and no comparison on a `DateOnly`
    member worked under either date data type (`IsNull` and `IsNotNull` did).
- A C# `DateTime`, `DateTimeOffset` or `DateOnly` placed in `Values` is written year-first (the normalizer table
  above) and then read like any other value; before 3.1.0 it took the month-first invariant form
  (`MM/dd/yyyy HH:mm:ss`), which is now refused.
  - A `DateTime` of `Kind` `Local` (`DateTime.Now`, or what Newtonsoft.Json makes of a string carrying an offset),
    compared under `DataType.DateTime` with a `DateTimeOffset` or `DateTimeOffset?` member — a `Having` alias over
    such a member's aggregate included — is written with its UTC offset (`2026-09-17T15:00:00+03:00`), so it
    filters on the moment it holds. Without the offset the member would read it as UTC, three hours away on a
    host at UTC+3, with no error.
  - Every other `DateTime` is written with no zone, as before: under `DataType.Date`, so `DateTime.Today` compares
    the day it was written for (with its offset, local midnight on the 17th is the 16th in UTC on a host ahead of
    UTC); on a `DateTime` member, which holds wall-clock time, and on a `DateOnly` member; and a `DateTime` of
    `Kind` `Utc` or `Unspecified`, which a `DateTimeOffset` member reads as UTC.
  - Text values, such as JSON strings bound by System.Text.Json, are never rewritten.
- **Enum:** a name that is not a member passes validation and throws `ParseException` when the query is built.
- In C#, `Values` is `List<object>`: `Values = { "Engineering" }` or `new List<object> { 1, 2 }`. A `List<string>`
  is not assignable.

### Date formats — `DwDates` (3.1.0)

```csharp
namespace DynamicWhere.ex.Source;

public sealed class DwDateOptions
{
    public IList<string> Formats { get; }   // .NET exact formats, read with InvariantCulture; read-only once configured
    public bool UtcDateTime { get; set; }   // 3.9.0. false; true: DateTime members hold UTC instants. Throws once configured
    public bool IsFrozen { get; }
}

public static class DwDates
{
    public static DwDateOptions Options { get; }   // frozen; declares nothing until configured
    public static bool IsConfigured { get; }
    public static void Configure(DwDateOptions options);
    public static void Configure(Action<DwDateOptions> configure);
    public static DwDateOptions Bind(this DwDateOptions options, IConfiguration section);   // extension
}
```

```csharp
DwDates.Configure(o => o.Formats.Add("dd/MM/yyyy"));                    // once, at startup

DwDates.Configure(new DwDateOptions().Bind(configuration.GetSection("DynamicWhere:Dates")));
// appsettings.json: { "DynamicWhere": { "Dates": { "Formats": [ "dd/MM/yyyy", "dd/MM/yyyy HH:mm" ] } } }

DwDates.Configure(o => o.UtcDateTime = true);                           // 3.9.0: DateTime columns are timestamptz
// appsettings.json: { "DynamicWhere": { "Dates": { "UtcDateTime": true } } }
```

- `UtcDateTime` (3.9.0), off by default. Off, a condition on a `DateTime` or `DateTime?` member compares wall-clock
  time, as in every release before: the value is a `DateTime` of no kind. On, such a member is read the way a
  `DateTimeOffset` member is — a value with no zone is UTC, a value with `Z` or an offset becomes the same instant in
  UTC — and is compared with a `DateTime` of `Kind` `Utc`, sent as a parameter. `DataType.Date` compares the UTC day
  on both sides: on Npgsql `date_trunc('day', col, 'UTC') = @p`.
  - Turn it on where the columns are `timestamp with time zone`. Without it Npgsql refuses every `DataType.DateTime`
    condition on such a member when the SQL is built and every `DataType.Date` one when it runs.
  - One setting for the whole model. On, Npgsql refuses a `DateTime` member whose column is declared `timestamp
    without time zone` ("Cannot write DateTime with Kind=UTC"), so a model holding both kinds of column has no
    setting for both: give the instants a `DateTimeOffset` member. A `date` column runs either way.
  - What it changes in meaning: a value with `Z` or an offset is its UTC instant and no longer the host's local wall
    time, forced predicates and scopes written that way included. On a host at UTC+3, `>= 2026-09-01T00:00:00+03:00`
    is from 31 August 21:00 UTC on, and from 1 September 00:00 off.
  - A C# `DateTime` in `Values`: `Kind` `Utc` or `Unspecified` is taken as UTC; `Kind` `Local` keeps its offset under
    `DataType.DateTime`, and under `DataType.Date` names the calendar day it was written for.
  - A `DateTimeOffset` or `DateOnly` member, and a `Having` alias whose type is not known, are read as before. A
    `Having` alias over `Minimum`, `Maximum`, `FirstOrDefault` or `LastOrDefault` of a `DateTime` member follows it.
  - A provider with no time zones (SQLite, the in-memory provider, LINQ to objects) compares the clock reading and
    ignores the kind of the stored value.
  - Bound from configuration as `UtcDateTime` beside `Formats`; setting it after `Configure` throws
    `InvalidOperationException`.

- Declared formats are accepted **in addition to** ISO 8601 and year-first dates, which every deployment accepts.
- `Configure` freezes the options and may be called once; a second call throws `InvalidOperationException`. Every
  query reads the formats without a lock.
- Refused at `Configure` with `ArgumentException`:
  - a blank or malformed format (`"'dd/MM/yyyy"`, `"q"`);
  - a format that cannot read back the text it writes, or reads a part of it back differently — `dd/MM/yyyy hh:mm`,
    a 12-hour clock with no `tt`, reads 4 PM as 4 AM;
  - a format with no year — `dd/MM`, `HH:mm`, `t` — which the parser would complete from the clock, so the same
    value would name a different date depending on when the query ran;
  - a format with a day but no month — `dd/mm/yyyy`, where `mm` is minutes;
  - two formats that read one text as different dates — `dd/MM/yyyy` beside `MM/dd/yyyy`, or `yyyy-dd-MM` against
    ISO;
  - a format whose own text ISO 8601 or a year-first date already reads — `yyyy-MM-dd`, `yyyy/M/d`,
    `yyyy-MM-dd HH:mm:ss`, `yyyy-MM-dd'T'HH:mm:ss'Z'` (3.1.0). Declaring one can only change what such a value
    means: a quoted `'Z'` is a letter, not a zone, so that format reads `12:00` as a wall time where ISO 8601 reads
    an instant. On a `DateTime` member the ISO reading converts to the host's local time, so off UTC the two
    readings differed and every such value was refused as `AmbiguousDateFormat` — on that host only. The refusal is
    the same on every host. Checked last, after the rules above, which name a sharper reason;
  - two formats that lead with the day and the month in opposite orders, even in different shapes —
    `dd/MM/yyyy HH:mm` beside `MM/dd/yyyy` would make `"01/09/2026 00:00"` 1 September and `"01/09/2026"`
    9 January. Declare one day/month order.
  - A format with a year but no day, such as `yyyy-MM`, is accepted and reads the 1st. So are `dd/MM/yyyy`,
    `dd/MM/yyyy HH:mm` and `dd MMM yyyy`: ISO 8601 reads none of them.
- `Bind` throws `InvalidOperationException`, at startup instead of leaving the defaults in force, for a key
  nothing answers to (`ErrorOnUnknownConfiguration`) such as a misspelt `Fromats`, and for a single value where the
  list belongs: `"Formats": "dd/MM/yyyy"`, or one environment variable `DynamicWhere__Dates__Formats`. Write
  `"Formats": [ "dd/MM/yyyy" ]`, or `DynamicWhere__Dates__Formats__0`. It also throws on frozen options.
- A value still has to match: with `dd/MM/yyyy` declared, `"09/15/2026"` is `AmbiguousDateFormat`.
- There is no per-condition format. A condition's value is read with the process-wide formats.

```
Value count, checked before the format (Condition and Having alike)
IsNull IsNotNull          0     else ConditionWithOperator[IsNull-IsNotNull]MustHasNoValues
Between NotBetween        2     else ConditionWithOperator[Between-NotBetween]MustHasOnlyTwoValues
In IIn NotIn INotIn       1+    else ConditionWithOperator[In-IIn-NotIn-INotIn]MustHasOneOrMoreValues
any other operator        1     else ConditionWithOperator[<Operator>]MustHasOnlyOneValue    e.g. ConditionWithOperator[Equal]MustHasOnlyOneValue
```

Each condition is checked in this order: Field, value count, value format, DataType/Operator pair.

### Case-insensitive matching — `DwText` (3.5.0)

```csharp
namespace DynamicWhere.ex.Enums;

public enum TextMatching { Lower = 0, ILike = 1 }

namespace DynamicWhere.ex.Source;

public sealed class DwTextOptions
{
    public TextMatching CaseInsensitive { get; set; }   // Lower by default; read-only once configured
    public bool IsFrozen { get; }
}

public static class DwText
{
    public static DwTextOptions Options { get; }   // frozen; Lower until configured
    public static bool IsConfigured { get; }
    public static void Configure(DwTextOptions options);
    public static void Configure(Action<DwTextOptions> configure);
    public static DwTextOptions Bind(this DwTextOptions options, IConfiguration section);   // extension
}
```

```csharp
DwText.Configure(o => o.CaseInsensitive = TextMatching.ILike);                 // once, at startup

DwText.Configure(new DwTextOptions().Bind(configuration.GetSection("DynamicWhere:Text")));
// appsettings.json: { "DynamicWhere": { "Text": { "CaseInsensitive": "ILike" } } }
```

- `Lower`, the default and the only behaviour before 3.5.0: both sides lowered, `f.ToLower().Contains(V)`, which a
  relational provider writes as `lower(col) LIKE …`. A `pg_trgm` GIN or GiST index on `col` cannot serve that.
- `ILike`: `IContains`, `INotContains`, `IStartsWith`, `INotStartsWith`, `IEndsWith` and `INotEndsWith` compile to
  PostgreSQL's `ILIKE` through Npgsql's `EF.Functions.ILike(DbFunctions, string, string, string)`, which such an
  index can serve. For `"ab"` on `Name`, on Npgsql:

```
IContains        i."Name" IS NOT NULL AND i."Name" ILIKE '%ab%' ESCAPE '\'
INotContains     i."Name" IS NOT NULL AND NOT (i."Name" ILIKE '%ab%' ESCAPE '\')
IStartsWith      i."Name" IS NOT NULL AND i."Name" ILIKE 'ab%' ESCAPE '\'
INotStartsWith   i."Name" IS NOT NULL AND NOT (i."Name" ILIKE 'ab%' ESCAPE '\')
IEndsWith        i."Name" IS NOT NULL AND i."Name" ILIKE '%ab' ESCAPE '\'
INotEndsWith     i."Name" IS NOT NULL AND NOT (i."Name" ILIKE '%ab' ESCAPE '\')
```

  - The predicate string is built and parsed exactly as the Generated predicate table says, and the parsed lambda is
    then rewritten: `f.ToLower()` followed by `Contains`, `StartsWith` or `EndsWith` with a constant becomes
    `EF.Functions.ILike(f, pattern, escape)`, with a backslash as the escape character. The pattern is the value as
    the condition sent it, trimmed and lowered, with every `\`, `%` and `_` in it escaped with a backslash, so it
    matches as text and never as a pattern: `IContains` with `Ab%_\c'd` is `ILIKE '%ab\%\_\\c''d%' ESCAPE '\'`.
  - The null guard stays in front, and a negation keeps its `NOT`.
  - Not rewritten: `IEqual`, `INotEqual`, `IIn` and `INotIn`, which stay `lower(col) = V`, served by an index on
    `lower(col)`; a `Having` condition, which stays lowered, since an aggregate uses no index; the case-sensitive
    operators; and any predicate the caller composed with LINQ beneath the library's `Where`: only the predicate the
    library parsed is rewritten.
  - It happens in `Where(Condition)` and `Where(ConditionGroup)`, so on every path that filters through them: a
    Filter, every set of a Segment (combined by key or unioned), a Summary's row filter and the forced predicates a
    guarded query injects, a condition through a collection path included, guarded or not.
  - Only a query EF Core's own provider translates is rewritten: the provider type
    `Microsoft.EntityFrameworkCore.Query.Internal.EntityQueryProvider`, from EF Core's own assembly. LINQ to objects,
    the `IEnumerable<T>` overloads and a provider that wraps EF Core's, such as LinqKit's `AsExpandable`, keep
    lowering.
  - `getQueryString` shows the `ILIKE` SQL; the predicate text and the builder are unchanged.
  - Against PostgreSQL 16 it returns the same rows as lowering, and as LINQ to objects, for all six operators over
    twelve ASCII values carrying `%`, `_`, `\` and quotes, through the plain, guarded and segment paths, and the
    planner uses a trigram index for `ILIKE` where it cannot for `lower() LIKE`.
- **The choice is the process's.** Every EF Core query in the process is rewritten, whatever database it reaches, so a
  process that also queries another database through EF Core — SQLite in tests, say — must not choose `ILike`: such a
  query fails translation with `InvalidOperationException` rather than matching wrongly (section 11, trap 18).
- `Configure` freezes the options. Choosing `ILike` resolves
  `Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.ILike(DbFunctions, string, string, string)` by name from
  `Npgsql.EntityFrameworkCore.PostgreSQL`; when that cannot be loaded, `Configure` throws `InvalidOperationException`,
  so a deployment without the provider refuses to start instead of failing its first search.
- `Configure` throws `ArgumentNullException` for null and `ArgumentException` for a value `TextMatching` does not
  define (`(TextMatching)7`).
- A later `Configure` asking for the choice in force does nothing, so a process starting several hosts — one
  `WebApplicationFactory` per test class — can run the same startup in each. One asking for a different choice throws
  `InvalidOperationException`: "Text matching is already configured as Lower. DwText.Configure is called once, at
  startup; a second call may only repeat it." `DwDates.Configure`, by contrast, refuses every second call.
- Setting `CaseInsensitive` on frozen options throws `InvalidOperationException`.
- `Bind` throws `InvalidOperationException` for a key nothing answers to (`ErrorOnUnknownConfiguration`), such as a
  misspelt `CaseInsensitiv`; for a value it cannot read as a `TextMatching`, such as `"ILikee"`; for a single value
  where the section belongs, `"DynamicWhere:Text": "ILike"`; and on frozen options. An absent section changes nothing.

### Groups and connectors

```
And   children joined with &&
Or    children joined with ||
```

- A group emits its `Conditions` in Sort order, then its `SubConditionGroups` in Sort order, each in parentheses:
  `(c1 && c2 && (sub1) && (sub2))`. Conditions always precede sub-groups, whatever their Sort values.
- A group has one connector. `A AND (B OR C)` is an And group holding A plus an Or sub-group holding B and C.
- A group with no condition at any depth emits nothing: as the root it filters nothing; as a sub-group it is skipped.
- Sort must be unique among a group's Conditions (`AnyListOfConditionsMustHasUniqueSortValue`) and, separately,
  among its SubConditionGroups (`AnyListOfSubConditionsGroupsMustHasUniqueSortValue`). A condition and a sub-group
  may share a Sort. The group's own Sort is never checked.

---

