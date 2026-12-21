using System.Collections.Concurrent;
using System.Reflection;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Source;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Resolves a named root source (<c>From</c>) from a dictionary of queryables and dispatches
/// <see cref="Filter"/>, <see cref="Summary"/>, and <see cref="Segment"/> requests to the existing
/// strongly-typed extension methods via cached generic delegates/methods.
/// </summary>
internal static class FromQueryEngine
{
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, IQueryable>> FilterDynamicDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, FilterResult<dynamic>>> ToListDynamicDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, Task<FilterResult<dynamic>>>> ToListAsyncDynamicDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, IQueryable>> SummaryDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, SummaryResult>> SummaryToListDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, Task<SummaryResult>>> SummaryToListAsyncDelegates = new();
    private static readonly ConcurrentDictionary<Type, Func<IQueryable, Segment, CancellationToken, Task<SegmentResult<dynamic>>>> SegmentToListAsyncDelegates = new();

    private static readonly MethodInfo FilterDynamicTemplate = GetTemplate(nameof(RunFilterDynamic));
    private static readonly MethodInfo ToListDynamicTemplate = GetTemplate(nameof(RunToListDynamic));
    private static readonly MethodInfo ToListAsyncDynamicTemplate = GetTemplate(nameof(RunToListAsyncDynamic));
    private static readonly MethodInfo SummaryTemplate = GetTemplate(nameof(RunSummary));
    private static readonly MethodInfo SummaryToListTemplate = GetTemplate(nameof(RunSummaryToList));
    private static readonly MethodInfo SummaryToListAsyncTemplate = GetTemplate(nameof(RunSummaryToListAsync));
    private static readonly MethodInfo SegmentToListAsyncTemplate = GetTemplate(nameof(RunSegmentToListAsync));

    private static TDelegate Bind<TDelegate>(MethodInfo template, Type elementType) where TDelegate : Delegate =>
        (TDelegate)template.MakeGenericMethod(elementType).CreateDelegate(typeof(TDelegate));

    private static MethodInfo GetTemplate(string name) =>
        typeof(FromQueryEngine).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException($"Missing FromQueryEngine dispatch template '{name}'.");

    /// <summary>
    /// Attempts to find a source by name in <paramref name="sources"/>, matching case-insensitively.
    /// Returns false when absent or mapped to null.
    /// </summary>
    internal static bool TryFind(
        IReadOnlyDictionary<string, IQueryable> sources,
        string wanted,
        out IQueryable? query)
    {
        if (sources.TryGetValue(wanted, out query) && query is not null)
        {
            return true;
        }

        foreach (KeyValuePair<string, IQueryable> entry in sources)
        {
            if (string.Equals(entry.Key, wanted, StringComparison.OrdinalIgnoreCase) && entry.Value is not null)
            {
                query = entry.Value;
                return true;
            }
        }

        query = null;
        return false;
    }

    /// <summary>
    /// Determines the effective <c>From</c> name according to configuration and the supplied dictionary:
    /// uses the explicit name when provided; otherwise refuses if <paramref name="requireFrom"/> is true,
    /// falls back to <paramref name="defaultFrom"/> when set, or uses the sole source when the dictionary
    /// has exactly one entry.
    /// </summary>
    internal static string ResolveName<TValue>(
        IReadOnlyDictionary<string, TValue> sources,
        string? from,
        bool requireFrom,
        string? defaultFrom)
    {
        if (!string.IsNullOrWhiteSpace(from))
        {
            return from!.Trim();
        }

        if (requireFrom)
        {
            throw new LogicException(ErrorCode.InvalidFrom);
        }

        if (!string.IsNullOrWhiteSpace(defaultFrom))
        {
            return defaultFrom!.Trim();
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

    /// <summary>
    /// Validates and resolves a <c>From</c> source name from <paramref name="sources"/>.
    /// </summary>
    internal static (string Name, IQueryable Query, Type ElementType) Resolve(
        IReadOnlyDictionary<string, IQueryable> sources,
        string? from,
        bool requirePolicyCheck,
        bool? requireFrom = null,
        string? defaultFrom = null)
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }

        DwPolicyOptions options = DwPolicy.Options;
        string wanted = ResolveName(
            sources,
            from,
            requireFrom ?? options.RequireFrom,
            defaultFrom ?? options.DefaultFrom);

        if (!TryFind(sources, wanted, out IQueryable? query) || query is null)
        {
            throw new LogicException(ErrorCode.FromSourceNotFound(wanted));
        }

        Type elementType = query.ElementType;

        if (elementType.IsValueType)
        {
            throw new LogicException(ErrorCode.FromSourceMustBeClassType(wanted));
        }

        if (requirePolicyCheck)
        {
            PolicyScope.Require(elementType);
        }

        return (wanted, query, elementType);
    }

    // ------------------------------------------------------------------ unguarded dispatch

