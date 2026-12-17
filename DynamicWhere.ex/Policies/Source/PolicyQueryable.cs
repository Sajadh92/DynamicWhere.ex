using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Audit;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Source;
using Microsoft.EntityFrameworkCore;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Reflection;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// A query with a caller attached. Every method sanitizes what it is given, hands the result to the
/// existing extension method unchanged, and records what was decided.
/// </summary>
/// <typeparam name="T">The entity type being queried.</typeparam>
/// <remarks>
/// The handle exists so that enforcement is visible at the call site. An implicit interceptor would
/// guard more queries with less ceremony, but it would also make the guarded and unguarded paths
/// indistinguishable in a code review, and <c>[DwEntity(RequirePolicy = true)]</c> is what closes
/// the gap for types that must never be read without one.
/// <para>
/// The surface mirrors the unguarded one method for method. Anything missing here is a method a
/// caller has to drop out of the guarded path to reach, which is the same hole
/// <c>RequirePolicy</c> exists to close.
/// </para>
/// </remarks>
public sealed class PolicyQueryable<T> where T : class
{
    private readonly IQueryable<T> _source;
    private readonly DwPolicyContext _context;
    private readonly PolicyResolver _resolver;
    private readonly DwPolicyOptions _options;
    private readonly PolicyTrace? _carried;

    // True once a composed Order has run on this chain, whether or not any of its orders survived the
    // gate. A caller whose orders were all dropped still sent orders, and gets no default in their place.
    private readonly bool _ordered;

    // True once a composed Select, or a composed Filter carrying a projection, has run on this chain.
    // Such a chain stays in whatever order it had: the default is for the rows the caller's source
    // makes, and a projection the caller composes afterwards is theirs to order.
    private readonly bool _projected;

    private TypePolicy? _typePolicy;

    /// <summary>
    /// Initializes the handle.
    /// </summary>
    internal PolicyQueryable(
        IQueryable<T> source,
        DwPolicyContext context,
        PolicyResolver resolver,
        DwPolicyOptions options,
        PolicyTrace? carried = null,
        bool ordered = false,
        bool projected = false)
    {
        _source = source;
        _context = context;
        _resolver = resolver;
        _options = options;
        _carried = carried;
        _ordered = ordered;
        _projected = projected;
    }

    /// <summary>
    /// What this type's policy says that no single field can answer, resolved once per handle.
    /// </summary>
    /// <remarks>
    /// A handle is per query, so this is one provider sweep however many methods are chained onto
    /// it. It cannot be cached per type: a runtime rule may set an alias or a transform, so the
    /// answer varies by caller.
    /// </remarks>
    private TypePolicy TypePolicy => _typePolicy ??= _resolver.ResolveType(typeof(T), _context);

    /// <summary>Transforms the rows of a filter or segment result on their way out.</summary>
    /// <param name="rows">The materialized rows.</param>
    /// <param name="projected">The projection they were read through, or null for whole rows.</param>
    /// <param name="trace">Collects what was transformed.</param>
    /// <param name="segment">True for a segment's rows, whose field refusals carry the segment's code.</param>
    private void Outbound(
        System.Collections.IEnumerable rows, List<string>? projected, PolicyTrace trace, bool segment = false)
    {
        IReadOnlyList<Masking.GraphWalker.UnnamedRead> unnamed = ResultTransformer.Rows(
            rows, typeof(T), TypePolicy, projected, _context, _options, trace,
            _resolver.ReadsAttributes, PastTheWalk(projected));

        foreach (Masking.GraphWalker.UnnamedRead read in unnamed)
        {
            RecordUnnamed(typeof(T), read, trace, segment);
        }
    }

    /// <summary>Transforms the dynamic rows of a joined filter result across root and joined entities.</summary>
    private void OutboundJoinedDynamic(
        List<dynamic> rows,
        FilterSanitizer.SanitizedJoinPlan<Filter> plan,
        PolicyTrace trace)
    {
        IReadOnlyList<ResultTransformer.JoinedUnnamedRead> unnamed = ResultTransformer.RowsJoinedDynamic(
            rows,
            typeof(T),
            plan,
            _context,
            _options,
            trace,
            _resolver.ReadsAttributes,
            PastTheWalk(plan.RootProjectedPaths));

        foreach (ResultTransformer.JoinedUnnamedRead entry in unnamed)
        {
            RecordUnnamed(entry.EntityType, entry.Read, trace, segment: false);
        }
    }

    /// <summary>
    /// Records the read of an audited member the rows handed back where no path of the policy names it,
    /// refusing the result when there is no room left to record it.
    /// </summary>
    /// <remarks>
    /// The gate records a use by path, before the query runs. A member only a subtype of the row
    /// declares, or one past the four segments the policy names, has no path it could ask about, so it
    /// came back with the row and nothing was written down. It is recorded once the rows say it is
    /// there: one event per path, for Select, as a named member is. The cap is the gate's own, and so
    /// is what it does at the cap: fail closed, with the field refusal where the tier hides existence,
    /// since only a real, audited member can reach it. The rows are withheld with the refusal.
    /// </remarks>
    private void RecordUnnamed(Type entityType, Masking.GraphWalker.UnnamedRead read, PolicyTrace trace, bool segment)
    {
        bool dryRun = _options.DryRun || _context.DryRun;

        DwAuditEvent recorded = new(
            DateTimeOffset.UtcNow,
            entityType.FullName ?? entityType.Name,
            read.Path,
            PolicyFeature.Select,
            read.Effect,
            _context.Subjects,
            _context.Purpose,
            _options.Tier,
            dryRun);

        if (_context.TryRecordAudit(recorded, _options.Caps.MaxAuditEvents))
        {
            return;
        }

        string origin =
            $"MaxAuditEvents cap ({_options.Caps.MaxAuditEvents}) reached with the buffer undrained";

        trace.Add(new PolicyDecision(read.Path, PolicyFeature.Select, PolicyAction.Denied, origin));

        bool strict = _options.Tier == DwTier.Strict;

        if (strict && !dryRun)
        {
            throw segment
                ? new PolicyException(PolicyErrorCode.FieldDeniedForSegment, "*", PolicyFeature.Segment, _options.Tier)
                {
                    AuditPath = read.Path
                }
                : new PolicyException(PolicyErrorCode.FieldDeniedForSelect, "*", PolicyFeature.Select, _options.Tier)
                {
                    AuditPath = read.Path
                };
        }

        throw new PolicyException(
            PolicyErrorCode.CapExceeded, strict ? "*" : read.Path, PolicyFeature.Select, _options.Tier)
        {
            SourceOrigin = origin,
            AuditPath = read.Path
        };
    }

