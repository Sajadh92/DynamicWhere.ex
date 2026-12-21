using System.Collections.Concurrent;
using System.Reflection;
using DynamicWhere.ex.Classes.Complex;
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
/// Each call resolves <c>From</c> case-insensitively against the supplied sources, checks
/// <see cref="DwPolicyOptions.RequireCatalogForFrom"/> and <c>[DwEntity(RefuseFrom = true)]</c>,
/// and delegates to <see cref="PolicyQueryable{T}"/> for full enforcement (forced predicates, masks,
/// transforms, caps, group floor, default order, joins, audit, and refusal audit).
/// <para>
/// Under <see cref="DwTier.Strict"/>, an unknown source, a source outside the entity catalogue when
/// <c>RequireCatalogForFrom</c> is enabled, and a source marked <c>RefuseFrom = true</c> are all
/// refused identically with <see cref="PolicyErrorCode.FromSourceDenied"/> and field path <c>"*"</c>
/// so callers cannot enumerate available tables.
/// </para>
/// </remarks>
public sealed class PolicySources
{
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, PolicyTrace, IQueryable>> FilterDynamicDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, PolicyTrace, FilterResult<dynamic>>> ToListDynamicDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, PolicyTrace, Task<FilterResult<dynamic>>>> ToListAsyncDynamicDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, PolicyTrace, IQueryable>> SummaryDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, PolicyTrace, SummaryResult>> SummaryToListDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, PolicyTrace, Task<SummaryResult>>> SummaryToListAsyncDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<PolicySources, IQueryable, Segment, CancellationToken, PolicyTrace, Task<SegmentResult<dynamic>>>> SegmentToListAsyncDelegates = new();

    private static TDelegate Bind<TDelegate>(MethodInfo template, Type elementType) where TDelegate : Delegate =>
        (TDelegate)template.MakeGenericMethod(elementType).CreateDelegate(typeof(TDelegate));

    private static readonly MethodInfo FilterDynamicTemplate = GetTemplate(nameof(RunFilterDynamic));
    private static readonly MethodInfo ToListDynamicTemplate = GetTemplate(nameof(RunToListDynamic));
    private static readonly MethodInfo ToListAsyncDynamicTemplate = GetTemplate(nameof(RunToListAsyncDynamic));
    private static readonly MethodInfo SummaryTemplate = GetTemplate(nameof(RunSummary));
    private static readonly MethodInfo SummaryToListTemplate = GetTemplate(nameof(RunSummaryToList));
    private static readonly MethodInfo SummaryToListAsyncTemplate = GetTemplate(nameof(RunSummaryToListAsync));
    private static readonly MethodInfo SegmentToListAsyncTemplate = GetTemplate(nameof(RunSegmentToListAsync));

    private readonly IReadOnlyDictionary<string, IQueryable> _sources;
    private readonly DwPolicyContext _context;
    private readonly PolicyResolver _resolver;
    private readonly DwPolicyOptions _options;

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
    public PolicyTrace? LastTrace { get; private set; }

    private static MethodInfo GetTemplate(string name) =>
        typeof(PolicySources).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException($"Missing PolicySources dispatch template '{name}'.");

    /// <summary>
    /// Resolves and gates a <c>From</c> source name independently, returning the underlying
    /// <see cref="IQueryable"/> when allowed by configuration and policies.
    /// </summary>
    /// <param name="from">
    /// Optional source name. When null or whitespace, follows <c>RequireFrom</c>, <c>DefaultFrom</c>,
    /// or single-source fallback.
    /// </param>
    public IQueryable From(string? from = null) =>
        ResolveAndGate(from, PolicyFeature.None).Query;

