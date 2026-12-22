namespace DynamicWhere.ex.Policies.Enums;

/// <summary>
/// The closed set of reasons a policy refuses part of a query.
/// </summary>
/// <remarks>
/// Typed rather than a bare string so a caller can switch exhaustively with compiler help:
/// <c>catch (PolicyException ex) when (ex.ErrorCode == PolicyErrorCode.FieldDeniedForWhere)</c>
/// binds to a symbol the library can rename safely, where a string literal would silently stop
/// matching. <c>PolicyException.Code</c> keeps the string form for logging and serialization.
/// <para>
/// The library's internal <c>ErrorCode</c> class is deliberately not used here. It holds around
/// thirty members, most of them validation strings unrelated to policy, and publishing all of them
/// to expose these ten would commit the rest as API surface permanently.
/// </para>
/// <para>
/// Members are appended, never renumbered: the numeric values are part of the contract once a
/// caller has serialized one.
/// </para>
/// </remarks>
public enum PolicyErrorCode
{
    /// <summary>Filtering on the requested field is refused.</summary>
    FieldDeniedForWhere = 1,

    /// <summary>Projecting the requested field is refused.</summary>
    FieldDeniedForSelect = 2,

    /// <summary>Sorting by the requested field is refused.</summary>
    FieldDeniedForOrder = 3,

    /// <summary>Grouping by the requested field is refused.</summary>
    FieldDeniedForGroup = 4,

    /// <summary>Aggregating the requested field is refused.</summary>
    FieldDeniedForAggregate = 5,

    /// <summary>The requested field is refused inside a set operation.</summary>
    FieldDeniedForSegment = 6,

    /// <summary>Every requested projection field was refused, leaving no projection.</summary>
    AllSelectsDenied = 7,

    /// <summary>The requested operator is not permitted on this field.</summary>
    OperatorNotAllowed = 8,

    /// <summary>The query exceeded a configured cap.</summary>
    CapExceeded = 9,

    /// <summary>The entity requires a policy context and the query supplied none.</summary>
    PolicyRequired = 10,

    /// <summary>
    /// A field the policy requires the caller to filter on was not filtered on in a way that
    /// narrows the result.
    /// </summary>
    RequiredFilterMissing = 11,

    /// <summary>
    /// A forced predicate reads an ambient value the caller's context does not supply.
    /// </summary>
    MissingContextValue = 12,

    /// <summary>
    /// A field name the caller used could mean more than one field, so the query was refused rather
    /// than resolved in favour of one.
    /// </summary>
    /// <remarks>
    /// Reachable because an alias may come from a runtime rule as well as an attribute, so an alias
    /// can be introduced that collides with a real property path, or with another alias. Choosing
    /// either reading silently sends a filter somewhere the caller did not mean.
    /// </remarks>
    AmbiguousFieldName = 13,

    /// <summary>
    /// The caller asked for the generated SQL, which the strict tier does not return.
    /// </summary>
    /// <remarks>
    /// The query text names the columns of denied fields and spells out every injected predicate,
    /// so handing it to a semi-trusted caller discloses both the schema and the shape of the scope
    /// confining them.
    /// </remarks>
    QueryStringDenied = 14,

    /// <summary>
    /// Two groups of a summary share a key once their key values were transformed.
    /// </summary>
    /// <remarks>
    /// Rounding two salaries into one band, or masking two identifiers into one run of stars, leaves
    /// rows that look like duplicates and whose aggregates cannot be added together without
    /// inventing a figure the database never computed. Refused rather than merged.
    /// </remarks>
    AmbiguousGroupKey = 15,

    /// <summary>
    /// A method that returns an unmaterialized query was called on a type whose values are
    /// transformed on output.
    /// </summary>
    /// <remarks>
    /// Transformation happens on materialized objects, so a query the caller materializes themselves
    /// is one the library never sees and cannot transform. The terminal methods return transformed
    /// data; <c>AsUnguardedQueryable</c> is the explicit way out.
    /// </remarks>
    TransformRequiresMaterialization = 16,

    /// <summary>
    /// The policy store cannot be trusted to describe the policy in force, so every guarded query
    /// is refused.
    /// </summary>
    /// <remarks>
    /// Raised when the last successful load is older than <c>MaxSnapshotAge</c>, and immediately on
    /// a refresh failure under <c>StoreFailureMode.FailClosed</c>.
    /// <para>
    /// It is an exception rather than a blanket denial for a specific reason: a denial competes in
    /// the ordinary election, and a sealed <c>[DwOperators]</c> allowance outranks a dynamic one —
    /// so every field carrying an operator restriction would have stayed filterable in exactly the
    /// state this refusal exists to produce. Nothing outranks an exception.
    /// </para>
    /// </remarks>
    StoreUnavailable = 17,

    /// <summary>
    /// A guarded query used a context that was never prepared.
    /// </summary>
    /// <remarks>
    /// A store is read asynchronously and the query path is synchronous, so a caller's user-level
    /// rules are fetched once when the context is built and pinned to it. A context that skipped
    /// that step could only be served from the broad zone, where a denial written for one user
    /// silently does not appear — so it is refused instead. Build the context through
    /// <c>DwPolicy.PrepareAsync</c>, once per request.
    /// <para>
    /// Since 3.1.0 <c>ApplyPolicy(context)</c> refuses an unprepared context itself, with or
    /// without a store, so a deployment that later adds one does not start refusing in production.
    /// </para>
    /// </remarks>
    PolicyContextNotPrepared = 18,

