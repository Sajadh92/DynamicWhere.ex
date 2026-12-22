using System.Runtime.CompilerServices;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Resolves a named root source (<c>From</c>) from a dictionary of queryables and dispatches
/// <see cref="Filter"/>, <see cref="Summary"/>, and <see cref="Segment"/> requests to the existing
/// strongly-typed extension methods through one <see cref="SourceRunner"/> per row type.
/// </summary>
internal static class FromQueryEngine
{
    /// <summary>The most characters of a source name a request may send, the audit's own bound for a path.</summary>
    internal const int MaxNameLength = 256;

    /// <summary>
    /// Determines the effective <c>From</c> name: the explicit name when provided; otherwise refused if
    /// <paramref name="requireFrom"/> is true, else <paramref name="defaultFrom"/> when set, else the sole
    /// source when the dictionary has exactly one entry.
    /// </summary>
    /// <remarks>
    /// A name longer than <see cref="MaxNameLength"/> characters is refused as no name at all, before it is
    /// looked up: the errors and the trace answer with the name, and a caller chooses its length.
    /// </remarks>
    internal static string ResolveName<TValue>(
        IReadOnlyDictionary<string, TValue> sources,
        string? from,
        bool requireFrom,
        string? defaultFrom)
    {
        if (!string.IsNullOrWhiteSpace(from))
        {
            string name = from!.Trim();

            if (name.Length > MaxNameLength)
            {
                throw new LogicException(ErrorCode.InvalidFrom);
            }

            return name;
        }

        if (requireFrom)
        {
            throw new LogicException(ErrorCode.InvalidFrom);
        }

        // Already trimmed: DwPolicyOptions.DefaultFrom trims what it is given.
        if (!string.IsNullOrWhiteSpace(defaultFrom))
        {
            return defaultFrom!;
        }

        if (sources.Count == 1)
        {
            foreach (string key in sources.Keys)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    return key.Trim();
                }
            }
        }

        throw new LogicException(ErrorCode.InvalidFrom);
    }

    /// <summary>True for the row type of a source a request can be run on: a class other than <see cref="string"/> and <see cref="object"/>.</summary>
    /// <remarks>
    /// <see cref="object"/> is what a host gets from <c>Cast&lt;object&gt;()</c>. It declares no member to filter
    /// by and carries no policy, so rows read through it would leave unscoped and unmasked.
    /// <para>
    /// Null, an open generic type, a pointer and a by-reference type are no row types either. No query has
    /// rows of one, and a simulation is handed whatever <see cref="Type"/> its map holds, so each is refused
    /// here as any other unusable type is, before a typed runner is asked for it.
    /// </para>
    /// </remarks>
    internal static bool IsRowType(Type? type) =>
        type is not null
        && type.IsClass
        && type != typeof(string)
        && type != typeof(object)
        && !type.ContainsGenericParameters
        && !type.IsPointer
        && !type.IsByRef;

    /// <summary>
    /// The runner for a source's row type, or null for a source no typed query can be made of.
    /// </summary>
    /// <param name="query">The source.</param>
    /// <returns>
    /// Null when the element type is missing or is not a row type, or when the source is not an
    /// <see cref="IQueryable{T}"/> of its own element type, as a non-generic wrapper is not.
    /// </returns>
    internal static SourceRunner? RunnerOf(IQueryable query)
    {
        Type? elementType = query.ElementType;

        if (IsRowType(elementType))
        {
            SourceRunner runner = SourceRunner.For(elementType!);

            if (runner.Accepts(query))
            {
                return runner;
            }
        }

        return null;
    }

    /// <summary>The runner for a row type a simulation names, or null when it is not one.</summary>
    internal static SourceRunner? RunnerOf(Type type) => IsRowType(type) ? SourceRunner.For(type) : null;

    /// <summary>
    /// Validates and resolves a <c>From</c> source name from <paramref name="sources"/>, outside any policy.
    /// </summary>
    /// <param name="sources">The host's sources.</param>
    /// <param name="from">The name the request wrote, which may be null or blank.</param>
    /// <param name="expected">The row type a typed caller asked for, or null when the request alone names the source.</param>
    /// <remarks>
    /// Reads nothing of <c>DwPolicy.Options</c>: an unguarded call has no posture, so <c>RequireFrom</c> and
    /// <c>DefaultFrom</c> belong to the guarded handle alone. The name is the one sent, or the sole key.
    /// </remarks>
    internal static (IQueryable Query, SourceRunner Runner) Resolve(
        IReadOnlyDictionary<string, IQueryable> sources,
        string? from,
        Type? expected)
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }

        string name = ResolveName(sources, from, requireFrom: false, defaultFrom: null);
        IQueryable? query = JoinScope.ResolveSource(sources, name);

        if (query is null || (expected is not null && query.ElementType != expected))
        {
            throw new LogicException(ErrorCode.FromSourceNotFound(name));
        }

        SourceRunner runner = RunnerOf(query)
            ?? throw new LogicException(ErrorCode.FromSourceMustBeClassType(name));

        runner.Require(name);

        return (query, runner);
    }

    // ------------------------------------------------------------------ unguarded dispatch

    internal static IQueryable FilterDynamic(IReadOnlyDictionary<string, IQueryable> sources, Filter filter)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, runner) = Resolve(sources, filter.From, expected: null);
        return runner.FilterDynamic(query, filter, sources, guard: null);
    }

    internal static FilterResult<dynamic> ToListDynamic(
        IReadOnlyDictionary<string, IQueryable> sources, Filter filter, bool getQueryString)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, runner) = Resolve(sources, filter.From, expected: null);
        return runner.ToListDynamic(query, filter, sources, getQueryString, guard: null);
    }

    // The three asynchronous dispatchers are async methods, so a null request, an unknown From and a
    // refusal arrive in the task, as they do from the typed asynchronous methods.
    internal static async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var (query, runner) = Resolve(sources, filter.From, expected: null);
        return await runner.ToListAsyncDynamic(query, filter, sources, getQueryString, cancellationToken, guard: null)
            .ConfigureAwait(false);
    }

    internal static IQueryable Summary(IReadOnlyDictionary<string, IQueryable> sources, Summary summary)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, runner) = Resolve(sources, summary.From, expected: null);
        return runner.Summary(query, summary, sources, guard: null);
    }

    internal static SummaryResult ToList(
        IReadOnlyDictionary<string, IQueryable> sources, Summary summary, bool getQueryString)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, runner) = Resolve(sources, summary.From, expected: null);
        return runner.ToList(query, summary, sources, getQueryString, guard: null);
    }

    internal static async Task<SummaryResult> ToListAsync(
        IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        var (query, runner) = Resolve(sources, summary.From, expected: null);
        return await runner.ToListAsync(query, summary, sources, getQueryString, cancellationToken, guard: null)
            .ConfigureAwait(false);
    }

    internal static async Task<SegmentResult<dynamic>> ToListAsync(
        IReadOnlyDictionary<string, IQueryable> sources,
        Segment segment,
        CancellationToken cancellationToken)
    {
        if (segment is null) throw new ArgumentNullException(nameof(segment));

        var (query, runner) = Resolve(sources, segment.From, expected: null);
        return await runner.ToListAsync(query, segment, cancellationToken, guard: null).ConfigureAwait(false);
    }
}