    /// <summary>Resolves, gates, and checks <c>From</c> under the configured posture.</summary>
    private (IQueryable Query, Type ElementType, PolicyTrace Trace) ResolveAndGate(string? from, PolicyFeature feature)
    {
        bool strict = _options.Tier == DwTier.Strict;
        bool dryRun = _options.DryRun || _context.DryRun;

        PolicyTrace trace = new(_options.Tier, dryRun);
        LastTrace = trace;

        string wanted = FromQueryEngine.ResolveName(_sources, from, _options.RequireFrom, _options.DefaultFrom);

        if (!FromQueryEngine.TryFind(_sources, wanted, out IQueryable? query) || query is null)
        {
            if (strict)
            {
                PolicyException refusal = Deny(wanted, feature, "Unlisted From source", typeof(object));
                trace.Add(new PolicyDecision(wanted, feature, PolicyAction.Denied, "Unlisted From source"));
                throw refusal;
            }

            throw new LogicException(ErrorCode.FromSourceNotFound(wanted));
        }

        Type elementType = query.ElementType;

        if (elementType.IsValueType)
        {
            throw new LogicException(ErrorCode.FromSourceMustBeClassType(wanted));
        }

        if (_options.RequireCatalogForFrom && _options.Entities.Resolve(wanted) != elementType)
        {
            trace.Add(new PolicyDecision(wanted, feature, PolicyAction.Denied, FromRefusal.CatalogOrigin));

            if (!dryRun)
            {
                throw Deny(wanted, feature, FromRefusal.CatalogOrigin, elementType);
            }
        }

        if (FromRefusal.Declared(elementType))
        {
            trace.Add(new PolicyDecision(wanted, feature, PolicyAction.Denied, FromRefusal.Origin));

            if (!dryRun)
            {
                throw Deny(wanted, feature, FromRefusal.Origin, elementType);
            }
        }

        // Reuse the already-resolved query directly inside an active policy scope to avoid a second dictionary lookup.
        using (PolicyScope.Enter(_context, trace))
        {
            PolicyScope.Require(elementType);
        }

        return (query, elementType, trace);
    }

    private PolicyException Deny(string wanted, PolicyFeature feature, string origin, Type auditEntityType)
    {
        bool strict = _options.Tier == DwTier.Strict;

        PolicyException refusal = new(
            PolicyErrorCode.FromSourceDenied,
            strict ? "*" : wanted,
            feature,
            _options.Tier)
        {
            SourceOrigin = origin,
            AuditPath = wanted
        };

        RefusalAudit.Record(_context, _options, auditEntityType, refusal);

        return refusal;
    }

    // ------------------------------------------------------------------ Filter

