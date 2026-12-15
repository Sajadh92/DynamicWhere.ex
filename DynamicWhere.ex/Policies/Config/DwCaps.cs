namespace DynamicWhere.ex.Policies.Config;

/// <summary>
/// Numeric limits applied to every guarded query.
/// </summary>
/// <remarks>
/// These exist independently of access control. Before this release the library accepted a filter
/// of any size and a navigation path of any depth, so a single request could generate an unbounded
/// join. The defaults below are generous enough not to disturb existing callers while removing the
/// unbounded case.
/// </remarks>
public sealed class DwCaps
{
    private bool _frozen;
    private int _maxPageSize = 1000;
    private int _defaultPageSize;
    private int _maxConditions = 50;
    private int _maxJoins = 5;
    private bool _allowManyToManyJoins;
    private int _maxConditionDepth = 10;
    private int _maxConditionSets = 10;
    private int _maxConditionValues = 1000;
    private int _maxAggregates = 50;
    private int _maxOrderFields = 10;
    private int _maxNavigationDepth = 4;
    private int _maxQueryCost = 1000;
    private int _defaultFieldCost = 1;
    private int _maxAuditEvents = 10_000;
    private int _minGroupSize;
    private int _schemaDepth = 2;
    private int _schemaCycleLimit = 2;
    private int _maxSchemaFields = 2000;

    /// <summary>
    /// The floor a deployment gets when it never mentions <see cref="MinGroupSize"/> at all.
    /// </summary>
    /// <remarks>
    /// Five, the usual k-anonymity choice, rather than the one that changes nothing. The
    /// compatibility argument for shipping this off does not survive being looked at: the floor
    /// applies only to a guarded summary, guarded queries are new in this release, and so there is
    /// no caller anywhere whose results it can change.
    /// </remarks>
    public const int DefaultMinGroupSize = 5;

    /// <summary>The largest page a caller may request.</summary>
    public int MaxPageSize
    {
        get => _maxPageSize;
        set => _maxPageSize = Set(value);
    }