/// <summary>
/// Runs a request on a source whose row type is known only at run time, by the typed methods a host would
/// have called had it known the type.
/// </summary>
/// <remarks>
/// One object per row type stands for every operation, unguarded and guarded, in place of a cached delegate
/// per operation and per surface. Each operation takes the guarded handle the call came through, or null:
/// null runs the typed extension method, a handle runs the same method on the
/// <see cref="PolicyQueryable{T}"/> it opens over the source.
/// <para>
/// Runners are kept in a <see cref="ConditionalWeakTable{TKey, TValue}"/>, which holds its key weakly and its
/// value only for as long as the key lives, so this table itself holds no row type: a dictionary keyed by
/// <see cref="Type"/> would keep every row type it has seen for the life of the process. That is all it
/// claims: other caches a request goes through are keyed by type and may still keep one alive.
/// </para>
/// </remarks>
internal abstract class SourceRunner
{
    private static readonly ConditionalWeakTable<Type, SourceRunner> Runners = new();

    private static readonly ConditionalWeakTable<Type, SourceRunner>.CreateValueCallback Create =
        static elementType => (SourceRunner)Activator.CreateInstance(typeof(SourceRunner<>).MakeGenericType(elementType))!;

    /// <summary>The runner for a row type, which must be one <see cref="FromQueryEngine.IsRowType"/> accepts.</summary>
    internal static SourceRunner For(Type elementType) => Runners.GetValue(elementType, Create);