    /// <summary>
    /// The query referenced more expensive fields than the budget allows.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="CapExceeded"/>, which counts clauses. This one counts what those
    /// clauses cost: a filter well inside every structural limit can still name one expensive field
    /// enough times to generate work nothing else bounds. An operator reading a log needs to know
    /// which of the two refused the query, because raising the wrong one changes nothing.
    /// </remarks>
    QueryCostExceeded = 19,

    /// <summary>
    /// The summary could not be answered without the library's own group-size column, and the
    /// caller had already taken its name.
    /// </summary>
    /// <remarks>
    /// The floor needs each group's size, and a caller asking for a maximum has not supplied one —
    /// so one is added under a reserved alias and removed again before the result is returned.
    /// Silently overwriting a column the caller already named would lose whatever they were
    /// counting and hand back the library's number as theirs.
    /// </remarks>
    GroupTooSmall = 20,

    /// <summary>
    /// A field is masked to a hash and the deployment supplied no salt for it.
    /// </summary>
    /// <remarks>
    /// Refused rather than hashed without one, for the same reason a forced predicate whose context
    /// value is missing refuses the query: the alternative is a control that appears to be working.
    /// An unsalted hash of a national identifier or a postcode is reversed by hashing a dictionary
    /// of candidates and comparing, and its output is a well-formed digest indistinguishable from a
    /// salted one — so nothing about the response tells the operator, or the caller receiving it,
    /// that the value is recoverable.
    /// </remarks>
    MissingHashSalt = 21,

    /// <summary>
    /// A field is masked to a token and the deployment configured no vault to keep the mapping in.
    /// </summary>
    /// <remarks>
    /// The same refusal <see cref="MissingHashSalt"/> makes, for the same reason. Carrying on would
    /// mean either emitting the real value or inventing a token with nowhere to record it, and the
    /// second is worse than it sounds: an unrecorded token is a fresh random string every time the
    /// value is read, so a caller sees one column that never groups, never joins and never repeats,
    /// with nothing to say why.
    /// </remarks>
    MissingTokenVault = 22,

    /// <summary>
    /// The caller sent a projection for a type that declares it takes none,
    /// <c>[DwEntity(RefuseSelects = true)]</c>.
    /// </summary>
    /// <remarks>
    /// Raised once every name in the projection has been gated, so it answers only a list of names
    /// the caller may select. Under the strict tier a name the caller may not select is refused first, as
    /// <see cref="FieldDeniedForSelect"/>, and audited under its own path; under either tier a list whose
    /// every name was dropped is refused as <see cref="AllSelectsDenied"/>, as on any type. Both tiers
    /// raise it, because returning the whole row instead would answer a request the caller did not make.
    /// A null or empty projection is never refused with it.
    /// </remarks>
    SelectsRefused = 23,

    /// <summary>
    /// Using the requested field as a join key in <c>JoinBy.On</c> is refused.
    /// </summary>
    FieldDeniedForJoin = 24,

    /// <summary>
    /// Joining against the requested target source name is refused.
    /// </summary>
    /// <remarks>
    /// Under the strict tier, a target the host did not list and one whose type declares
    /// <c>[DwEntity(RefuseJoins = true)]</c> are refused alike. Under the convenience tier only the second is:
    /// the first fails validation, as it does unguarded.
    /// </remarks>
    JoinTargetDenied = 25,

    /// <summary>
    /// The caller sent joins for a type that declares it takes none, <c>[DwEntity(RefuseJoins = true)]</c>.
    /// </summary>
    /// <remarks>
    /// Raised once the request has passed the structural caps and before any name in a join is read. Both
    /// tiers raise it, because dropping a join widens the result. A null or empty <c>Joins</c> is never refused
    /// with it.
    /// </remarks>
    JoinsRefused = 26,

    /// <summary>
    /// Selecting the requested <c>From</c> source name as the root table is refused.
    /// </summary>
    /// <remarks>
    /// Raised when a guarded query executed against a sources dictionary names a <c>From</c> source
    /// whose type declares <c>[DwEntity(RefuseFrom = true)]</c>, when
    /// <c>DwPolicyOptions.RequireCatalogForFrom</c> is enabled and the source is not exposed in
    /// <c>DwPolicyOptions.Entities</c>, or, under the strict tier, when the host did not list the
    /// requested source name at all, listed another type under it than a typed caller asked for, or
    /// listed a source no request can be run on.
    /// <para>
    /// Under the strict tier, outside a dry run, all of them are refused alike so a caller cannot
    /// enumerate available tables: the field path is <c>"*"</c> and <c>PolicyException.SourceOrigin</c>
    /// is null. The reason is in the trace and the audit. Elsewhere the field path is the name the
    /// request sent and <c>SourceOrigin</c> names the attribute or the option that refused.
    /// </para>
    /// </remarks>
    FromSourceDenied = 27
}