    /// <summary>
    /// The page a guarded query is given when the caller asks for none. Zero, the default, gives it
    /// no page at all.
    /// </summary>
    /// <remarks>
    /// <see cref="MaxPageSize"/> bounds only a caller who already asked to be bounded: a request
    /// carrying no page was never capped, so one call could return every row of a table while the
    /// same call asking for a page of that size was refused. This is the other half of that cap.
    /// <para>
    /// Off by default because turning it on changes what an existing guarded caller receives, and a
    /// page that appeared on upgrade would truncate results silently. A deployment that owns its
    /// API sets it; <c>MaxPageSize</c> bounds it, so a value above that cap is applied as the cap.
    /// </para>
    /// <para>
    /// It fills in a page rather than refusing one. A host that would rather refuse writes that
    /// rule itself: this is the cheap bound, not a policy about whether paging is mandatory.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
    public int DefaultPageSize
    {
        get => _defaultPageSize;
        set
        {
            if (_frozen)
            {
                throw new InvalidOperationException("Policy caps cannot be changed after startup.");
            }

            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value), value, "A default page size cannot be negative. Zero means none.");
            }

            _defaultPageSize = value;
        }
    }

    /// <summary>
    /// The page caps of each declared purpose, which replace <see cref="MaxPageSize"/> and
    /// <see cref="DefaultPageSize"/> for a query whose context names that purpose.
    /// </summary>
    /// <remarks>
    /// The two page caps bound what one response carries, and a deployment sets them for its screens.
    /// An export, a report or a feed reads the same rows under the same field policy and needs more of
    /// them in one statement. Declaring it a purpose gives it its own page caps and leaves the screens'
    /// alone:
    /// <code>
    /// "Caps": {
    ///   "MaxPageSize": 1000,
    ///   "DefaultPageSize": 100,
    ///   "Purposes": {
    ///     "excel": { "MaxPageSize": 10000, "DefaultPageSize": 10000 },
    ///     "audit-logs": { "MaxPageSize": 5000 }
    ///   }
    /// }
    /// </code>
    /// <para>
    /// The purpose is <c>DwPolicyContext.Purpose</c>, which the host sets and a caller never can: a
    /// request that could name its own purpose could name its own caps. A context naming a purpose not
    /// listed here, or none, runs under the deployment's caps, so a read that forgets to declare itself
    /// is bounded like a screen's rather than left unbounded. Only the page caps are replaced; every
    /// other cap applies to every purpose alike.
    /// </para>
    /// </remarks>
    public DwPurposeCaps Purposes { get; } = new();

    /// <summary>The largest page a query may request under a purpose, or under none.</summary>
    internal int MaxPageSizeFor(string? purpose) =>
        PageCapsFor(purpose)?.MaxPageSize ?? MaxPageSize;

    /// <summary>The page a query is given when it asks for none, under a purpose or under none.</summary>
    internal int DefaultPageSizeFor(string? purpose) =>
        PageCapsFor(purpose)?.DefaultPageSize ?? DefaultPageSize;

    private DwPageCaps? PageCapsFor(string? purpose) =>
        purpose is not null && Purposes.TryGetValue(purpose, out DwPageCaps? caps) ? caps : null;

    /// <summary>The most dynamic joins one query may compose. Five by default.</summary>
    public int MaxJoins
    {
        get => _maxJoins;
        set => _maxJoins = Set(value);
    }

    /// <summary>
    /// Whether a dynamic join may run on a key that repeats on both sides. False by default.
    /// </summary>
    /// <remarks>
    /// A caller chooses the key, so without this a join on any column with few values multiplies the rows of
    /// one table by those of another: three joins of a five-thousand-row table to itself, well inside
    /// <see cref="MaxJoins"/>, are more rows than a database can count. With it off, every join has to name a
    /// key that tells the rows of one side apart, which keeps the result no larger than the tables it reads.
    /// <para>
    /// A key is a primary key, an alternate key or a unique index of the EF Core model, followed through a
    /// projection that copies it. A row type with no model behind it declares its own with <c>[Key]</c> or a
    /// member named <c>Id</c>.
    /// </para>
    /// </remarks>
    public bool AllowManyToManyJoins
    {
        get => _allowManyToManyJoins;
        set
        {
            if (_frozen)
            {
                throw new InvalidOperationException("Policy caps cannot be changed after startup.");
            }

            _allowManyToManyJoins = value;
        }
    }

    /// <summary>The most conditions one filter may contain, counted across every nested group.</summary>
    public int MaxConditions
    {
        get => _maxConditions;
        set => _maxConditions = Set(value);
    }

    /// <summary>
    /// The deepest a filter may nest its condition groups. Ten by default.
    /// </summary>
    /// <remarks>
    /// <see cref="MaxConditions"/> bounds how many conditions there are and says nothing about their
    /// shape: fifty conditions in one flat group and fifty nested fifty levels deep both pass it, and
    /// only the second makes a provider plan fifty parenthesised groups. The depth is what the
    /// planner pays for.
    /// <para>
    /// The root group is depth one, so the default allows nine levels of nesting under it — deeper
    /// than any filter a person writes and shallower than anything generated by accident.
    /// </para>
    /// </remarks>
    public int MaxConditionDepth
    {
        get => _maxConditionDepth;
        set => _maxConditionDepth = Set(value);
    }

    /// <summary>
    /// The most condition sets one segment may carry. Ten by default.
    /// </summary>
    /// <remarks>
    /// A segment is answered by one statement, and every set adds to it: a condition for a Union or an
    /// Intersect, a <c>NOT EXISTS</c> subquery for an Except, and a whole <c>UNION</c>,
    /// <c>INTERSECT</c> or <c>EXCEPT</c> operand for a type with no primary key. A set with no
    /// conditions spends nothing from <see cref="MaxConditions"/> or <see cref="MaxConditionDepth"/>,
    /// so without this cap one request could hand the database a statement of any size.
    /// <para>
    /// It also bounded the worse shape segments had before they were combined in the database: every
    /// row of every set was loaded before the page was cut, and two hundred empty sets were two
    /// hundred full-table reads for a page of three rows.
    /// </para>
    /// </remarks>
    public int MaxConditionSets
    {
        get => _maxConditionSets;
        set => _maxConditionSets = Set(value);
    }

    /// <summary>
    /// The most values one condition may carry. One thousand by default.
    /// </summary>
    /// <remarks>
    /// An <c>In</c> or a <c>NotIn</c> is one comparison per value, so a single condition can hand the
    /// database a predicate of any size while spending one condition from <see cref="MaxConditions"/>
    /// and one field from the cost budget. Counted for every condition of the where clause, the having
    /// clause and each set of a segment; the largest is what is compared.
    /// </remarks>
    public int MaxConditionValues
    {
        get => _maxConditionValues;
        set => _maxConditionValues = Set(value);
    }

    /// <summary>
    /// The most aggregates one summary may compute. Fifty by default.
    /// </summary>
    /// <remarks>
    /// Every aggregate is a column of every group, and one with no field, a <c>Count</c>, names nothing
    /// the cost budget could weigh, so without this cap one request could ask for any number of them.
    /// Each such aggregate is also charged <see cref="DefaultFieldCost"/>. The count the group-size floor
    /// adds for itself is not the caller's and is not counted.
    /// </remarks>
    public int MaxAggregates
    {
        get => _maxAggregates;
        set => _maxAggregates = Set(value);
    }

    /// <summary>The most fields one query may sort by.</summary>
    public int MaxOrderFields
    {
        get => _maxOrderFields;
        set => _maxOrderFields = Set(value);
    }

    /// <summary>The deepest navigation path a field may traverse.</summary>
    public int MaxNavigationDepth
    {
        get => _maxNavigationDepth;
        set => _maxNavigationDepth = Set(value);
    }

    /// <summary>
    /// The most a single query may spend, summed over every field reference the caller wrote.
    /// </summary>
    /// <remarks>
    /// A reference costs the field's <c>[DwCost]</c> weight, or <see cref="DefaultFieldCost"/> when
    /// nothing weighs it; a summary aggregate with no field, such as a <c>Count</c>, costs
    /// <see cref="DefaultFieldCost"/> too. Under the strict tier, outside a dry run, the total is checked
    /// after every field has passed its gate; otherwise before. Every reference is charged, not every
    /// distinct field: charging per field
    /// would let a caller generate the same work by naming one field a thousand times, which is the
    /// case this cap exists for.
    /// <para>
    /// The default is deliberately generous, as every other cap here is. A control that refuses
    /// working queries the day a library is upgraded is a control that gets switched off.
    /// </para>
    /// </remarks>
    public int MaxQueryCost
    {
        get => _maxQueryCost;
        set => _maxQueryCost = Set(value);
    }

    /// <summary>
    /// What one reference to an unweighted field, or one aggregate with no field, spends against
    /// <see cref="MaxQueryCost"/>.
    /// </summary>
    /// <remarks>
    /// Separate from the cap so a host can decide what "ordinary" costs. Zero is accepted and means
    /// only fields carrying an explicit <c>[DwCost]</c> are charged at all, which is the posture for
    /// a model that weighs its few expensive fields and wants the rest free.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
    public int DefaultFieldCost
    {
        get => _defaultFieldCost;
        set
        {
            if (_frozen)
            {
                throw new InvalidOperationException("Policy caps cannot be changed after startup.");
            }

            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value), value,
                    "A field cost cannot be negative: a query would buy budget back by naming a field.");
            }

            _defaultFieldCost = value;
        }
    }

    /// <summary>
    /// The most audit events one context may hold before being drained.
    /// </summary>
    /// <remarks>
    /// Reaching it refuses the query rather than dropping the record. That is the fail-closed
    /// reading and the only defensible one: an audited field whose log has quietly stopped being
    /// written is exactly the outcome <c>[DwAudit]</c> exists to make impossible.
    /// <para>
    /// The default is far above what one request can produce — a context is built per request and
    /// drained with it — so reaching it means a context is being reused across many requests
    /// without ever being drained, which is a leak worth failing on.
    /// </para>
    /// </remarks>
    public int MaxAuditEvents
    {
        get => _maxAuditEvents;
        set => _maxAuditEvents = Set(value);
    }

    /// <summary>
    /// The smallest group a summary may report, below which the group is suppressed.
    /// </summary>
    /// <remarks>
    /// The k-anonymity floor of design section 7.2, and the half that keeps
    /// <c>AllowAggregate</c> from being an opening rather than a permission: aggregation over a
    /// group of one returns that row's exact value under any function, so permitting a masked field
    /// to be aggregated without a floor hands back precisely what the mask was there to hide.
    /// <para>
    /// A deployment that never mentions this gets <see cref="DefaultMinGroupSize"/>. A deployment
    /// that writes <c>MinGroupSize = 1</c> gets no floor at all, in production, with nothing
    /// refused and nothing warned about. Those are two different instructions and the difference is
    /// readable through <see cref="IsMinGroupSizeSet"/> — which is the whole reason this is not
    /// simply defaulted to one. Shipping the safe value as the default and the unsafe value as an
    /// explicit sentence is the only arrangement that is both safe by default and honest about
    /// whose choice it is.
    /// </para>
    /// <para>
    /// Above one it applies to every grouped summary rather than only to those touching a
    /// transformed field — a group of one is a re-identification risk whatever is in it, and making
    /// the floor conditional on a transform would leave an unmasked-but-sensitive field with none.
    /// </para>
    /// <para>
    /// A field may raise it for itself through <c>MinGroupSize</c> on the attribute that transforms
    /// it. The effective floor is the largest in play.
    /// </para>
    /// </remarks>
    public int MinGroupSize
    {
        get => _minGroupSize == 0 ? DefaultMinGroupSize : _minGroupSize;
        set => _minGroupSize = Set(value);
    }

    /// <summary>
    /// True when a deployment set <see cref="MinGroupSize"/> itself, rather than inheriting
    /// <see cref="DefaultMinGroupSize"/>.
    /// </summary>
    /// <remarks>
    /// Reported because "off" and "never configured" have to be told apart by something. Without
    /// this the only way to switch the floor off would be to write the value the default already
    /// holds, and a startup check could not tell a deliberate opt-out from a deployment that had
    /// never heard of the setting — which is exactly the trap that makes refusing to start the
    /// wrong control here.
    /// </remarks>
    public bool IsMinGroupSizeSet => _minGroupSize != 0;

    /// <summary>
    /// How many levels of type a schema request walks when it names no depth of its own.
    /// </summary>
    /// <remarks>
    /// Two: the entity's own fields, plus one level of navigation. Separate from
    /// <see cref="MaxNavigationDepth"/> on purpose — that one says how deep a <em>query</em> may
    /// reach and stays at four, while this says how much of that a single <em>description</em>
    /// carries. A caller can still filter on a path the default schema does not list, and can ask
    /// for it by name.
    /// <para>
    /// The walk was previously bounded only by the query cap, which enumerated every
    /// <c>Manager.Subordinates.Manager</c> combination a self-referencing entity allows: 335 fields
    /// for a thirty-three property type, correct and unusable as a field picker. A request names a
    /// deeper level, or a subtree, when it wants one.
    /// </para>
    /// </remarks>
    public int SchemaDepth
    {
        get => _schemaDepth;
        set => _schemaDepth = Set(value);
    }

    /// <summary>
    /// How many times one type may appear on a single path before the schema stops descending.
    /// </summary>
    /// <remarks>
    /// Two, which is the entity plus one self-reference: <c>Manager.Email</c> is described and
    /// <c>Manager.Manager.Email</c> is not. Both remain queryable, and the second remains reachable
    /// by asking for the <c>Manager.Manager</c> subtree, because the count is taken within the view
    /// a request asked for rather than from the entity. That is what keeps drilling productive —
    /// counting from the entity would make a request for that subtree describe nothing at all.
    /// <para>
    /// Raising it to <see cref="MaxNavigationDepth"/> restores the exhaustive listing, for a
    /// consumer that genuinely wants every combination in one response.
    /// </para>
    /// </remarks>
    public int SchemaCycleLimit
    {
        get => _schemaCycleLimit;
        set => _schemaCycleLimit = Set(value);
    }

    /// <summary>
    /// The most fields one schema response may carry before it is cut short.
    /// </summary>
    /// <remarks>
    /// A ceiling rather than a shape. <see cref="SchemaDepth"/> and <see cref="SchemaCycleLimit"/>
    /// are what keep an ordinary response small; this exists so that no combination of requested
    /// paths and depth can ask the endpoint to build an unbounded one.
    /// <para>
    /// Two thousand, which is far above what a default request produces — the thirty-three property
    /// entity that motivated all of this returns fifty-nine — so reaching it means a deliberately
    /// deep or many-rooted request rather than an ordinary one. Reaching it sets
    /// <c>PolicySchema.Truncated</c> rather than throwing: a field picker missing its tail can say
    /// so, where a failed request can only say nothing.
    /// </para>
    /// </remarks>
    public int MaxSchemaFields
    {
        get => _maxSchemaFields;
        set => _maxSchemaFields = Set(value);
    }

    /// <summary>Prevents any further change, to these caps and to every purpose's.</summary>
    internal void Freeze()
    {
        _frozen = true;
        Purposes.Freeze();
    }

    /// <summary>
    /// Guards a setter against post-startup mutation and against a nonsensical limit.
    /// </summary>
    private int Set(int value)
    {
        if (_frozen)
        {
            throw new InvalidOperationException("Policy caps cannot be changed after startup.");
        }

        if (value < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A cap must be at least 1.");
        }

        return value;
    }
}
