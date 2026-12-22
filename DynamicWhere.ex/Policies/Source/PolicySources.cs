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

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// A dictionary of named query sources with a caller attached, so a single endpoint can execute
/// <see cref="Filter"/>, <see cref="Summary"/>, and <see cref="Segment"/> requests driven by
/// <c>From</c> under the resolved entity's policy and the deployment's configuration.
/// </summary>
/// <remarks>
/// Returned by <see cref="PolicyExtensions.ApplyPolicy(IReadOnlyDictionary{string, IQueryable}, DwPolicyContext)"/>.
/// Each call resolves <c>From</c> against the supplied sources: a key written exactly as the name, or else
/// the one key equal to it ignoring case and surrounding spaces. It then checks
/// <see cref="DwPolicyOptions.RequireCatalogForFrom"/> and <c>[DwEntity(RefuseFrom = true)]</c>,
/// and delegates to <see cref="PolicyQueryable{T}"/> for full enforcement (forced predicates, masks,
/// transforms, caps, group floor, default order, joins, audit, and refusal audit).
/// <para>
/// Nothing here returns a source by name as a plain query. <see cref="From{T}(string?)"/> answers with a
/// guarded handle, and <see cref="PolicyQueryable{T}.AsUnguardedQueryable"/> on it is the one way out.
/// </para>
/// <para>
/// Under <see cref="DwTier.Strict"/>, an unknown source, a source of another type than the one asked for,
/// a source outside the entity catalogue when <c>RequireCatalogForFrom</c> is enabled, a source marked
/// <c>RefuseFrom = true</c>, and a listed source no request can be run on (its rows are not objects of a
/// class, or it is no typed query of them) are all refused identically with
/// <see cref="PolicyErrorCode.FromSourceDenied"/>, field path <c>"*"</c> and no <c>SourceOrigin</c>, so
/// callers cannot enumerate available tables. A dry run hides nothing: it records the catalogue and
/// <c>RefuseFrom</c> decisions and runs the query, and answers a name that matches no source, or a source
/// that cannot be read, with the plain error.
/// </para>
/// <para>
/// With <c>RequireCatalogForFrom</c> enabled, the joins of a request run through this handle resolve their
/// targets among the exposed sources only, so a source closed as a root is not left open as a join target.
/// The exposed sources are worked out from the host's dictionary for each joined request, so a key the host
/// removes is gone from the next request's joins as it is gone as a root.
/// </para>
/// <para>
/// A source is governed by the policy of its own element type, exactly as a typed
/// <c>ApplyPolicy&lt;T&gt;</c> is. A source the host typed as a base class, by <c>Cast&lt;BaseRow&gt;()</c> or as
/// an <c>IQueryable&lt;BaseRow&gt;</c>, is read under the base type's policy even where its rows are of a
/// derived type: the derived type's <c>RefuseFrom</c>, <c>RequirePolicy</c>, forced predicates and field
/// policies do not apply to it. List a source by the type whose policy it must obey.
/// </para>
/// </remarks>
public sealed class PolicySources
{
    private readonly IReadOnlyDictionary<string, IQueryable> _sources;
    private readonly DwPolicyContext _context;
    private readonly PolicyResolver _resolver;
    private readonly DwPolicyOptions _options;

    private Action<PolicyException, Type>? _audit;

    internal PolicySources(
        IReadOnlyDictionary<string, IQueryable> sources,
        DwPolicyContext context,
        PolicyResolver resolver,
        DwPolicyOptions options)
    {
        _sources = sources;
        _context = context;
        _resolver = resolver;
        _options = options;
    }

    /// <summary>
    /// What the policy did to the most recent call on this handle.
    /// </summary>
    /// <remarks>
    /// Always set, whatever the tier, and it holds the reason for a refused source where the refusal itself
    /// withholds it.
    /// </remarks>
    public PolicyTrace? LastTrace { get; private set; }

