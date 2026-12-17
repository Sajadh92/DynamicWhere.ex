<!-- Generated from llms.txt section 18 by build/skill/generate.mjs. Do not edit. -->

## 18. Transforms

Transforms run in memory after rows materialize, on the returned instances. Every guarded query runs
`AsNoTracking`. WHERE, ORDER BY, GROUP BY and aggregates run in SQL on the real values.

```
Order  TransformKind  Attribute       Output                                          Valid member type
alone  Default        [DwDefault]     constant or type default, converted to member   any
1      Mutate         [DwMutate]      whatever Transform returns                      any it fits
2      Generalize     [DwGeneralize]  Round/Truncate/DatePart keep the value's type;   numeric; DateTime,
                                      Bucket returns string                           DateOnly, DateTimeOffset;
                                                                                      Bucket: string
3      Format         [DwFormat]      string                                          string
4      Mask           [DwMask]        string; Null strategy returns null              string; Null: reference or T?
5      Truncate       [DwTruncate]    string                                          string
```

- `[DwDefault]` short-circuits the chain: no other stage runs. Declaring it with any other transform
  attribute is a `ValidateModel` error.
- The chain's result must be assignable to the member's type, and null only fits a reference type or
  `Nullable<T>`. Otherwise the query throws `InvalidOperationException`, not `PolicyException`.
  - So a mask, format, truncate or `Bucket` on a `decimal` or `DateTime` member fails.
  - On such a member, use `[DwGeneralize]` (not `Bucket`) or `[DwDefault]`.
- Mask and Truncate read the value as text: a `string` as-is, an `IFormattable` via
  `ToString(null, CultureInfo.InvariantCulture)`, anything else via `ToString()`. Null stays null, except
  under `Fixed`.
- Only paths the result carries are transformed: every path when `Selects` is null, otherwise the
  selected paths and every path beneath a selected navigation.
  - Collections and navigations are followed, and null navigations are skipped.
  - An object shared by several rows is transformed once.
- The rows are also walked by run-time type (3.3.0), so a member that declares a transform attribute and was not
  transformed along a path the policy names is transformed by its own attributes, exactly once: an object reached
  both ways is not transformed twice. The walk of the declared types names the paths of four segments, and a
  value can sit where none of them goes — a `[DwMask]` member five segments down an included or in-memory graph
  (`B.C.D.E.Card`, while `B.C.D.Pin` four segments down was masked), a masked member only a subtype of the row's
  type declares (`Dog.Chip` on rows typed `Animal`, in memory or in a TPH hierarchy), a masked member of an
  object a dictionary holds, and the far side of a cycle — with no `Selects`, with a navigation named whole in
  `Selects`, and in a dynamic projection holding a real object. Each came back exactly as stored, at the default
  caps, under `Strict`.
  - Only members that declare a transform or an audit for Select, or that can lead to one, are read, so a
    navigation whose type can reach neither is never touched and a lazy loader behind it is not woken. A model
    that declares neither anywhere pays for no second pass at all.
  - The same pass reports each audited member it meets where the policy names no path to it, which the terminal
    records (3.3.0, section 22).
  - The transform is the member's own attributes. No rule can speak to such a member, since no path names it,
    which is the same answer as "no runtime rule can unmask a field" (section 32). A resolver built over no
    `AttributePolicyProvider` reads no attribute here either.
  - It carries only what the result carries, as the first pass does; it runs in a dry run, as transforms always
    have; and a transformed member with no setter fails the query with `InvalidOperationException`, as one along
    a named path does.
  - The trace records the path with its stages and the note
    `(declared on the member; no path of the policy names it)`.
  - Still a limit: a member typed `object`, or a collection that is not generic, says nothing about what it
    holds and is not read into.
- A transform is applied to a member. Beneath that member the value is another type — `Bonus.Value` is a decimal
  where `Bonus` is the member that is rounded — so there is no member to apply the chain to, and `Select`, `Group`
  and `Aggregate` on such a path are refused (3.3.0): `FieldDeniedForSelect`, `FieldDeniedForGroup`,
  `FieldDeniedForAggregate`, with a `Selects` entry dropped under `Convenience` as any field denied for Select is.
  So is a part of a struct member that is itself transformed (3.4.0): `Price.Amount`, with `[DwMask]` on `Price`.
  A part that declares its own transform (`[DwMask]` on `Price.Amount` itself) is transformed as any member is and
  stays selectable (below).
- A transformed member past the walk's depth is itself a member, so a row that carries it carries it transformed
  (3.3.0). `Selects` naming it returns it transformed, in a typed projection and in a generated row alike: the
  chains of the members a projection names past the walk are handed to the outbound walk beside the type's own
  list and applied by path. A grouping key and an aggregated field are columns of a generated row, which a
  summary's own transform finds by the type's list, and that list stops at four segments, so those two are
  refused: `FieldDeniedForGroup`, `FieldDeniedForAggregate`.