    /// <summary>True when <paramref name="source"/> is a typed query of this runner's row type.</summary>
    internal abstract bool Accepts(IQueryable source);

    /// <summary>Refuses the row type outside a policy scope when it requires one, naming <paramref name="spoken"/>.</summary>
    internal abstract void Require(string spoken);

    internal abstract IQueryable FilterDynamic(
        IQueryable source, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources, PolicySources? guard);

    internal abstract FilterResult<dynamic> ToListDynamic(
        IQueryable source,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        PolicySources? guard);

    internal abstract Task<FilterResult<dynamic>> ToListAsyncDynamic(
        IQueryable source,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        PolicySources? guard);

    internal abstract IQueryable Summary(
        IQueryable source, Summary summary, IReadOnlyDictionary<string, IQueryable> joinSources, PolicySources? guard);

    internal abstract SummaryResult ToList(
        IQueryable source,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        PolicySources? guard);

    internal abstract Task<SummaryResult> ToListAsync(
        IQueryable source,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        PolicySources? guard);

    internal abstract Task<SegmentResult<dynamic>> ToListAsync(
        IQueryable source, Segment segment, CancellationToken cancellationToken, PolicySources? guard);

    // ------------------------------------------------------------------ simulation

    /// <summary>Sanitizes a filter for the row type as a guarded call would, joins against <paramref name="joinTargets"/>.</summary>
    internal abstract Filter Sanitize(
        Filter filter,
        IReadOnlyDictionary<string, Type> joinTargets,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace);

    /// <summary>Sanitizes a summary for the row type as a guarded call would, joins against <paramref name="joinTargets"/>.</summary>
    internal abstract Summary Sanitize(
        Summary summary,
        IReadOnlyDictionary<string, Type> joinTargets,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace);

    /// <summary>Sanitizes a segment for the row type as a guarded call would.</summary>
    internal abstract Segment Sanitize(
        Segment segment,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace);
}

/// <summary>The runner for sources whose rows are <typeparamref name="T"/>.</summary>
/// <typeparam name="T">The row type.</typeparam>
internal sealed class SourceRunner<T> : SourceRunner where T : class
{
    internal override bool Accepts(IQueryable source) => source is IQueryable<T>;

    internal override void Require(string spoken) => PolicyScope.Require<T>(spoken);