    /// <summary>
    /// Resolves and gates a <c>From</c> source name, and returns the source as a guarded handle.
    /// </summary>
    /// <typeparam name="T">The row type of the source, which must be the source's own element type.</typeparam>
    /// <param name="from">
    /// Optional source name. When null or whitespace, follows <c>RequireFrom</c>, <c>DefaultFrom</c>,
    /// or single-source fallback.
    /// </param>
    /// <returns>
    /// A <see cref="PolicyQueryable{T}"/> over the source, for composing <c>Where</c>, <c>Order</c>,
    /// <c>Select</c>, <c>Page</c> or <c>Join</c> under the policy of <typeparamref name="T"/>. The record of
    /// the gate travels with it.
    /// </returns>
    /// <exception cref="LogicException">
    /// Thrown with <c>FromMustHasValidSource</c> when no name can be resolved or the name is longer than 256
    /// characters; with <c>FromSource[name]NotFound</c> when no source answers to the name, or the one that
    /// does holds rows of another type than <typeparamref name="T"/>, outside the strict tier or in a dry
    /// run; with <c>FromSource[name]ElementTypeMustBeReferenceType</c> when the source is not a typed query
    /// of a class, outside the strict tier or in a dry run.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown with <c>FromSourceDenied</c> when the source is refused: marked <c>RefuseFrom</c>, outside
    /// the catalogue under <c>RequireCatalogForFrom</c>, or, under the strict tier, unknown, of another type
    /// or not a typed query of a class.
    /// </exception>
    public PolicyQueryable<T> From<T>(string? from = null) where T : class =>
        Open((IQueryable<T>)ResolveAndGate(from, PolicyFeature.None, typeof(T)).Query);

    /// <summary>A guarded handle over a resolved source, starting from what the gate recorded.</summary>
    internal PolicyQueryable<T> Open<T>(IQueryable<T> source) where T : class =>
        new(source, _context, _resolver, _options, LastTrace);

    /// <summary>Takes back the record of a call the typed handle made for this one.</summary>
    internal void Ran(PolicyTrace? trace) => LastTrace = trace ?? LastTrace;

    /// <summary>Resolves, gates, and checks <c>From</c> under the configured posture.</summary>
    private (IQueryable Query, SourceRunner Runner, PolicyTrace Trace) ResolveAndGate(
        string? from, PolicyFeature feature, Type? expected = null)
    {
        bool dryRun = _options.DryRun || _context.DryRun;

        PolicyTrace trace = new(_options.Tier, dryRun);
        LastTrace = trace;

        (_, IQueryable query, SourceRunner runner) = FromRefusal.Gate(
            _sources,
            from,
            static source => source.ElementType,
            static source => FromQueryEngine.RunnerOf(source),
            expected,
            _options,
            dryRun,
            feature,
            trace,
            _audit ??= Audit);

        return (query, runner, trace);
    }

    /// <summary>Records a refused source on the caller's audit buffer, when the posture audits refusals.</summary>
    private void Audit(PolicyException refusal, Type entityType) =>
        RefusalAudit.Record(_context, _options, entityType, refusal);

    /// <summary>The sources the joins of a request may name: all of them, or the exposed ones under <c>RequireCatalogForFrom</c>.</summary>
    /// <remarks>
    /// Worked out for each joined request and kept by none. The root is resolved from the host's dictionary
    /// on every call, so a key the host has taken out since is refused as a root at once; a view kept from
    /// an earlier request would go on reading it through a join.
    /// </remarks>
    private IReadOnlyDictionary<string, IQueryable> JoinSources(List<JoinBy>? joins, PolicyTrace trace) =>
        FromRefusal.JoinSources(
            _sources, joins, _options, _options.DryRun || _context.DryRun, trace, static source => source.ElementType);

    // ------------------------------------------------------------------ Filter