    /// <summary>
    /// The transforms of the members a projection names past the attribute walk's depth, or null when it
    /// names none.
    /// </summary>
    /// <remarks>
    /// The type's transforms are listed by the paths the walk names, which stop at four segments, and a
    /// host that raises <c>Caps.MaxNavigationDepth</c> lets a projection name a fifth. The resolver
    /// reads such a member's own attributes, so its chain is known; it is handed to the outbound walk
    /// beside the type's list, which applies it by path whatever the row is, a generated one included,
    /// where no member carries an attribute to find it by.
    /// </remarks>
    private IReadOnlyDictionary<string, ValueTransform>? PastTheWalk(IReadOnlyCollection<string>? projected)
    {
        if (projected is null)
        {
            return null;
        }

        Dictionary<string, ValueTransform>? found = null;

        foreach (string spelled in projected)
        {
            // Keyed as the policy names the path, which is how the outbound walk navigates the rows.
            string path = AttributePolicyProvider.PolicyPath(typeof(T), spelled);

            if (path.Count(character => character == '.') < AttributePolicyProvider.MaxDepth
                || TypePolicy.Transforms.ContainsKey(path))
            {
                continue;
            }

            if (_resolver.Resolve(typeof(T), path, _context).Transform is { IsEmpty: false } chain)
            {
                (found ??= new Dictionary<string, ValueTransform>(StringComparer.OrdinalIgnoreCase))[path] = chain;
            }
        }

        return found;
    }

    /// <summary>
    /// What the policy did to the most recent call on this handle.
    /// </summary>
    /// <remarks>
    /// Always set, whatever the tier. The methods returning a result object also attach the record to
    /// it when <c>DwPolicyOptions.IncludeTraceInResult</c> allows, which by default it does not under
    /// the strict tier. A composable method returns a query, which has nowhere to carry it, so this is
    /// where a caller composing a query by hand, or reading a strict result, sees what was dropped.
    /// </remarks>
    public PolicyTrace? LastTrace { get; private set; }

    // ------------------------------------------------------------------ terminal, filter

    /// <summary>Applies a filter and returns the matching page.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    public FilterResult<T> ToList(Filter filter, bool getQueryString = false)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            Filter sanitized = Sanitize(filter, trace);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                FilterResult<T> result = Guarded().ToList(sanitized, getQueryString);

                Outbound(result.Data, sanitized.Selects, trace);

                result.Policy = _options.TraceInResult ? trace : null;

                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter asynchronously and returns the matching page.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    public Task<FilterResult<T>> ToListAsync(Filter filter, bool getQueryString = false) =>
        ToListAsync(filter, getQueryString, CancellationToken.None);

    /// <summary>Applies a filter asynchronously and returns the matching page.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<T>> ToListAsync(Filter filter, CancellationToken cancellationToken) =>
        ToListAsync(filter, false, cancellationToken);

    /// <summary>Applies a filter asynchronously and returns the matching page.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<T>> ToListAsync(
        Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            Filter sanitized = Sanitize(filter, trace);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                FilterResult<T> result = await Guarded().ToListAsync(sanitized, getQueryString, cancellationToken);

                Outbound(result.Data, sanitized.Selects, trace);

                result.Policy = _options.TraceInResult ? trace : null;

                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    public FilterResult<dynamic> ToListDynamic(Filter filter, bool getQueryString = false)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            Filter sanitized = Sanitize(filter, trace);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                FilterResult<dynamic> result = Guarded().ToListDynamic(sanitized, getQueryString);

                Outbound(result.Data, sanitized.Selects, trace);

                // After transformation, not before: the transform pipeline reads the generated columns
                // by the names the projection baked in, and renaming first would leave it looking for
                // columns that no longer exist.
                ResultTransformer.Rename(result.Data, TypePolicy, trace);

