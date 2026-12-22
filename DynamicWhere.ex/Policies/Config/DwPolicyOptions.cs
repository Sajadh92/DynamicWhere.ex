using DynamicWhere.ex.Policies.Discovery;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Tokens;

namespace DynamicWhere.ex.Policies.Config;

/// <summary>
/// The enforcement posture, fixed once at startup and read from this single instance at every
/// decision point.
/// </summary>
/// <remarks>
/// The tier is deliberately not a per-call parameter. A posture a developer can forget to pass at
/// one call site is not a posture at all, so it is set once, frozen, and consulted from here.
/// </remarks>
public sealed class DwPolicyOptions
{
    private DwTier _tier = DwTier.Convenience;
    private bool _dryRun;
    private bool? _includeTraceInResult;
    private bool _auditRefusals;
    private bool _defaultOrderAsTiebreak;
    private bool _requireCatalogForFrom;
    private bool _requireFrom;
    private string? _defaultFrom;
    private string _hashSalt = string.Empty;
    private IServiceProvider? _services;
    private IDwTokenVault? _tokenVault;
    private StoreFailureMode _storeFailure = StoreFailureMode.LastKnownGood;
    private TimeSpan _maxSnapshotAge = TimeSpan.FromMinutes(15);
    private TimeSpan _refreshInterval = TimeSpan.FromSeconds(30);

    /// <summary>The enforcement tier.</summary>
    public DwTier Tier
    {
        get => _tier;
        set
        {
            Guard();
            _tier = value;
        }
    }

    /// <summary>
    /// When true, no decision throws or drops anything anywhere in the application; every decision
    /// is still recorded. Individual callers can opt into dry-run without this by setting it on
    /// their own context, which is how a single canary subject is rolled out.
    /// </summary>
    public bool DryRun
    {
        get => _dryRun;
        set
        {
            Guard();
            _dryRun = value;
        }
    }

    /// <summary>
    /// Whether a guarded result carries the policy trace in its <c>Policy</c> property: true, false, or
    /// null to follow the tier — off under <see cref="DwTier.Strict"/>, on under
    /// <see cref="DwTier.Convenience"/>.
    /// </summary>
    /// <remarks>
    /// The trace names the fields a policy dropped, the attribute or rule that sealed each one, and every
    /// predicate injected on the caller's behalf. That is the detail the strict tier already refuses to
    /// hand over through <c>getQueryString</c>, and a result is where it reaches the caller: an API that
    /// serializes a result serializes the trace with it. Under the strict tier it stays in-process by
    /// default, on <c>PolicyQueryable.LastTrace</c>, and a deployment that wants it on the response sets
    /// this to true. The convenience tier serves the application's own front end and
    /// keeps it, and false takes it off there too.
    /// </remarks>
    public bool? IncludeTraceInResult
    {
        get => _includeTraceInResult;
        set
        {
            Guard();
            _includeTraceInResult = value;
        }
    }

    /// <summary>
    /// When true, every refused guarded query is written to the caller's audit buffer, drained to
    /// <c>IDwAuditSink</c> like any other audit event. Off by default.
    /// </summary>
    /// <remarks>
    /// <c>[DwAudit]</c> records the use of a field, and a probe for columns a caller may not read is
    /// refused at every guess, so a log of uses never shows it. Each event names the entity, the field
    /// the refusal was about — under the strict tier too, where the caller's own refusal names none —
    /// the feature, the <c>PolicyErrorCode</c>, the tier, the subjects and the purpose. A request that
    /// never became a guarded query, such as an unguarded read of a <c>RequirePolicy</c> type, has no
    /// caller to record against. A dry run refuses no field, so it records no field refusal; a refusal it
    /// still raises, such as <c>PolicyContextNotPrepared</c>, is recorded with <c>DryRun</c> false.
    /// <para>
    /// Off by default because it changes what reaches a sink: a deployment that registered one for
    /// <c>[DwAudit]</c> starts receiving events with an <c>ErrorCode</c>, and one that registered none
    /// is warned on every refused request by the ASP.NET Core audit middleware.
    /// </para>
    /// </remarks>
    public bool AuditRefusals
    {
        get => _auditRefusals;
        set
        {
            Guard();
            _auditRefusals = value;
        }
    }