- `Where` and `Order` run on stored values wherever a member is reached from, so on both kinds of path they
  follow the member's own decision, as they do along a named path.
- A transformed member with no setter, or a path missing on the runtime type, throws
  `InvalidOperationException`.
- A transform declared on a member of an application's own struct is applied to the row (3.4.0). A struct is read
  as a copy, and the compiled setter used to unbox a second copy and write into that, so every mask,
  generalization, format, truncation, default or mutation on a struct's member, `Hash` and `Tokenize` included,
  landed on a temporary and the stored value was emitted: in both tiers, from rows in memory and from EF Core,
  typed and dynamic, whether the struct came back in a whole row or was selected whole. (A dynamic selection of a
  path beneath it builds an object of its own, and that one was transformed already.) The setter writes into the
  box in place now, and both passes of the walk write each changed struct back where it was read from, innermost
  first: into the member that held it, into its position in a list or an array, or into the outer struct that held
  it. A struct in a whole row or selected whole, nullable or not, a list or an array of structs, a struct inside a
  struct or inside a class navigation, and a struct past the walk's depth are all transformed, and a member the
  policy names is transformed once, by the pass along its path. A class member was never affected.
  - Fail-closed: a struct a transform changed that cannot be written back fails the query with
    `InvalidOperationException` rather than hand back the stored value. A struct held by a member with no setter
    ("…passes through a struct held by a member with no setter…"), structs in a collection that cannot be written
    by position, such as a `HashSet<T>` ("…Hold the structs in a list or an array."), and a struct that is a
    dictionary's value ("…cannot be written back where it was read from…").
  - A source of rows in memory is still transformed in place, its structs included (section 32, trap 22).
  - A member inside a nullable struct is transformed where a selection names it through `Value`
    (`Pair.Value.Code`) as well (3.4.0): on the typed terminal; on the dynamic one, whose generated row holds the
    member under `Value` and which the walk steps through; as a group key (the `PairValueCode` column); and past
    the walk's depth. The group floor a masked member declares applies to an aggregate over it. Until 3.4.0 the
    path was looked up as the query spells it, matched no transform, and the value came back as stored.
- Segment results are transformed like Filter results.
- In a summary, each transformed grouping-key column and each aliased aggregate of a transformed field
  gets that field's chain.
- The trace gets one `PolicyDecision` per transformed path. Its feature is `Select`, or `Aggregate` for
  summary columns, and its reason names the stages, e.g. `"Generalize then Mask"`.
- Aggregating a transformed field throws `FieldDeniedForAggregate` unless every declared stage has
  `AllowAggregate = true`. That includes a short-circuiting `[DwDefault]`, and the check overrides every
  Allow, sealed ones included. The field's own floor is the largest `MinGroupSize` among its stages.
- On the guarded handle, `SelectDynamic`, `FilterDynamic`, `Group` and `Summary` throw
  `TransformRequiresMaterialization` on a type whose values are transformed on the way out for this caller: one
  the policy names a transformed path on, and, since 3.3.0, one a row of which can hold a member that declares a
  transform attribute anywhere in what the type can reach, which only a resolver that reads attributes is asked.
  Until 3.3.0 a type whose only transforms sit off the named paths — a member only a subtype declares, one five
  segments down, one of an object a dictionary holds — was handed the query, and its rows came back exactly as
  stored. With no named column to list the refusal names the clause, `FieldPath` `"*"`, in both tiers. A type
  nothing transforms anywhere still gets its query.
- `AsUnguardedQueryable()` output is never transformed.
- Transforms also run in dry run.

### DwMask

```
Strategy  Output for non-null text v                                                        null input
Full      MaskChar repeated v.Length times (8 times when PreserveLength = false)            null
Partial   v[..KeepStart] + one MaskChar per hidden char + v[^KeepEnd..]                     null
          if KeepStart + KeepEnd >= v.Length: Full
Email     local[0] + n MaskChar + "@" + domain[0] + m MaskChar + domain from its last "."   null
          PreserveLength: n = max(local.Length - 1, 1), m = max(lastDotIndex - 1, 1)
          PreserveLength = false: n = m = 3
          Full when: no "@", "@" first or last, no "." after the domain's first char, "." last
Phone     every digit masked except the last K (K = KeepEnd, or 4 when KeepEnd = 0)          null
          non-digits kept; K or fewer digits: Full
Regex     Regex.Replace(v, Pattern, Replacement ?? "", RegexOptions.None, 1-second timeout)  null
Fixed     Text                                                                              Text
Hash      lowercase hex of HMAC-SHA256(key = UTF-8 HashSalt, data = UTF-8 v), 64 chars      null
Null      null                                                                              null
Tokenize  TokenVault.GetOrCreate(TokenScope ?? field path, v); built-in vaults: 32 lowercase hex  null
```