    /// <summary>Builds a guarded dynamic query for the table named by <see cref="Filter.From"/>.</summary>
    public IQueryable FilterDynamic(Filter filter)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, elementType, trace) = ResolveAndGate(filter.From, PolicyFeature.None);
        var runner = FilterDynamicDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, PolicyTrace, IQueryable>>(FilterDynamicTemplate, t));
        return runner(this, query, filter, _sources, trace);
    }

    /// <summary>Executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    public FilterResult<dynamic> ToListDynamic(Filter filter, bool getQueryString = false)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, elementType, trace) = ResolveAndGate(filter.From, PolicyFeature.None);
        var runner = ToListDynamicDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, PolicyTrace, FilterResult<dynamic>>>(ToListDynamicTemplate, t));
        return runner(this, query, filter, _sources, getQueryString, trace);
    }

    /// <summary>Asynchronously executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, bool getQueryString = false) =>
        ToListAsyncDynamic(filter, getQueryString, CancellationToken.None);

    /// <summary>Asynchronously executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken) =>
        ToListAsyncDynamic(filter, getQueryString: false, cancellationToken);

    /// <summary>Asynchronously executes a guarded dynamic filter against the table named by <see cref="Filter.From"/>.</summary>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, elementType, trace) = ResolveAndGate(filter.From, PolicyFeature.None);
        var runner = ToListAsyncDynamicDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, PolicyTrace, Task<FilterResult<dynamic>>>>(ToListAsyncDynamicTemplate, t));
        return runner(this, query, filter, _sources, getQueryString, cancellationToken, trace);
    }

    // ------------------------------------------------------------------ Summary

    /// <summary>Builds a guarded summary query for the table named by <see cref="Summary.From"/>.</summary>
    public IQueryable Summary(Summary summary)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, elementType, trace) = ResolveAndGate(summary.From, PolicyFeature.None);
        var runner = SummaryDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, PolicyTrace, IQueryable>>(SummaryTemplate, t));
        return runner(this, query, summary, _sources, trace);
    }

    /// <summary>Executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    public SummaryResult ToList(Summary summary, bool getQueryString = false)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, elementType, trace) = ResolveAndGate(summary.From, PolicyFeature.None);
        var runner = SummaryToListDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, PolicyTrace, SummaryResult>>(SummaryToListTemplate, t));
        return runner(this, query, summary, _sources, getQueryString, trace);
    }

    /// <summary>Asynchronously executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    public Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString = false) =>
        ToListAsync(summary, getQueryString, CancellationToken.None);

    /// <summary>Asynchronously executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    public Task<SummaryResult> ToListAsync(Summary summary, CancellationToken cancellationToken) =>
        ToListAsync(summary, getQueryString: false, cancellationToken);

    /// <summary>Asynchronously executes a guarded summary against the table named by <see cref="Summary.From"/>.</summary>
    public Task<SummaryResult> ToListAsync(
        Summary summary, bool getQueryString, CancellationToken cancellationToken)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, elementType, trace) = ResolveAndGate(summary.From, PolicyFeature.None);
        var runner = SummaryToListAsyncDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, PolicyTrace, Task<SummaryResult>>>(SummaryToListAsyncTemplate, t));
        return runner(this, query, summary, _sources, getQueryString, cancellationToken, trace);
    }

    // ------------------------------------------------------------------ Segment

    /// <summary>Asynchronously executes a guarded segment against the table named by <see cref="Segment.From"/>.</summary>
    public Task<SegmentResult<dynamic>> ToListAsync(Segment segment) =>
        ToListAsync(segment, CancellationToken.None);

    /// <summary>Asynchronously executes a guarded segment against the table named by <see cref="Segment.From"/>.</summary>
    public Task<SegmentResult<dynamic>> ToListAsync(Segment segment, CancellationToken cancellationToken)
    {
        if (segment is null) throw new ArgumentNullException(nameof(segment));

        var (query, elementType, trace) = ResolveAndGate(segment.From, PolicyFeature.Segment);
        var runner = SegmentToListAsyncDelegates.GetOrAdd(elementType, static t => Bind<Func<PolicySources, IQueryable, Segment, CancellationToken, PolicyTrace, Task<SegmentResult<dynamic>>>>(SegmentToListAsyncTemplate, t));
        return runner(this, query, segment, cancellationToken, trace);
    }

    // ------------------------------------------------------------------ typed runners

    private static IQueryable RunFilterDynamic<T>(
        PolicySources self,
        IQueryable query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> sources,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            return filter.Joins is { Count: > 0 }
                ? handle.FilterDynamic(filter, sources)
                : handle.FilterDynamic(filter);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }

    private static FilterResult<dynamic> RunToListDynamic<T>(
        PolicySources self,
        IQueryable query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> sources,
        bool getQueryString,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            return filter.Joins is { Count: > 0 }
                ? handle.ToListDynamic(filter, sources, getQueryString)
                : handle.ToListDynamic(filter, getQueryString);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }

    private static async Task<FilterResult<dynamic>> RunToListAsyncDynamic<T>(
        PolicySources self,
        IQueryable query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> sources,
        bool getQueryString,
        CancellationToken cancellationToken,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            return filter.Joins is { Count: > 0 }
                ? await handle.ToListAsyncDynamic(filter, sources, getQueryString, cancellationToken).ConfigureAwait(false)
                : await handle.ToListAsyncDynamic(filter, getQueryString, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }

    private static IQueryable RunSummary<T>(
        PolicySources self,
        IQueryable query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> sources,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            return summary.Joins is { Count: > 0 }
                ? handle.Summary(summary, sources)
                : handle.Summary(summary);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }

    private static SummaryResult RunSummaryToList<T>(
        PolicySources self,
        IQueryable query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> sources,
        bool getQueryString,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            return summary.Joins is { Count: > 0 }
                ? handle.ToList(summary, sources, getQueryString)
                : handle.ToList(summary, getQueryString);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }

    private static async Task<SummaryResult> RunSummaryToListAsync<T>(
        PolicySources self,
        IQueryable query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> sources,
        bool getQueryString,
        CancellationToken cancellationToken,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            return summary.Joins is { Count: > 0 }
                ? await handle.ToListAsync(summary, sources, getQueryString, cancellationToken).ConfigureAwait(false)
                : await handle.ToListAsync(summary, getQueryString, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }

    private static async Task<SegmentResult<dynamic>> RunSegmentToListAsync<T>(
        PolicySources self,
        IQueryable query,
        Segment segment,
        CancellationToken cancellationToken,
        PolicyTrace carried)
        where T : class
    {
        PolicyQueryable<T> handle = new((IQueryable<T>)query, self._context, self._resolver, self._options, carried);
        try
        {
            SegmentResult<T> result = await handle.ToListAsync(segment, cancellationToken).ConfigureAwait(false);
            return FromQueryEngine.BoxSegment(result);
        }
        finally
        {
            self.LastTrace = handle.LastTrace ?? carried;
        }
    }
}