    /// <summary>
    /// When true, every type that declares <c>[DwEntity(DefaultOrder = ...)]</c> appends that default to a
    /// guarded caller's orders as a final tiebreak, as <c>DwEntityAttribute.DefaultOrderAsTiebreak</c> does
    /// for one type. Off by default.
    /// </summary>
    /// <remarks>
    /// A caller sorting by a field many rows share leaves the order of those rows to the database, so
    /// paging can show one row twice and another never. With this on, the default's fields the caller did
    /// not name follow the caller's orders, less any this caller may not order by. A type that declares no
    /// default is unaffected. The order becomes total only where the default ends with a unique field, such
    /// as the key; ties on every field the default names can still change places.
    /// <para>
    /// A type cannot opt out while this is on. Off by default because it changes the order, and so the
    /// pages, a caller who sends orders has always received.
    /// </para>
    /// </remarks>
    public bool DefaultOrderAsTiebreak
    {
        get => _defaultOrderAsTiebreak;
        set
        {
            Guard();
            _defaultOrderAsTiebreak = value;
        }
    }

    /// <summary>
    /// When true, a guarded query executed with <c>From</c> against a sources dictionary only accepts
    /// sources exposed in <see cref="Entities"/>, even if the dictionary contains additional keys.
    /// Off by default.
    /// </summary>
    /// <remarks>
    /// Enables a single dynamic endpoint to share the same allow-list as the administrative surface:
    /// exposing a type with <c>options.Entities.Expose&lt;Order&gt;("orders")</c> controls both schema
    /// discovery and which root tables callers may select via <c>From</c>. A source is exposed when the
    /// catalogue answers its name with the source's own row type. Under <see cref="DwTier.Strict"/>,
    /// an unlisted source is refused identically to an unknown one with <c>FromSourceDenied</c> and <c>"*"</c>.
    /// <para>
    /// It also limits the joins of a request run through the same handle: their targets resolve among the
    /// exposed sources only, so a source closed as a root is refused as a join target exactly as one the host
    /// never listed. A typed handle, <c>From&lt;T&gt;</c> included, joins against the sources passed to the
    /// call, which this does not narrow. A dry run records what it would refuse and runs the query.
    /// </para>
    /// <para>
    /// Read by the guarded handle only: <c>sources.ApplyPolicy(context)</c> and the simulator. An unguarded
    /// dictionary call has no posture and reads none of it.
    /// </para>
    /// </remarks>
    public bool RequireCatalogForFrom
    {
        get => _requireCatalogForFrom;
        set
        {
            Guard();
            _requireCatalogForFrom = value;
        }
    }

    /// <summary>
    /// When true, a request executed against a guarded sources dictionary must explicitly specify <c>From</c>,
    /// disabling <see cref="DefaultFrom"/> and single-source fallback. Off by default.
    /// </summary>
    /// <remarks>
    /// Read by the guarded handle only: <c>sources.ApplyPolicy(context)</c> and the simulator. An unguarded
    /// dictionary call reads no configuration, so there a request without <c>From</c> still names the sole
    /// source of a one-entry dictionary.
    /// </remarks>
    public bool RequireFrom
    {
        get => _requireFrom;
        set
        {
            Guard();
            _requireFrom = value;
        }
    }

    /// <summary>
    /// The default source name used when a request executed against a guarded sources dictionary omits
    /// <c>From</c> and <see cref="RequireFrom"/> is false. Null by default.
    /// </summary>
    /// <remarks>
    /// Read by the guarded handle only, and gated as a name the caller wrote: a default that
    /// <see cref="RequireCatalogForFrom"/> or <c>[DwEntity(RefuseFrom = true)]</c> refuses fails every
    /// request relying on it, which <c>PolicyModelValidator</c> reports as an error at startup. An unguarded
    /// dictionary call never reads it.
    /// </remarks>
    public string? DefaultFrom
    {
        get => _defaultFrom;
        set
        {
            Guard();
            _defaultFrom = string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
        }
    }