```
Partial KeepEnd = 4                        "999999991234"      -> "********1234"
Partial KeepEnd = 4                        "1234"              -> "****"
Partial KeepStart = 2, KeepEnd = 2         "abc"               -> "***"
Email                                      "ada@example.com"   -> "a**@e******.com"
Email PreserveLength = false               "ada@example.com"   -> "a***@e***.com"
Email                                      "ada@example"       -> "***********"
Phone                                      "+964 770 12 1234"  -> "+*** *** ** 1234"
Phone                                      "123"               -> "***"
Regex Pattern = @"\d", Replacement = "#"   "A1-23"             -> "A#-##"
Fixed Text = "[REDACTED]"                  null                -> "[REDACTED]"
Full                                       "Secret123"         -> "*********"
Full PreserveLength = false                "Secret123"         -> "********"
Email                                      "john.doe@example.com" -> "j*******@e******.com"
Phone                                      "07701234567"       -> "*******4567"
Hash                                       any value           -> 64 lowercase hex characters
Tokenize                                   any value           -> 32 lowercase hex characters
```

- `PreserveLength` affects `Full`, `Email`, and the Full fallback of every strategy. Partial's hidden
  middle and Phone's digits are always masked one character for one.
- Refused when the stage is built (a `ValidateModel` error, or `ArgumentException` at query time):
  - a negative `KeepStart` or `KeepEnd`;
  - `Regex` with a null or empty `Pattern`;
  - `Fixed` with `Text = null` (`""` is allowed);
  - a blank `TokenScope`.

  Invalid regex syntax surfaces only when a query runs.
- `Hash` without `DwPolicyOptions.HashSalt` throws `MissingHashSalt`. The salt is checked before the value,
  so even a null value throws.
  - The `HashSalt` setter refuses 1–15 characters. Blank means not configured.
  - The same value under the same salt always gives the same digest.
- `Tokenize` without `DwPolicyOptions.TokenVault` throws `MissingTokenVault`, also checked before the
  value. A null value is not given a token.
- The default token scope is the canonical path relative to the queried entity, e.g. `"NationalId"` or
  `"Contact.NationalId"`. The entity type is not part of it. The same scope and value always give the same
  token.
- `DwToken.New()` returns 16 cryptographic random bytes as 32 lowercase hex characters.
- `DwToken.KeyFor(string scope, string value)` returns `scope + ":" + lowercase hex SHA-256(UTF-8 value)`.
  A vault given a key stores under `DwToken.KeyFor(scope, value, key)` instead (3.3.0), which is
  `"hmac:" + scope + ":" + the lowercase hex HMAC-SHA256`, so a copy of the store gives no value back.
  There is no reverse lookup either way. Section 24.
- `InMemoryTokenVault` lasts for the process and is unbounded. It exposes `Count` and `Clear()`, and a
  restart issues new tokens. It draws a key of its own (3.3.0), so its mappings are keyed with nothing to
  configure.
- `Hash` and `Tokenize` both preserve equality, so the column still groups and joins, given the same salt
  or the same scope.

### DwGeneralize

```
Mode      Requires        Output                                                                Valid on
Round     Step > 0        Math.Round(v / Step, MidpointRounding.AwayFromZero) * Step, same type  numeric
Bucket    Step > 0        "{lo}-{lo+Step-1}" with lo = Math.Floor(v / Step) * Step, invariant   string holding a number
DatePart  Part            start of the Year / Quarter / Month / Day                             DateTime, DateOnly,
                                                                                                DateTimeOffset
Truncate  Decimals >= 0   Math.Truncate(v * 10^Decimals) / 10^Decimals, same type, no rounding   numeric
```

```
Round Step = 10000     118500 -> 120000
Round Step = 10        23 -> 20          -14 -> -10
Bucket Step = 10       27 -> "20-29"     30 -> "30-39"     -1 -> "-10--1"
Truncate Decimals = 2  33.199999 -> 33.19
DatePart, 1987-06-15   Year 1987-01-01   Quarter 1987-04-01   Month 1987-06-01   Day 1987-06-15
```

- A null value stays null. Arithmetic runs in `decimal` and converts back to the value's own type, so an
  `int` stays an `int`.
- `DatePart` keeps a `DateTime`'s `Kind`, returns a `DateOnly` for a `DateOnly`, and keeps a
  `DateTimeOffset`'s `Offset`.