                result.Policy = _options.TraceInResult ? trace : null;

                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter asynchronously and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, bool getQueryString = false) =>
        ToListAsyncDynamic(filter, getQueryString, CancellationToken.None);

    /// <summary>Applies a filter asynchronously and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken) =>
        ToListAsyncDynamic(filter, false, cancellationToken);

    /// <summary>Applies a filter asynchronously and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            Filter sanitized = Sanitize(filter, trace);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                FilterResult<dynamic> result = await Guarded().ToListAsyncDynamic(sanitized, getQueryString, cancellationToken);

                Outbound(result.Data, sanitized.Selects, trace);

                // After transformation, not before: the transform pipeline reads the generated columns
                // by the names the projection baked in, and renaming first would leave it looking for
                // columns that no longer exist.
                ResultTransformer.Rename(result.Data, TypePolicy, trace);

                result.Policy = _options.TraceInResult ? trace : null;

                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    // ----------------------------------------------------------------- terminal, summary

    /// <summary>Applies a summary and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the summary.</exception>
    public SummaryResult ToList(Summary summary, bool getQueryString = false)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            Summary sanitized = Sanitize(summary, trace);

            CallerNames? names = CallerNames.For(sanitized, TypePolicy);

            sanitized = names?.Stand(sanitized) ?? sanitized;

            return CallerNames.Run(names, trace, () =>
            {
                using (PolicyScope.Enter(_context, LastTrace))
                {
                    SummaryResult result = Guarded().ToList(sanitized, getQueryString);

                    // First of the three, and the order matters. A group below the floor is one the caller
                    // may not see at all, so nothing downstream should form an opinion about it: transformed
                    // second, two suppressed groups whose keys collided once rounded refused the whole
                    // summary, denying a result because of rows that were never going to be returned.
                    //
                    // It reads a column this library added and nothing has transformed, so running first
                    // costs it nothing.
                    int floor = GroupFloor.For(sanitized, typeof(T), TypePolicy, _options);

                    ResultTransformer.Suppress(
                        result, floor, _options.DryRun || _context.DryRun, trace);

                    ResultTransformer.Summary(result, sanitized, typeof(T), TypePolicy, _context, _options, trace);

                    // After the collision check, which reads the real column names. A summary key is a
                    // generated column like any other, so it follows the same vocabulary the schema
                    // advertises — and the same pass drops the group-size count the floor added for itself.
                    ResultTransformer.Rename(
                        result.Data, TypePolicy, trace, floor > 1 ? GroupFloor.SizeAlias : null);

                    result.Policy = _options.TraceInResult ? trace : null;

                    return result;
                }
            }, result => result.Data);
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a summary asynchronously and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the summary.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString = false) =>
        ToListAsync(summary, getQueryString, CancellationToken.None);

    /// <summary>Applies a summary asynchronously and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the summary.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, CancellationToken cancellationToken) =>
        ToListAsync(summary, false, cancellationToken);

    /// <summary>Applies a summary asynchronously and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the summary.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SummaryResult> ToListAsync(
        Summary summary, bool getQueryString, CancellationToken cancellationToken)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            Summary sanitized = Sanitize(summary, trace);

            CallerNames? names = CallerNames.For(sanitized, TypePolicy);

            sanitized = names?.Stand(sanitized) ?? sanitized;

            return await CallerNames.RunAsync(names, trace, async () =>
            {
                using (PolicyScope.Enter(_context, LastTrace))
                {
                    SummaryResult result = await Guarded().ToListAsync(sanitized, getQueryString, cancellationToken);

                    // First of the three, and the order matters. A group below the floor is one the caller
                    // may not see at all, so nothing downstream should form an opinion about it: transformed
                    // second, two suppressed groups whose keys collided once rounded refused the whole
                    // summary, denying a result because of rows that were never going to be returned.
                    //
                    // It reads a column this library added and nothing has transformed, so running first
                    // costs it nothing.
                    int floor = GroupFloor.For(sanitized, typeof(T), TypePolicy, _options);

                    ResultTransformer.Suppress(
                        result, floor, _options.DryRun || _context.DryRun, trace);

                    ResultTransformer.Summary(result, sanitized, typeof(T), TypePolicy, _context, _options, trace);

                    // After the collision check, which reads the real column names. A summary key is a
                    // generated column like any other, so it follows the same vocabulary the schema
                    // advertises — and the same pass drops the group-size count the floor added for itself.
                    ResultTransformer.Rename(
                        result.Data, TypePolicy, trace, floor > 1 ? GroupFloor.SizeAlias : null);

                    result.Policy = _options.TraceInResult ? trace : null;

                    return result;
                }
            }, result => result.Data);
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    // ----------------------------------------------------------------- terminal, segment

    /// <summary>Applies a set operation asynchronously and returns the combined page.</summary>
    /// <param name="segment">The caller's segment. Never modified.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="segment"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the segment.</exception>
    public Task<SegmentResult<T>> ToListAsync(Segment segment) =>
        ToListAsync(segment, CancellationToken.None);

    /// <summary>Applies a set operation asynchronously and returns the combined page.</summary>
    /// <param name="segment">The caller's segment. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="segment"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the segment.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SegmentResult<T>> ToListAsync(Segment segment, CancellationToken cancellationToken)
    {
        try
        {
            PolicyTrace trace = NewTrace();

            // Before the sanitizing, as every other terminal does it, so a refused segment leaves
            // its own trace readable rather than the request before it.
            LastTrace = trace;

            Segment sanitized = FilterSanitizer.Sanitize<T>(
                segment, _resolver, _context, _options, trace,
                applyDefaultOrder: TakesDefaultOrder,
                rows: RowShape.Of(_source),
                tiebreak: TakesTiebreak);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                SegmentResult<T> result = await Guarded().ToListAsync(sanitized, cancellationToken);

                Outbound(result.Data, sanitized.Selects, trace, segment: true);

                result.Policy = _options.TraceInResult ? trace : null;

                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    // --------------------------------------------------------------------- composable

    /// <summary>Projects the allowed subset of the requested fields.</summary>
    /// <param name="fields">The fields to project.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses every requested field.</exception>
    public PolicyQueryable<T> Select(List<string> fields)
    {
        try
        {
            Filter sanitized = SanitizeClause(new Filter { Selects = fields });

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return Chain(Scoped(sanitized).Select(sanitized.Selects!), projected: true);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Projects the allowed subset of the requested fields as dynamic objects.</summary>
    /// <param name="fields">The fields to project.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses every requested field.</exception>
    public IQueryable SelectDynamic(List<string> fields)
    {
        try
        {
            RefuseUnmaterialized(nameof(SelectDynamic), nameof(ToListDynamic));

            Filter sanitized = SanitizeClause(new Filter { Selects = fields });

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return Scoped(sanitized).SelectDynamic(sanitized.Selects!);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies one condition.</summary>
    /// <param name="condition">The condition to apply.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses the condition.</exception>
    public PolicyQueryable<T> Where(Condition condition)
    {
        try
        {
            ConditionGroup group = new();

            group.Conditions.Add(condition);

            Filter sanitized = SanitizeClause(new Filter { ConditionGroup = group });

            // The whole group, not Conditions[0]. Once a forced predicate is injected, index zero is
            // the library's own term and the caller's condition has moved into a subgroup -- taking the
            // first condition would silently drop what the caller actually asked for.
            using (PolicyScope.Enter(_context, LastTrace))
            {
                return Chain(Scoped(sanitized));
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a group of conditions.</summary>
    /// <param name="group">The conditions to apply.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses any condition.</exception>
    public PolicyQueryable<T> Where(ConditionGroup group)
    {
        try
        {
            Filter sanitized = SanitizeClause(new Filter { ConditionGroup = group });

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return Chain(Scoped(sanitized));
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Sorts by one field, unless the policy refuses it.</summary>
    /// <param name="order">The sort to apply.</param>
    /// <exception cref="PolicyException">Thrown in the strict tier when the policy refuses the field.</exception>
    public PolicyQueryable<T> Order(OrderBy order) => Order(new List<OrderBy> { order });

    /// <summary>Sorts by the allowed subset of the requested fields.</summary>
    /// <param name="orders">The sorts to apply.</param>
    /// <exception cref="PolicyException">Thrown in the strict tier when the policy refuses a field.</exception>
    public PolicyQueryable<T> Order(List<OrderBy> orders)
    {
        try
        {
            // The one clause that carries a caller's orders, so the one that ends them with the type's
            // default when the type or the posture asks for it as a tiebreak.
            Filter sanitized = SanitizeClause(new Filter { Orders = orders }, tiebreak: TakesTiebreak);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return Chain(Scoped(sanitized).Order(sanitized.Orders!), ordered: true);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Takes one page, unless it exceeds the configured cap.</summary>
    /// <param name="page">The page to take.</param>
    /// <exception cref="PolicyException">Thrown when the page exceeds the cap.</exception>
    public PolicyQueryable<T> Page(PageBy page)
    {
        try
        {
            // A query nothing has ordered takes the type's default, gated like any other order. One the
            // caller ordered keeps that order: a default applied here would replace it.
            Filter sanitized = SanitizeClause(new Filter { Page = page }, applyDefaultOrder: TakesDefaultOrder);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                IQueryable<T> scoped = Scoped(sanitized);

                if (sanitized.Orders is { Count: > 0 })
                {
                    scoped = scoped.Order(sanitized.Orders);
                }

                return Chain(scoped.Page(sanitized.Page!));
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Groups and aggregates, unless the policy refuses a key or an aggregate.</summary>
    /// <param name="groupBy">The grouping to apply.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="groupBy"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses a key or an aggregated field.</exception>
    /// <remarks>
    /// Runs through the summary pipeline rather than core <c>Group</c>. The sanitizer adds the group
    /// floor's count and the <c>HAVING</c> that enforces it, and core <c>Group</c> takes no
    /// <c>Having</c> — so grouping directly here would hand back exactly the small groups the floor
    /// exists to suppress, with the floor's own count sitting in them as a column.
    /// </remarks>
    public IQueryable Group(GroupBy groupBy)
    {
        // A null argument, refused as core Group refuses it. Wrapped in a summary unchecked, it would be
        // refused as a summary that names no grouping, a malformed request rather than a bad call.
        if (groupBy is null)
        {
            throw new ArgumentNullException(nameof(groupBy));
        }

        try
        {
            RefuseUnmaterialized(nameof(Group), "ToList(Summary)");

            Summary sanitized = Sanitize(new Summary { GroupBy = groupBy }, NewTrace());

            // No page. The sanitizer fills one in from DwCaps.DefaultPageSize for a summary that sent
            // none, but Group takes no page and no order: what came back would be the first groups in no
            // particular order, with nothing a caller could pass to reach the rest. The caller pages
            // what this returns, as it always did, or sends a Summary, which carries a page.
            sanitized.Page = null;

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return WithoutGroupSize(Guarded().Summary(sanitized), sanitized);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a whole filter and returns the query, without executing it.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    public PolicyQueryable<T> Filter(Filter filter)
    {
        try
        {
            PolicyTrace trace = NewTrace();
            Filter sanitized = Sanitize(filter, trace);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                // A caller who sent orders gets no default later in the chain, whether or not any of
                // them survived, exactly as a composed Order does.
                return Chain(
                    Guarded().Filter(sanitized),
                    ordered: filter.Orders is { Count: > 0 },
                    projected: sanitized.Selects is not null);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a whole filter and returns a dynamic query, without executing it.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter.</exception>
    public IQueryable FilterDynamic(Filter filter)
    {
        try
        {
            RefuseUnmaterialized(nameof(FilterDynamic), nameof(ToListDynamic));

            PolicyTrace trace = NewTrace();
            Filter sanitized = Sanitize(filter, trace);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return Guarded().FilterDynamic(sanitized);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a summary and returns the query, without executing it.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the summary.</exception>
    public IQueryable Summary(Summary summary)
    {
        try
        {
            RefuseUnmaterialized(nameof(Summary), "ToList(Summary)");

            Summary sanitized = Sanitize(summary, NewTrace());

            using (PolicyScope.Enter(_context, LastTrace))
            {
                return WithoutGroupSize(Guarded().Summary(sanitized), sanitized);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    // --------------------------------------------------------- dynamic joins (terminal & composable)

    /// <summary>Joins one source and starts a guarded chain of clauses over the joined rows.</summary>
    /// <param name="join">The join. Never modified.</param>
    /// <param name="joinSources">
    /// Allowed joinable query sources keyed by target name. Only the join's own target is read, and the query found
    /// for it is kept for the rest of the chain.
    /// </param>
    /// <returns>A <see cref="PolicyJoinedQuery{T}"/> over this handle.</returns>
    /// <remarks>
    /// Nothing is judged here. The chain records its clauses and the method that ends it runs them as one request
    /// through the joined methods of this handle, so the policy reads the whole request once, as it reads a filter
    /// carrying the same joins.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="join"/> or <paramref name="joinSources"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the join is of no known type or its <c>On</c> list holds a null entry.</exception>
    public PolicyJoinedQuery<T> Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        if (join is null)
        {
            throw new ArgumentNullException(nameof(join));
        }

        return Join(new List<JoinBy> { join }, joinSources);
    }

    /// <summary>Joins several sources and starts a guarded chain of clauses over the joined rows.</summary>
    /// <param name="joins">
    /// The joins, in the order of their <see cref="JoinBy.Sort"/> values. An empty list joins nothing. Never modified.
    /// </param>
    /// <param name="joinSources">
    /// Allowed joinable query sources keyed by target name. Only the joins' own targets are read, and the queries
    /// found for them are kept for the rest of the chain.
    /// </param>
    /// <returns>A <see cref="PolicyJoinedQuery{T}"/> over this handle.</returns>
    /// <remarks>
    /// Nothing is judged here. See <see cref="Join(JoinBy, IReadOnlyDictionary{string, IQueryable})"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="joins"/> or <paramref name="joinSources"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown when the list holds a null entry or a join of no known type, or when two of its joins name one target
    /// and the dictionary holds a different query under each spelling.
    /// </exception>
    public PolicyJoinedQuery<T> Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        if (joins is null)
        {
            throw new ArgumentNullException(nameof(joins));
        }

        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        return new PolicyJoinedQuery<T>(this, JoinedRequest.Of(joins, joinSources));
    }

    /// <summary>Applies a filter carrying dynamic joins and returns the matching page of root entities.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> or <paramref name="joinSources"/> is null.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the filter or its joins.</exception>
    public FilterResult<T> ToList(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            FilterSanitizer.SanitizedJoinPlan<Filter> plan = SanitizeJoined(
                filter, joinSources, trace, isTypedRootProjection: true);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                FilterResult<T> result = JoinQueryEngine.ToListTyped(
                    Guarded(), plan.Clause, joinSources, getQueryString, overrides);

                Outbound(result.Data, plan.Clause.Selects, trace);
                result.Policy = _options.TraceInResult ? trace : null;
                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter carrying dynamic joins asynchronously and returns the matching page of root entities.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    public Task<FilterResult<T>> ToListAsync(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false) =>
        ToListAsync(filter, joinSources, getQueryString, CancellationToken.None);

    /// <summary>Applies a filter carrying dynamic joins asynchronously and returns the matching page of root entities.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    public Task<FilterResult<T>> ToListAsync(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        CancellationToken cancellationToken) =>
        ToListAsync(filter, joinSources, false, cancellationToken);

    /// <summary>Applies a filter carrying dynamic joins asynchronously and returns the matching page of root entities.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    public async Task<FilterResult<T>> ToListAsync(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            FilterSanitizer.SanitizedJoinPlan<Filter> plan = SanitizeJoined(
                filter, joinSources, trace, isTypedRootProjection: true);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                FilterResult<T> result = await JoinQueryEngine.ToListTypedAsync(
                    Guarded(), plan.Clause, joinSources, getQueryString, cancellationToken, overrides);

                Outbound(result.Data, plan.Clause.Selects, trace);
                result.Policy = _options.TraceInResult ? trace : null;
                return result;
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter carrying dynamic joins and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    public FilterResult<dynamic> ToListDynamic(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            FilterSanitizer.SanitizedJoinPlan<Filter> plan = SanitizeJoined(
                filter, joinSources, trace, isTypedRootProjection: false);

            CallerNames? names = CallerNames.For(plan.Clause);

            plan = names?.Stand(plan, names.Stand(plan.Clause)) ?? plan;

            return CallerNames.Run(names, trace, () =>
            {
                using (PolicyScope.Enter(_context, LastTrace))
                {
                    if (plan.JoinedEntities.Count == 0)
                    {
                        FilterResult<dynamic> plainResult = Guarded().ToListDynamic(plan.Clause, getQueryString);
                        Outbound(plainResult.Data, plan.Clause.Selects, trace);
                        ResultTransformer.Rename(plainResult.Data, TypePolicy, trace);
                        plainResult.Policy = _options.TraceInResult ? trace : null;
                        return plainResult;
                    }

                    IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                    FilterResult<dynamic> result = JoinQueryEngine.ToListDynamic(
                        Guarded(), plan.Clause, joinSources, getQueryString, overrides);

                    OutboundJoinedDynamic(result.Data, plan, trace);
                    ResultTransformer.RenameJoinedDynamic(result.Data, plan, trace);

                    result.Policy = _options.TraceInResult ? trace : null;
                    return result;
                }
            }, result => result.Data);
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter carrying dynamic joins asynchronously and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false) =>
        ToListAsyncDynamic(filter, joinSources, getQueryString, CancellationToken.None);

    /// <summary>Applies a filter carrying dynamic joins asynchronously and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        CancellationToken cancellationToken) =>
        ToListAsyncDynamic(filter, joinSources, false, cancellationToken);

    /// <summary>Applies a filter carrying dynamic joins asynchronously and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    public async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            FilterSanitizer.SanitizedJoinPlan<Filter> plan = SanitizeJoined(
                filter, joinSources, trace, isTypedRootProjection: false);

            CallerNames? names = CallerNames.For(plan.Clause);

            plan = names?.Stand(plan, names.Stand(plan.Clause)) ?? plan;

            return await CallerNames.RunAsync(names, trace, async () =>
            {
                using (PolicyScope.Enter(_context, LastTrace))
                {
                    if (plan.JoinedEntities.Count == 0)
                    {
                        FilterResult<dynamic> plainResult = await Guarded().ToListAsyncDynamic(
                            plan.Clause, getQueryString, cancellationToken);
                        Outbound(plainResult.Data, plan.Clause.Selects, trace);
                        ResultTransformer.Rename(plainResult.Data, TypePolicy, trace);
                        plainResult.Policy = _options.TraceInResult ? trace : null;
                        return plainResult;
                    }

                    IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                    FilterResult<dynamic> result = await JoinQueryEngine.ToListDynamicAsync(
                        Guarded(), plan.Clause, joinSources, getQueryString, cancellationToken, overrides);

                    OutboundJoinedDynamic(result.Data, plan, trace);
                    ResultTransformer.RenameJoinedDynamic(result.Data, plan, trace);

                    result.Policy = _options.TraceInResult ? trace : null;
                    return result;
                }
            }, result => result.Data);
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a summary carrying dynamic joins and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    public SummaryResult ToList(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            FilterSanitizer.SanitizedJoinPlan<Summary> plan = SanitizeJoined(summary, joinSources, trace);

            CallerNames? names = CallerNames.For(plan.Clause, plan.JoinedEntities.Select(joined => joined.TypePolicy).Append(plan.RootPolicy).ToArray());

            plan = names?.Stand(plan, names.Stand(plan.Clause)) ?? plan;

            return CallerNames.Run(names, trace, () =>
            {
                using (PolicyScope.Enter(_context, LastTrace))
                {
                    if (plan.JoinedEntities.Count == 0)
                    {
                        SummaryResult plainResult = Guarded().ToList(plan.Clause, getQueryString);
                        int plainFloor = GroupFloor.For(plan.Clause, typeof(T), TypePolicy, _options);
                        ResultTransformer.Suppress(plainResult, plainFloor, _options.DryRun || _context.DryRun, trace);
                        ResultTransformer.Summary(plainResult, plan.Clause, typeof(T), TypePolicy, _context, _options, trace);
                        ResultTransformer.Rename(plainResult.Data, TypePolicy, trace, plainFloor > 1 ? GroupFloor.SizeAlias : null);
                        plainResult.Policy = _options.TraceInResult ? trace : null;
                        return plainResult;
                    }

                    IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                    SummaryResult result = JoinQueryEngine.ToListSummary(
                        Guarded(), plan.Clause, joinSources, getQueryString, overrides);

                    ResultTransformer.SuppressJoined(result, plan.Floors, _options.DryRun || _context.DryRun, trace);
                    ResultTransformer.SummaryJoined(result, plan.Clause, typeof(T), plan, _context, _options, trace);
                    ResultTransformer.RenameJoinedSummary(
                        result.Data, plan, trace, plan.Floors.SelectMany(floor => floor.Columns).ToList());

                    result.Policy = _options.TraceInResult ? trace : null;
                    return result;
                }
            }, result => result.Data);
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a summary carrying dynamic joins asynchronously and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    public Task<SummaryResult> ToListAsync(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false) =>
        ToListAsync(summary, joinSources, getQueryString, CancellationToken.None);

    /// <summary>Applies a summary carrying dynamic joins asynchronously and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    public Task<SummaryResult> ToListAsync(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        CancellationToken cancellationToken) =>
        ToListAsync(summary, joinSources, false, cancellationToken);

    /// <summary>Applies a summary carrying dynamic joins asynchronously and returns the grouped page.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    public async Task<SummaryResult> ToListAsync(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            GuardQueryString(getQueryString, trace);

            FilterSanitizer.SanitizedJoinPlan<Summary> plan = SanitizeJoined(summary, joinSources, trace);

            CallerNames? names = CallerNames.For(plan.Clause, plan.JoinedEntities.Select(joined => joined.TypePolicy).Append(plan.RootPolicy).ToArray());

            plan = names?.Stand(plan, names.Stand(plan.Clause)) ?? plan;

            return await CallerNames.RunAsync(names, trace, async () =>
            {
                using (PolicyScope.Enter(_context, LastTrace))
                {
                    if (plan.JoinedEntities.Count == 0)
                    {
                        SummaryResult plainResult = await Guarded().ToListAsync(plan.Clause, getQueryString, cancellationToken);
                        int plainFloor = GroupFloor.For(plan.Clause, typeof(T), TypePolicy, _options);
                        ResultTransformer.Suppress(plainResult, plainFloor, _options.DryRun || _context.DryRun, trace);
                        ResultTransformer.Summary(plainResult, plan.Clause, typeof(T), TypePolicy, _context, _options, trace);
                        ResultTransformer.Rename(plainResult.Data, TypePolicy, trace, plainFloor > 1 ? GroupFloor.SizeAlias : null);
                        plainResult.Policy = _options.TraceInResult ? trace : null;
                        return plainResult;
                    }

                    IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                    SummaryResult result = await JoinQueryEngine.ToListSummaryAsync(
                        Guarded(), plan.Clause, joinSources, getQueryString, cancellationToken, overrides);

                    ResultTransformer.SuppressJoined(result, plan.Floors, _options.DryRun || _context.DryRun, trace);
                    ResultTransformer.SummaryJoined(result, plan.Clause, typeof(T), plan, _context, _options, trace);
                    ResultTransformer.RenameJoinedSummary(
                        result.Data, plan, trace, plan.Floors.SelectMany(floor => floor.Columns).ToList());

                    result.Policy = _options.TraceInResult ? trace : null;
                    return result;
                }
            }, result => result.Data);
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter carrying dynamic joins and returns the guarded root query without executing it.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    public PolicyQueryable<T> Filter(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            PolicyTrace trace = NewTrace();
            FilterSanitizer.SanitizedJoinPlan<Filter> plan = SanitizeJoined(
                filter, joinSources, trace, isTypedRootProjection: true);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                return Chain(
                    JoinQueryEngine.FilterTyped(Guarded(), plan.Clause, joinSources, overrides),
                    ordered: filter.Orders is { Count: > 0 },
                    projected: plan.Clause.Selects is not null);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a filter carrying dynamic joins and returns a dynamic query without executing it.</summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    public IQueryable FilterDynamic(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources) =>
        FilterDynamic(filter, joinSources, nameof(FilterDynamic), nameof(ToListDynamic));

    /// <summary>
    /// Applies a filter carrying dynamic joins and returns a dynamic query without executing it, refusing it in the
    /// name of the method the caller wrote.
    /// </summary>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="method">The method the caller wrote, named by a refusal.</param>
    /// <param name="instead">The method a refusal names in its place.</param>
    /// <remarks>
    /// A joined query ends its <c>SelectDynamic</c> here, and a refusal naming <c>FilterDynamic</c> would send its
    /// caller looking for a call they never made.
    /// </remarks>
    internal IQueryable FilterDynamic(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        string method,
        string instead)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            RefuseUnmaterialized(method, instead);

            PolicyTrace trace = NewTrace();
            FilterSanitizer.SanitizedJoinPlan<Filter> plan = SanitizeJoined(
                filter, joinSources, trace, isTypedRootProjection: false);

            RefuseUnmaterializedJoined(plan.JoinedEntities, method, instead);

            using (PolicyScope.Enter(_context, LastTrace))
            {
                IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                return JoinQueryEngine.FilterDynamic(Guarded(), plan.Clause, joinSources, overrides);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>Applies a summary carrying dynamic joins and returns the grouped query without executing it.</summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    public IQueryable Summary(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources) =>
        Summary(summary, joinSources, nameof(Summary), "ToList(Summary, joinSources)");

    /// <summary>
    /// Applies a summary carrying dynamic joins and returns the grouped query without executing it, refusing it in
    /// the name of the method the caller wrote.
    /// </summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="method">The method the caller wrote, named by a refusal.</param>
    /// <param name="instead">The method a refusal names in its place.</param>
    internal IQueryable Summary(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        string method,
        string instead) =>
        SummaryJoined(summary, joinSources, method, instead, paged: true);

    /// <summary>
    /// Groups across dynamic joins and returns the grouped query without executing it.
    /// </summary>
    /// <param name="summary">A summary carrying the grouping, the joins and the conditions, and no page.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <remarks>
    /// A joined query's <c>Group</c>, which takes no page for the reason <see cref="Group(GroupBy)"/> takes none.
    /// </remarks>
    internal IQueryable Group(Summary summary, IReadOnlyDictionary<string, IQueryable> joinSources) =>
        SummaryJoined(summary, joinSources, nameof(Group), "ToList(Summary)", paged: false);

    /// <summary>
    /// Sanitizes a summary carrying dynamic joins and returns the grouped query without executing it.
    /// </summary>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinSources">Allowed joinable query sources keyed by target name.</param>
    /// <param name="method">The method the caller wrote, named by a refusal.</param>
    /// <param name="instead">The method a refusal names in its place.</param>
    /// <param name="paged">False for a grouping, which takes no page, not even the default one.</param>
    private IQueryable SummaryJoined(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        string method,
        string instead,
        bool paged)
    {
        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        try
        {
            RefuseUnmaterialized(method, instead);

            PolicyTrace trace = NewTrace();
            FilterSanitizer.SanitizedJoinPlan<Summary> plan = SanitizeJoined(summary, joinSources, trace);

            RefuseUnmaterializedJoined(plan.JoinedEntities, method, instead);

            // The sanitizer fills a page in from DwCaps.DefaultPageSize for a summary that sent none. A grouping
            // has none to send, so what came back would be the first groups in no particular order, with nothing
            // its caller could pass to reach the rest.
            if (!paged)
            {
                plan.Clause.Page = null;
            }

            using (PolicyScope.Enter(_context, LastTrace))
            {
                IReadOnlyDictionary<int, IQueryable>? overrides = PrepareJoinedSources(plan.JoinedEntities);
                return WithoutGroupSize(
                    JoinQueryEngine.SummaryQuery(Guarded(), plan.Clause, joinSources, overrides),
                    plan.Clause);
            }
        }
        catch (PolicyException refusal) when (Refused(refusal))
        {
            throw;
        }
    }

    /// <summary>
    /// Projects the group floor's own count back out of a composable result.
    /// </summary>
    /// <param name="grouped">The grouped query, as the summary pipeline built it.</param>
    /// <param name="sanitized">The summary that ran, carrying the caller's keys and aliases.</param>
    /// <returns>The query projected onto what the caller actually asked for.</returns>
    /// <remarks>
    /// The terminal methods drop the column while they transform the materialized rows. A composable
    /// call has no such pass, so without this the caller receives a column the library added for
    /// itself — one they could order by, page on, or hand to a client as data.
    /// <para>
    /// Group keys are named by their path with the dots removed, which is what the grouping
    /// projection emits, and the aggregates by their aliases.
    /// </para>
    /// </remarks>
    private static IQueryable WithoutGroupSize(IQueryable grouped, Summary sanitized)
    {
        if (sanitized.GroupBy is not { } groupBy || !groupBy.AggregateBy.Any(IsGroupSize))
        {
            return grouped;
        }

        IEnumerable<string> columns = groupBy.Fields
            .Select(field => field.Replace(".", string.Empty))
            .Concat(groupBy.AggregateBy
                .Where(aggregate => !IsGroupSize(aggregate))
                .Select(aggregate => aggregate.Alias!));

        return grouped.Project($"new ({string.Join(", ", columns.Select(column => $"{column} as {column}"))})");

        static bool IsGroupSize(AggregateBy aggregate) =>
            aggregate is GroupFloor.SizeColumn
            || string.Equals(aggregate.Alias, GroupFloor.SizeAlias, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------------ internals

    /// <summary>
    /// Detaches the query from change tracking.
    /// </summary>
    /// <remarks>
    /// Not an optimization. Masking transforms values after materialization, and a tracked entity
    /// carrying a masked value would be written back to the database on the next
    /// <c>SaveChanges</c> — silently replacing real data with the mask. Applied here, at the single
    /// point every guarded query passes through, so no individual method can forget it.
    /// <para>
    /// Harmless on a non-EF source: the EF extension returns the query unchanged when the provider
    /// is not one of its own. A provider that wraps EF Core's, as LinqKit's <c>AsExpandable</c> and
    /// DelegateDecompiler's <c>Decompile</c> do, is not one of its own either, and passes the query on to
    /// EF Core with tracking still on: the tracked entities' navigations were then filled in on the rows,
    /// and a masked value became a pending change. On such a query the call goes into the query itself,
    /// where EF Core reads it.
    /// </para>
    /// </remarks>
    private IQueryable<T> Guarded()
    {
        IQueryable<T> untracked = _source.AsNoTracking();

        if (!ReferenceEquals(untracked, _source) || QueryRoot.Model(_source.Expression) is null)
        {
            return untracked;
        }

        return _source.Provider.CreateQuery<T>(
            Expression.Call(null, AsNoTrackingMethod.MakeGenericMethod(typeof(T)), _source.Expression));
    }

    private static readonly MethodInfo AsNoTrackingMethod = typeof(EntityFrameworkQueryableExtensions)
        .GetMethods()
        .Single(method => method.Name == nameof(EntityFrameworkQueryableExtensions.AsNoTracking)
                          && method.GetParameters().Length == 1);

    private static readonly MethodInfo ExtensionWhereGroupMethod = typeof(DynamicWhere.ex.Source.Extension)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method => method.Name == nameof(DynamicWhere.ex.Source.Extension.Where)
                          && method.IsGenericMethodDefinition
                          && method.GetParameters().Length == 2
                          && method.GetParameters()[1].ParameterType == typeof(ConditionGroup));

    private static IQueryable UntrackUntyped(IQueryable source, Type elementType)
    {
        MethodInfo closed = AsNoTrackingMethod.MakeGenericMethod(elementType);
        IQueryable untracked = (IQueryable)closed.Invoke(null, new object[] { source })!;

        if (!ReferenceEquals(untracked, source) || QueryRoot.Model(source.Expression) is null)
        {
            return untracked;
        }

        return source.Provider.CreateQuery(
            Expression.Call(null, closed, source.Expression));
    }

    private static IQueryable ApplyForcedWhereUntyped(IQueryable source, Type elementType, ConditionGroup forced)
    {
        MethodInfo closed = ExtensionWhereGroupMethod.MakeGenericMethod(elementType);
        return (IQueryable)closed.Invoke(null, new object[] { source, forced })!;
    }

    private static IReadOnlyDictionary<int, IQueryable>? PrepareJoinedSources(
        IReadOnlyList<FilterSanitizer.SanitizedJoinedEntity> joinedEntities)
    {
        if (joinedEntities.Count == 0)
        {
            return null;
        }

        Dictionary<int, IQueryable> overrides = new(joinedEntities.Count);

        foreach (FilterSanitizer.SanitizedJoinedEntity entry in joinedEntities)
        {
            if (entry.Source is null)
            {
                continue;
            }

            IQueryable prepared = UntrackUntyped(entry.Source, entry.TargetType);

            if (entry.ForcedInnerGroup is not null)
            {
                prepared = ApplyForcedWhereUntyped(prepared, entry.TargetType, entry.ForcedInnerGroup);
            }

            overrides[entry.Index] = prepared;
        }

        return overrides;
    }

    private void RefuseUnmaterializedJoined(
        IReadOnlyList<FilterSanitizer.SanitizedJoinedEntity> joinedEntities,
        string method,
        string instead)
    {
        foreach (FilterSanitizer.SanitizedJoinedEntity joined in joinedEntities)
        {
            bool unnamed = _resolver.ReadsAttributes && Masking.GraphWalker.HoldsTransform(joined.TargetType);

            if (joined.TypePolicy.Transforms.Count == 0 && !unnamed)
            {
                continue;
            }

            string named = joined.TypePolicy.Transforms.Count == 0
                ? "*"
                : string.Join(", ", joined.TypePolicy.Transforms.Keys.Select(k => $"{joined.Alias}.{k}"));

            throw new PolicyException(
                PolicyErrorCode.TransformRequiresMaterialization,
                _options.Tier == DwTier.Strict && !_options.DryRun && !_context.DryRun
                    ? "*"
                    : named,
                PolicyFeature.Select,
                _options.Tier)
            {
                AuditPath = named,
                SourceOrigin =
                    $"{method} returns a query for the caller to run, and a transformed value only " +
                    $"exists once the library has materialized it. Use {instead}, or " +
                    "AsUnguardedQueryable() to leave the guarded path deliberately."
            };
        }
    }

    private FilterSanitizer.SanitizedJoinPlan<Filter> SanitizeJoined(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        PolicyTrace trace,
        bool isTypedRootProjection)
    {
        LastTrace = trace;

        return FilterSanitizer.SanitizeWithJoins<T>(
            filter,
            joinSources,
            _resolver,
            _context,
            _options,
            trace,
            isTypedRootProjection: isTypedRootProjection,
            applyDefaultOrder: TakesDefaultOrder,
            rootRows: RowShape.Of(_source),
            tiebreak: TakesTiebreak,
            rootQuery: _source);
    }

    private FilterSanitizer.SanitizedJoinPlan<Summary> SanitizeJoined(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        PolicyTrace trace)
    {
        LastTrace = trace;

        return FilterSanitizer.SanitizeWithJoins<T>(
            summary,
            joinSources,
            _resolver,
            _context,
            _options,
            trace,
            rootRows: RowShape.Of(_source),
            rootQuery: _source);
    }

    /// <summary>
    /// Returns the query as a plain <see cref="IQueryable{T}"/>, outside the guard.
    /// </summary>
    /// <remarks>
    /// The deliberate way out, for a caller who needs EF composition the handle does not mirror —
    /// an <c>Include</c>, a join, a projection into their own type. What comes back is gated and
    /// scoped exactly as the handle left it, and is <em>not</em> transformed: the rows go from EF to
    /// the caller without passing through here again.
    /// <para>
    /// Named rather than implicit so that it is greppable, which is the whole reason the composable
    /// methods return a handle instead of an <see cref="IQueryable{T}"/>. A reviewer can find every
    /// place masking was stepped around by searching for this one word.
    /// </para>
    /// </remarks>
    public IQueryable<T> AsUnguardedQueryable() => _source;

    /// <summary>Wraps a composed query back into a handle, carrying the trace so far.</summary>
    /// <param name="composed">The composed query.</param>
    /// <param name="ordered">True when the composing call sent orders.</param>
    /// <param name="projected">True when the composing call projected the rows.</param>
    private PolicyQueryable<T> Chain(IQueryable<T> composed, bool ordered = false, bool projected = false) =>
        new(composed, _context, _resolver, _options, LastTrace, _ordered || ordered, _projected || projected);

    /// <summary>
    /// True when a query over this handle takes the type's default order: the caller composed no
    /// <c>Order</c> and no projection, nothing ordered the source, and no projection in the source hides
    /// a field the default names.
    /// </summary>
    private bool TakesDefaultOrder =>
        !_ordered && !_projected && DefaultOrder.Applies(_source.Expression, typeof(T));

    /// <summary>
    /// True when the type's default ends a caller's orders on this handle: the type or the posture asks for
    /// it, the caller composed no projection, and no projection in the source hides a field the default names.
    /// </summary>
    /// <remarks>
    /// An order already on the query does not matter here, as it does for <see cref="TakesDefaultOrder"/>:
    /// the caller's orders replace it, and the tiebreak follows them. The request is read first, so a type
    /// that never asks for a tiebreak never has its source walked for one.
    /// </remarks>
    private bool TakesTiebreak =>
        DefaultOrder.Tiebreaks(typeof(T), _options)
        && !_projected
        && !DefaultOrder.HidesDefault(_source.Expression, typeof(T));

    /// <summary>
    /// Refuses a method that hands back a query the caller materializes, when this type's values
    /// are transformed on the way out.
    /// </summary>
    /// <remarks>
    /// Transformation happens on materialized objects. A query the caller runs themselves is one the
    /// library never sees, so a mask on it would simply not happen — quietly, and one method call
    /// away from the terminal method that does mask. The generic composable methods avoid this by
    /// returning a handle; these four cannot, because what they return is no longer a sequence of
    /// <typeparamref name="T"/>.
    /// </remarks>
    private void RefuseUnmaterialized(string method, string instead)
    {
        // The paths the policy names, and what a row can hold off them. A member only a subtype
        // declares, or one five segments down, is on no path, and the outbound walk transforms it
        // from its own attributes: a type whose only transforms sit there is transformed on the way
        // out all the same, and reading the named paths alone handed its query over, rows as stored.
        bool unnamed = _resolver.ReadsAttributes && Masking.GraphWalker.HoldsTransform(typeof(T));

        if (TypePolicy.Transforms.Count == 0 && !unnamed)
        {
            return;
        }

        // The columns the policy names, or the clause where it names none of what is transformed.
        string named = TypePolicy.Transforms.Count == 0 ? "*" : string.Join(", ", TypePolicy.Transforms.Keys);

        // Under the strict tier the refusal names the clause. The list is every transformed column
        // on the type, handed to a caller who named none of them.
        throw new PolicyException(
            PolicyErrorCode.TransformRequiresMaterialization,
            _options.Tier == DwTier.Strict && !_options.DryRun && !_context.DryRun
                ? "*"
                : named,
            PolicyFeature.Select,
            _options.Tier)
        {
            AuditPath = named,
            SourceOrigin =
                $"{method} returns a query for the caller to run, and a transformed value only " +
                $"exists once the library has materialized it. Use {instead}, or " +
                "AsUnguardedQueryable() to leave the guarded path deliberately."
        };
    }

    /// <summary>
    /// Refuses, in the strict tier, a request to return the generated SQL.
    /// </summary>
    /// <remarks>
    /// Design section 7.5. The query text names the columns of denied fields and spells out every
    /// injected predicate, so handing it back discloses both the schema and the shape of the scope
    /// confining the caller. Injection made this sharper rather than milder: before it there was no
    /// tenant predicate in the text to read.
    /// <para>
    /// The convenience tier still returns it, documented. Its caller is the project's own front end,
    /// for which the query text is a debugging aid rather than a disclosure.
    /// </para>
    /// <para>
    /// Checked before the sanitizer runs, so a refused request does no work, and recorded either
    /// way. Dry run overrides it as it overrides every other refusal: an operator running a canary
    /// needs to know the request would have been refused.
    /// </para>
    /// </remarks>
    /// <param name="getQueryString">What the caller asked for.</param>
    /// <param name="trace">The record for this query.</param>
    /// <exception cref="PolicyException">Thrown in the strict tier when the SQL was asked for.</exception>
    private void GuardQueryString(bool getQueryString, PolicyTrace trace)
    {
        if (!getQueryString || _options.Tier != DwTier.Strict)
        {
            return;
        }

        const string origin =
            "the generated SQL names the columns of denied fields and every injected predicate";

        trace.Add(new PolicyDecision(
            PolicyFragment.Wildcard, PolicyFeature.None, PolicyAction.Denied, origin));

        LastTrace = trace;

        if (_options.DryRun || _context.DryRun)
        {
            return;
        }

        throw new PolicyException(
            PolicyErrorCode.QueryStringDenied, PolicyFragment.Wildcard, PolicyFeature.None,
            _options.Tier)
        {
            SourceOrigin = origin
        };
    }

    /// <summary>
    /// The detached query with any forced predicate already applied.
    /// </summary>
    /// <remarks>
    /// The composable methods each return an <see cref="IQueryable{T}"/> that the caller goes on to
    /// materialize, so a scope applied only to the terminal methods is bypassed by composing rather
    /// than terminating. The sanitizer has already put the forced predicate into the clause's
    /// condition group -- including for a clause that carried none, which is exactly the caller a
    /// scope exists for -- so applying that group here covers every one of them.
    /// <para>
    /// When nothing is forced the group is whatever the caller sent, and for the clauses that carry
    /// no conditions at all it is null, so this is the query unchanged.
    /// </para>
    /// </remarks>
    private IQueryable<T> Scoped(Filter sanitized) => Scoped(sanitized.ConditionGroup);

    /// <summary>The detached query filtered by a condition group, or unfiltered when it is null.</summary>
    private IQueryable<T> Scoped(ConditionGroup? group) =>
        group is null ? Guarded() : Guarded().Where(group);

    /// <summary>Sanitizes a whole filter and records the outcome.</summary>
    private Filter Sanitize(Filter filter, PolicyTrace trace)
    {
        // Before the sanitizing, not after it, so a refusal leaves the trace readable. A strict
        // refusal names no field on purpose, and the trace is the only place that says which field
        // it was and why — which is no use to anyone if a throw skips the assignment.
        LastTrace = trace;

        // A source the caller ordered before guarding it keeps that order: a default would replace it.
        Filter sanitized = FilterSanitizer.Sanitize<T>(
            filter, _resolver, _context, _options, trace,
            applyDefaultOrder: TakesDefaultOrder,
            rows: RowShape.Of(_source),
            tiebreak: TakesTiebreak);

        return sanitized;
    }

    /// <summary>Sanitizes a summary and records the outcome.</summary>
    private Summary Sanitize(Summary summary, PolicyTrace trace)
    {
        LastTrace = trace;

        Summary sanitized = FilterSanitizer.Sanitize<T>(
            summary, _resolver, _context, _options, trace, rows: RowShape.Of(_source));

        return sanitized;
    }

    /// <summary>
    /// Sanitizes a filter standing in for one composed clause.
    /// </summary>
    /// <remarks>
    /// Projection synthesis is suppressed. The caller supplied one clause, not a whole filter, so
    /// there is no projection to complete — and synthesizing one anyway would let a
    /// <c>Where</c> call fail with "every projection field denied" on a type whose fields are all
    /// refused for select.
    /// </remarks>
    private Filter SanitizeClause(Filter clause, bool applyDefaultOrder = false, bool tiebreak = false)
    {
        PolicyTrace trace = NewTrace();

        LastTrace = trace;

        Filter sanitized = FilterSanitizer.Sanitize<T>(
            clause, _resolver, _context, _options, trace, synthesizeProjection: false, applyDefaultOrder,
            rows: RowShape.Of(_source), tiebreak: tiebreak);

        return sanitized;
    }

    /// <summary>
    /// Writes a refusal to the caller's audit buffer when the posture audits refusals, and lets it go on
    /// its way.
    /// </summary>
    /// <returns>
    /// Always false, so the exception filter that calls it never catches anything: the refusal leaves
    /// with its own stack, and a nested call that sees it again does not record it twice.
    /// </returns>
    private bool Refused(PolicyException refusal)
    {
        RefusalAudit.Record(_context, _options, typeof(T), refusal);

        return false;
    }

    /// <summary>
    /// Starts a record for one query.
    /// </summary>
    /// <remarks>
    /// Dry run is the union of the two switches. The global one turns enforcement off everywhere;
    /// the per-context one turns it off for a single caller, which is what lets one canary subject
    /// run unenforced while everyone else stays enforced.
    /// </remarks>
    private PolicyTrace NewTrace()
    {
        PolicyTrace trace = new(_options.Tier, _options.DryRun || _context.DryRun);

        // A chained handle starts from what the previous links decided, so the trace on the terminal
        // result describes the whole chain rather than only its last step.
        if (_carried is not null)
        {
            foreach (PolicyDecision decision in _carried.Decisions)
            {
                trace.Add(decision);
            }
        }

        return trace;
    }
}