    /// <summary>True when a guarded result carries the trace, by setting or by the tier's default.</summary>
    internal bool TraceInResult => _includeTraceInResult ?? _tier == DwTier.Convenience;

    /// <summary>Numeric limits applied to every guarded query.</summary>
    public DwCaps Caps { get; } = new();

    /// <summary>
    /// The types an administrative surface may be asked about, and the names it may ask by.
    /// </summary>
    /// <remarks>
    /// Empty by default, which means nothing can be described. That is the safe default rather than
    /// an inconvenient one: an endpoint that resolved a name straight to a type would let whoever
    /// reaches it enumerate every type the process has loaded.
    /// </remarks>
    public DwEntityCatalog Entities { get; } = new();

    /// <summary>
    /// The salt mixed into every hashed mask.
    /// </summary>
    /// <remarks>
    /// Lives here rather than on the attribute because an attribute is source code, and a salt
    /// committed to source control is not a salt. Without one, a hash of a national identifier or a
    /// postcode is reversed by hashing a dictionary of candidates and comparing.
    /// <para>
    /// Required, not advisory. A query masking a field to a hash is refused with
    /// <c>MissingHashSalt</c> while this is blank, and <c>DwPolicy.ValidateModel(options, types)</c>
    /// reports it at startup. The default is empty and there is deliberately no generated one: a
    /// salt that changed per process would change every hashed value with it, and the whole point of
    /// the strategy is that the same value hashes to the same text.
    /// </para>
    /// <para>
    /// It must stay stable for the life of a deployment: the same value hashes to the same text, so
    /// a caller can group and join by it without learning what it is, and rotating the salt changes
    /// every hashed value at once.
    /// </para>
    /// </remarks>
    public string HashSalt
    {
        get => _hashSalt;
        set
        {
            Guard();

            if (value is null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            // Blank stays legal and means "nobody configured one", which a hashing query then
            // refuses with MissingHashSalt. A short salt is a different thing: somebody did
            // configure one, and it is weak enough to be guessed rather than stolen. Refusing it
            // here makes that a startup failure the operator can act on, rather than a digest
            // nobody can tell apart from a strong one.
            if (value.Length is > 0 and < MinimumHashSaltLength)
            {
                throw new ArgumentException(
                    $"A hash salt of {value.Length} characters is short enough to be guessed, "
                    + $"which puts every hashed value back within reach. Use at least "
                    + $"{MinimumHashSaltLength}, from a random source, held wherever this "
                    + "deployment keeps its secrets.",
                    nameof(value));
            }

            _hashSalt = value;
        }
    }

    /// <summary>
    /// The shortest <see cref="HashSalt"/> this library will accept once one is supplied at all.
    /// </summary>
    /// <remarks>
    /// Sixteen characters. A salt shorter than that is brute-forced offline against a handful of
    /// known values, and recovering it hands back every hashed value the deployment has ever
    /// emitted. There is no matching ceiling, and no check that the salt is random, because neither
    /// is something a length can measure.
    /// </remarks>
    public const int MinimumHashSaltLength = 16;

    /// <summary>
    /// Where the mapping behind <c>MaskStrategy.Tokenize</c> is kept, or null when nothing
    /// tokenizes.
    /// </summary>
    /// <remarks>
    /// Required by that strategy and ignored by every other, so a deployment that does not tokenize
    /// never sets it. A query masking to a token while this is null is refused with
    /// <c>MissingTokenVault</c>, and <c>DwPolicy.ValidateModel(options, types)</c> reports it at
    /// startup — the same treatment a hash with no salt gets, and for the same reason: a query that
    /// carried on would have to emit either the real value or a token it had nowhere to record, and
    /// nobody downstream could tell which.
    /// <para>
    /// <see cref="Tokens.InMemoryTokenVault"/> is the obvious starting point and the wrong finishing
    /// point for anything that compares a tokenized column across restarts. The Redis and Entity
    /// Framework Core packages each ship a durable one.
    /// </para>
    /// </remarks>
    public IDwTokenVault? TokenVault
    {
        get => _tokenVault;
        set
        {
            Guard();
            _tokenVault = value;
        }
    }

    /// <summary>
    /// Where <c>[DwMutate]</c> transformers are resolved from, or null to construct them directly.
    /// </summary>
    /// <remarks>
    /// Optional so the core package stays usable without a container. When it is absent a
    /// transformer is built through <c>Activator.CreateInstance</c>, which needs a parameterless
    /// constructor; when it is present the container decides, so a transformer can take
    /// dependencies of its own.
    /// </remarks>
    public IServiceProvider? Services
    {
        get => _services;
        set
        {
            Guard();
            _services = value;
        }
    }

    /// <summary>
    /// What happens when the policy store cannot be reached after startup.
    /// </summary>
    /// <remarks>
    /// Says nothing about the first load, which throws under every mode. An application that cannot
    /// read its policy at startup does not know whether it is enforcing anything.
    /// </remarks>
    public StoreFailureMode StoreFailure
    {
        get => _storeFailure;
        set
        {
            Guard();
            _storeFailure = value;
        }
    }

    /// <summary>
    /// How old the last successful store load may be before every mode escalates to
    /// <see cref="StoreFailureMode.FailClosed"/>.
    /// </summary>
    /// <remarks>
    /// There is deliberately no value that disables this. The ceiling is what stops "the store died
    /// six hours ago" from silently becoming "we have been honouring revoked grants all afternoon",
    /// and a mode that can be told to trust a snapshot forever is that failure with a setting in
    /// front of it.
    /// <para>
    /// Zero and negative values are both refused. Zero makes every snapshot instantly stale, which
    /// refuses every query; a negative value makes the comparison never fire, which is the
    /// dangerous half of the same mistake. Neither is a posture anyone means to configure.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is zero or negative.
    /// </exception>
    public TimeSpan MaxSnapshotAge
    {
        get => _maxSnapshotAge;
        set
        {
            Guard();
            _maxSnapshotAge = Positive(value, nameof(MaxSnapshotAge));
        }
    }

    /// <summary>
    /// How often the store is polled for its version.
    /// </summary>
    /// <remarks>
    /// Runs alongside a store's own watch rather than instead of it: a watch gives the latency, and
    /// the poll bounds a missed notification at one interval. The poll is a read of a single version
    /// value, which is cheap enough to run indefinitely.
    /// <para>
    /// It also renews <see cref="MaxSnapshotAge"/>. A poll that reads back the version already being
    /// served confirms the snapshot is current, so a store nobody writes to keeps answering; without
    /// that, a healthy store would refuse every guarded query one ceiling after the last write. Set
    /// this well below the ceiling, and drive <c>RefreshAsync</c> yourself on a provider built with
    /// <c>autoRefresh: false</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is zero or negative.
    /// </exception>
    public TimeSpan RefreshInterval
    {
        get => _refreshInterval;
        set
        {
            Guard();
            _refreshInterval = Positive(value, nameof(RefreshInterval));
        }
    }

    /// <summary>True once <see cref="Freeze"/> has been called.</summary>
    public bool IsFrozen { get; private set; }

    /// <summary>
    /// Prevents any further change. Calling it more than once is harmless.
    /// </summary>
    /// <remarks>
    /// Not thread-safe. Call it during startup, before this instance is shared with request
    /// threads. The caps are frozen before <see cref="IsFrozen"/> is set so that a caller racing
    /// the freeze is refused rather than allowed through: the remaining window can only produce a
    /// spurious rejection, never a write that slips past.
    /// </remarks>
    public void Freeze()
    {
        Caps.Freeze();
        Entities.Freeze();
        IsFrozen = true;
    }

    /// <summary>
    /// Refuses a duration that is not a real interval.
    /// </summary>
    private static TimeSpan Positive(TimeSpan value, string property) =>
        value > TimeSpan.Zero
            ? value
            : throw new ArgumentOutOfRangeException(
                property, value, $"{property} must be a positive interval.");

    /// <summary>
    /// Rejects a change made after startup.
    /// </summary>
    private void Guard()
    {
        if (IsFrozen)
        {
            throw new InvalidOperationException("Policy options cannot be changed after startup.");
        }
    }
}