    internal static IQueryable FilterDynamic(IReadOnlyDictionary<string, IQueryable> sources, Filter filter)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        IQueryable query = sources.From(filter.From);
        var runner = FilterDynamicDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, IQueryable>>(FilterDynamicTemplate, t));
        return runner(query, filter, sources);
    }

    internal static FilterResult<dynamic> ToListDynamic(
        IReadOnlyDictionary<string, IQueryable> sources, Filter filter, bool getQueryString)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        IQueryable query = sources.From(filter.From);
        var runner = ToListDynamicDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, FilterResult<dynamic>>>(ToListDynamicTemplate, t));
        return runner(query, filter, sources, getQueryString);
    }

    internal static Task<FilterResult<dynamic>> ToListAsyncDynamic(
        IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        IQueryable query = sources.From(filter.From);
        var runner = ToListAsyncDynamicDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Filter, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, Task<FilterResult<dynamic>>>>(ToListAsyncDynamicTemplate, t));
        return runner(query, filter, sources, getQueryString, cancellationToken);
    }

    internal static IQueryable Summary(IReadOnlyDictionary<string, IQueryable> sources, Summary summary)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        IQueryable query = sources.From(summary.From);
        var runner = SummaryDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, IQueryable>>(SummaryTemplate, t));
        return runner(query, summary, sources);
    }

    internal static SummaryResult ToList(
        IReadOnlyDictionary<string, IQueryable> sources, Summary summary, bool getQueryString)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        IQueryable query = sources.From(summary.From);
        var runner = SummaryToListDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, SummaryResult>>(SummaryToListTemplate, t));
        return runner(query, summary, sources, getQueryString);
    }

    internal static Task<SummaryResult> ToListAsync(
        IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary,
        bool getQueryString,
        CancellationToken cancellationToken)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (summary is null) throw new ArgumentNullException(nameof(summary));

        IQueryable query = sources.From(summary.From);
        var runner = SummaryToListAsyncDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Summary, IReadOnlyDictionary<string, IQueryable>, bool, CancellationToken, Task<SummaryResult>>>(SummaryToListAsyncTemplate, t));
        return runner(query, summary, sources, getQueryString, cancellationToken);
    }

    internal static Task<SegmentResult<dynamic>> ToListAsync(
        IReadOnlyDictionary<string, IQueryable> sources,
        Segment segment,
        CancellationToken cancellationToken)
    {
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        if (segment is null) throw new ArgumentNullException(nameof(segment));

        IQueryable query = sources.From(segment.From);
        var runner = SegmentToListAsyncDelegates.GetOrAdd(query.ElementType, static t => Bind<Func<IQueryable, Segment, CancellationToken, Task<SegmentResult<dynamic>>>>(SegmentToListAsyncTemplate, t));
        return runner(query, segment, cancellationToken);
    }

    // ------------------------------------------------------------------ typed runners

    private static IQueryable RunFilterDynamic<T>(
        IQueryable query, Filter filter, IReadOnlyDictionary<string, IQueryable> sources)
        where T : class =>
        filter.Joins is { Count: > 0 }
            ? ((IQueryable<T>)query).FilterDynamic(filter, sources)
            : ((IQueryable<T>)query).FilterDynamic(filter);

    private static FilterResult<dynamic> RunToListDynamic<T>(
        IQueryable query, Filter filter, IReadOnlyDictionary<string, IQueryable> sources, bool getQueryString)
        where T : class =>
        filter.Joins is { Count: > 0 }
            ? ((IQueryable<T>)query).ToListDynamic(filter, sources, getQueryString)
            : ((IQueryable<T>)query).ToListDynamic(filter, getQueryString);

    private static Task<FilterResult<dynamic>> RunToListAsyncDynamic<T>(
        IQueryable query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> sources,
        bool getQueryString,
        CancellationToken cancellationToken)
        where T : class =>
        filter.Joins is { Count: > 0 }
            ? ((IQueryable<T>)query).ToListAsyncDynamic(filter, sources, getQueryString, cancellationToken)
            : ((IQueryable<T>)query).ToListAsyncDynamic(filter, getQueryString, cancellationToken);

    private static IQueryable RunSummary<T>(
        IQueryable query, Summary summary, IReadOnlyDictionary<string, IQueryable> sources)
        where T : class =>
        summary.Joins is { Count: > 0 }
            ? ((IQueryable<T>)query).Summary(summary, sources)
            : ((IQueryable<T>)query).Summary(summary);

    private static SummaryResult RunSummaryToList<T>(
        IQueryable query, Summary summary, IReadOnlyDictionary<string, IQueryable> sources, bool getQueryString)
        where T : class =>
        summary.Joins is { Count: > 0 }
            ? ((IQueryable<T>)query).ToList(summary, sources, getQueryString)
            : ((IQueryable<T>)query).ToList(summary, getQueryString);

    private static Task<SummaryResult> RunSummaryToListAsync<T>(
        IQueryable query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> sources,
        bool getQueryString,
        CancellationToken cancellationToken)
        where T : class =>
        summary.Joins is { Count: > 0 }
            ? ((IQueryable<T>)query).ToListAsync(summary, sources, getQueryString, cancellationToken)
            : ((IQueryable<T>)query).ToListAsync(summary, getQueryString, cancellationToken);

    private static async Task<SegmentResult<dynamic>> RunSegmentToListAsync<T>(
        IQueryable query, Segment segment, CancellationToken cancellationToken)
        where T : class
    {
        SegmentResult<T> result = await ((IQueryable<T>)query).ToListAsync(segment, cancellationToken).ConfigureAwait(false);
        return BoxSegment(result);
    }

    internal static SegmentResult<dynamic> BoxSegment<T>(SegmentResult<T> result) => new()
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