    internal override IQueryable FilterDynamic(
        IQueryable source, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources, PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return filter.Joins is { Count: > 0 }
                ? query.FilterDynamic(filter, joinSources)
                : query.FilterDynamic(filter);
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return filter.Joins is { Count: > 0 }
                ? handle.FilterDynamic(filter, joinSources)
                : handle.FilterDynamic(filter);
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override FilterResult<dynamic> ToListDynamic(
        IQueryable source,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return filter.Joins is { Count: > 0 }
                ? query.ToListDynamic(filter, joinSources, getQueryString)
                : query.ToListDynamic(filter, getQueryString);
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return filter.Joins is { Count: > 0 }
                ? handle.ToListDynamic(filter, joinSources, getQueryString)
                : handle.ToListDynamic(filter, getQueryString);
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        IQueryable source,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return filter.Joins is { Count: > 0 }
                ? await query.ToListAsyncDynamic(filter, joinSources, getQueryString, cancellationToken).ConfigureAwait(false)
                : await query.ToListAsyncDynamic(filter, getQueryString, cancellationToken).ConfigureAwait(false);
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return filter.Joins is { Count: > 0 }
                ? await handle.ToListAsyncDynamic(filter, joinSources, getQueryString, cancellationToken).ConfigureAwait(false)
                : await handle.ToListAsyncDynamic(filter, getQueryString, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override IQueryable Summary(
        IQueryable source, Summary summary, IReadOnlyDictionary<string, IQueryable> joinSources, PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return summary.Joins is { Count: > 0 }
                ? query.Summary(summary, joinSources)
                : query.Summary(summary);
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return summary.Joins is { Count: > 0 }
                ? handle.Summary(summary, joinSources)
                : handle.Summary(summary);
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override SummaryResult ToList(
        IQueryable source,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return summary.Joins is { Count: > 0 }
                ? query.ToList(summary, joinSources, getQueryString)
                : query.ToList(summary, getQueryString);
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return summary.Joins is { Count: > 0 }
                ? handle.ToList(summary, joinSources, getQueryString)
                : handle.ToList(summary, getQueryString);
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override async Task<SummaryResult> ToListAsync(
        IQueryable source,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return summary.Joins is { Count: > 0 }
                ? await query.ToListAsync(summary, joinSources, getQueryString, cancellationToken).ConfigureAwait(false)
                : await query.ToListAsync(summary, getQueryString, cancellationToken).ConfigureAwait(false);
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return summary.Joins is { Count: > 0 }
                ? await handle.ToListAsync(summary, joinSources, getQueryString, cancellationToken).ConfigureAwait(false)
                : await handle.ToListAsync(summary, getQueryString, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override async Task<SegmentResult<dynamic>> ToListAsync(
        IQueryable source, Segment segment, CancellationToken cancellationToken, PolicySources? guard)
    {
        IQueryable<T> query = (IQueryable<T>)source;

        if (guard is null)
        {
            return Box(await query.ToListAsync(segment, cancellationToken).ConfigureAwait(false));
        }

        PolicyQueryable<T> handle = guard.Open(query);

        try
        {
            return Box(await handle.ToListAsync(segment, cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            guard.Ran(handle.LastTrace);
        }
    }

    internal override Filter Sanitize(
        Filter filter,
        IReadOnlyDictionary<string, Type> joinTargets,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace) =>
        filter is { Joins.Count: > 0 }
            ? FilterSanitizer.SanitizeWithJoins<T>(
                filter,
                joinSources: null,
                resolver,
                probe,
                options,
                trace,
                isTypedRootProjection: false,
                simulationJoinTargets: joinTargets).Clause
            : FilterSanitizer.Sanitize<T>(filter, resolver, probe, options, trace);

    internal override Summary Sanitize(
        Summary summary,
        IReadOnlyDictionary<string, Type> joinTargets,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace) =>
        summary is { Joins.Count: > 0 }
            ? FilterSanitizer.SanitizeWithJoins<T>(
                summary,
                joinSources: null,
                resolver,
                probe,
                options,
                trace,
                simulationJoinTargets: joinTargets).Clause
            : FilterSanitizer.Sanitize<T>(summary, resolver, probe, options, trace);

    internal override Segment Sanitize(
        Segment segment,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace) =>
        FilterSanitizer.Sanitize<T>(segment, resolver, probe, options, trace);

    /// <summary>A segment's typed result as the dynamic one a dictionary call returns: every field kept, the rows as they are.</summary>
    private static SegmentResult<dynamic> Box(SegmentResult<T> result) => new()
    {
        PageNumber = result.PageNumber,
        PageSize = result.PageSize,
        PageCount = result.PageCount,
        TotalCount = result.TotalCount,
        QueryString = result.QueryString,
        Policy = result.Policy,
        Data = result.Data.ConvertAll(static item => (dynamic)item!)
    };
}