- Round, Bucket and Truncate use `Convert.ToDecimal(value, InvariantCulture)`. DatePart uses
  `Convert.ToDateTime` for anything that is not a `DateOnly` or `DateTimeOffset`.
- A value of the wrong kind throws when the query runs. `ValidateModel` checks only Bucket's
  string-member rule.

### DwFormat, DwTruncate, DwDefault

- `[DwFormat]` renders an `IFormattable` value with `value.ToString(Format, CultureInfo.InvariantCulture)`.
  Any other value uses `ToString()` and ignores `Format`, so a string passes through unchanged.
  - On a string member it therefore changes only a value that `[DwMutate]` or `[DwGeneralize(DatePart)]`
    turned into a non-string. `Round` and `Truncate` convert back to string.
  - A blank format is refused.
- `[DwTruncate]` leaves a null value, or a value of at most `Length` characters, unchanged. A longer value
  becomes `v[..Length]` followed by `Ellipsis` when `Ellipsis` is not null.
  - `Ellipsis` is not counted in `Length`: the output can be `Length + Ellipsis.Length` characters.
  - `Length = 0` is allowed; a negative length is refused. Truncation runs after the mask.
- `[DwDefault]` and `[DwDefault(null)]` give the member type's default: `0`, `false` or a default struct
  for a non-nullable value type, otherwise null.
- `[DwDefault("v")]` converts the text to the member type, after unwrapping `Nullable<T>`:
  - `string` → `"v"` unchanged;
  - `""` on any other type → the type's default;
  - enum → `Enum.Parse(ignoreCase: true)`;
  - `Guid` → `Guid.Parse`;
  - `DateOnly`, `TimeOnly`, `DateTimeOffset`, `TimeSpan` → `.Parse` with `InvariantCulture`;
  - anything else → `Convert.ChangeType` with `InvariantCulture`.

  A constant that cannot convert is a `ValidateModel` error; at query time the parse exception is thrown.

### DwMutate

```csharp
public interface IValueTransformer
{
    object? Transform(object? value, DwTransformContext context);
}

public readonly struct DwTransformContext : IEquatable<DwTransformContext>
{
    public DwTransformContext(object entity, string fieldPath, DwPolicyContext policy); // null -> ArgumentNullException
    public object Entity { get; }           // object holding the member: nested owner for "Contact.Email", generated row in a summary
    public string FieldPath { get; }        // canonical path, never the alias
    public DwPolicyContext Policy { get; }  // the caller: Subjects, Identities(DwSubjectKind), Purpose, TryGetValue
}
```

- One instance per transformer `Type` is cached for the life of the process. It comes from
  `DwPolicyOptions.Services?.GetService(type)`, falling back to `Activator.CreateInstance(type)`, which
  needs a parameterless constructor. The implementation must be stateless and thread-safe.
- `[DwMutate]` runs first and sees the real value. Exceptions it throws are not caught, so the query fails.
- A type that does not implement `IValueTransformer` throws `InvalidOperationException` at query time, and
  is a `ValidateModel` error.
- The transformer's result must fit the member. `ValidateModel` skips the output-type check for any chain
  containing `[DwMutate]`.
- It is available from source only: a stored rule cannot carry a Mutate stage.

### Stage classes

For runtime rules and custom providers. Each constructor throws `ArgumentException` for the same
misconfigurations as the matching attribute.

```
TransformStage (abstract)  Kind:TransformKind  AllowAggregate:bool  MinGroupSize:int
MutateStage(Type transformer, bool allowAggregate = false, int minGroupSize = 0)
GeneralizeStage(GeneralizeMode mode, int step = 0, DatePart part = DatePart.Year, int decimals = 0,
                bool allowAggregate = false, int minGroupSize = 0)
FormatStage(string format, bool allowAggregate = false, int minGroupSize = 0)
MaskStage(MaskStrategy strategy, int keepStart = 0, int keepEnd = 0, char maskChar = '*',
          bool preserveLength = true, string? pattern = null, string? replacement = null, string? text = null,
          bool allowAggregate = false, int minGroupSize = 0, string? tokenScope = null)
          Replacement:string (a null replacement becomes "")
TruncateStage(int length, string? ellipsis = null, bool allowAggregate = false, int minGroupSize = 0)
DefaultStage(string? value, bool hasValue, bool allowAggregate = false, int minGroupSize = 0)
ValueTransform(MutateStage? mutate = null, GeneralizeStage? generalize = null, FormatStage? format = null,
               MaskStage? mask = null, TruncateStage? truncate = null, DefaultStage? @default = null)
  Mutate Generalize Format Mask Truncate Default AllowsAggregate MinGroupSize IsEmpty
  HasConflictingDefault Stages (in run order; a Default runs alone) Action
```

---