    /// <summary>Builds a guarded dynamic query for the table named by <see cref="Filter.From"/>.</summary>
    /// <param name="filter">The caller's filter. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <returns>The guarded, unmaterialized query of dynamic rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the filter is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the filter is refused.</exception>
    public IQueryable FilterDynamic(Filter filter)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, runner, trace) = ResolveAndGate(filter.From, PolicyFeature.None);
        return runner.FilterDynamic(query, filter, JoinSources(filter.Joins, trace), this);
    }

    /// <summary>Executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    /// <param name="filter">The caller's filter. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The matching page as dynamic rows, transformed as the policy asks.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the filter is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the filter is refused.</exception>
    public FilterResult<dynamic> ToListDynamic(Filter filter, bool getQueryString = false)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, runner, trace) = ResolveAndGate(filter.From, PolicyFeature.None);
        return runner.ToListDynamic(query, filter, JoinSources(filter.Joins, trace), getQueryString, this);
    }

    /// <summary>Asynchronously executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    /// <param name="filter">The caller's filter. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>A task for the matching page as dynamic rows. Every refusal arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the filter is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the filter is refused.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, bool getQueryString = false) =>
        ToListAsyncDynamic(filter, getQueryString, CancellationToken.None);

    /// <summary>Asynchronously executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    /// <param name="filter">The caller's filter. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for the matching page as dynamic rows. Every refusal arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the filter is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the filter is refused.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken) =>
        ToListAsyncDynamic(filter, getQueryString: false, cancellationToken);

    /// <summary>Asynchronously executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    /// <param name="filter">The caller's filter. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for the matching page as dynamic rows. Every refusal arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the filter is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the filter is refused.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, runner, trace) = ResolveAndGate(filter.From, PolicyFeature.None);
        return await runner
            .ToListAsyncDynamic(query, filter, JoinSources(filter.Joins, trace), getQueryString, cancellationToken, this)
            .ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ Summary

    /// <summary>Builds a guarded summary query for the table named by <see cref="Summary.From"/>.</summary>
    /// <param name="summary">The caller's summary. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <returns>The guarded, unmaterialized query of grouped rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the summary is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the summary is refused.</exception>
    public IQueryable Summary(Summary summary)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, runner, trace) = ResolveAndGate(summary.From, PolicyFeature.None);
        return runner.Summary(query, summary, JoinSources(summary.Joins, trace), this);
    }

    /// <summary>Executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    /// <param name="summary">The caller's summary. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The matching page of grouped rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the summary is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the summary is refused.</exception>
    public SummaryResult ToList(Summary summary, bool getQueryString = false)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, runner, trace) = ResolveAndGate(summary.From, PolicyFeature.None);
        return runner.ToList(query, summary, JoinSources(summary.Joins, trace), getQueryString, this);
    }

    /// <summary>Asynchronously executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    /// <param name="summary">The caller's summary. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>A task for the matching page of grouped rows. Every refusal arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the summary is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the summary is refused.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString = false) =>
        ToListAsync(summary, getQueryString, CancellationToken.None);

    /// <summary>Asynchronously executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    /// <param name="summary">The caller's summary. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for the matching page of grouped rows. Every refusal arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the summary is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the summary is refused.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, CancellationToken cancellationToken) =>
        ToListAsync(summary, getQueryString: false, cancellationToken);

    /// <summary>Asynchronously executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    /// <param name="summary">The caller's summary. Never modified. Its joins resolve their targets from the same sources.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for the matching page of grouped rows. Every refusal arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the summary is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the summary is refused.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SummaryResult> ToListAsync(
        Summary summary, bool getQueryString, CancellationToken cancellationToken)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, runner, trace) = ResolveAndGate(summary.From, PolicyFeature.None);
        return await runner
            .ToListAsync(query, summary, JoinSources(summary.Joins, trace), getQueryString, cancellationToken, this)
            .ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ Segment

    /// <summary>Asynchronously executes a guarded segment against the table named by <see cref="Segment.From"/>.</summary>
    /// <param name="segment">The caller's segment. Never modified.</param>
    /// <returns>
    /// A task for the matching page. The rows are whole entities of the source's type, as the typed segment
    /// returns them, so a member outside <c>Selects</c> holds its default. Every refusal arrives in the task.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="segment"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the segment is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the segment is refused.</exception>
    public Task<SegmentResult<dynamic>> ToListAsync(Segment segment) =>
        ToListAsync(segment, CancellationToken.None);

    /// <summary>Asynchronously executes a guarded segment against the table named by <see cref="Segment.From"/>.</summary>
    /// <param name="segment">The caller's segment. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>
    /// A task for the matching page. The rows are whole entities of the source's type, as the typed segment
    /// returns them, so a member outside <c>Selects</c> holds its default. Every refusal arrives in the task.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="segment"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or the segment is malformed.</exception>
    /// <exception cref="PolicyException">Thrown when the source or part of the segment is refused.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SegmentResult<dynamic>> ToListAsync(Segment segment, CancellationToken cancellationToken)
    {
        if (segment is null) throw new ArgumentNullException(nameof(segment));

        var (query, runner, _) = ResolveAndGate(segment.From, PolicyFeature.Segment);
        return await runner.ToListAsync(query, segment, cancellationToken, this).ConfigureAwait(false);
    }
}
