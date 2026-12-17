using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Reflection;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.Source;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Orchestrates validation, path rewriting, Dynamic LINQ expression generation, and query execution
/// for <see cref="Filter"/> and <see cref="Summary"/> requests carrying dynamic <see cref="JoinBy"/> clauses.
/// </summary>
internal static class JoinQueryEngine
{
    /// <summary>
    /// Refuses a request carrying non-empty <see cref="Filter.Joins"/> when invoked through an overload
    /// that accepts no join sources dictionary.
    /// </summary>
    internal static void RefuseUnexpectedJoins(List<JoinBy>? joins)
    {
        if (joins is { Count: > 0 })
        {
            RequestShape.Refuse(joins);
            throw new LogicException(ErrorCode.JoinSourcesRequired);
        }
    }

    internal static IQueryable<T> FilterTyped<T>(
        IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            return query.Filter(filter);
        }

        // Work on a shallow-safe structure or validate directly as Extension.Filter does.
        JoinScope scope = BuildAndRequireScope(typeof(T), query, filter.Joins, joinSources);
        ValidateTypedSelects(filter.Selects, scope);

        bool isInMemory = query.Provider is EnumerableQuery;
        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (filter.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, filter.ConditionGroup, scope, isInMemory);
        }

        if (filter.Orders is not null)
        {
            carrier = ApplyOrders(carrier, filter.Orders, scope, isInMemory);
        }

        if (filter.Page is not null)
        {
            filter.Page.Validate<T>();
            carrier = carrier.Skip(Offset(filter.Page)).Take(filter.Page.PageSize);
        }

        IQueryable<T> rootProjected = JoinComposer.SelectRoot<T>(carrier, scope);

        if (filter.Selects is not null)
        {
            rootProjected = rootProjected.Select(filter.Selects);
        }

        return rootProjected;
    }

    internal static IQueryable FilterDynamic<T>(
        IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            return query.FilterDynamic(filter);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, filter.Joins, joinSources);
        bool isInMemory = query.Provider is EnumerableQuery;

        // Validate selects up-front so malformed selects fail consistently before query execution.
        string selector = BuildJoinedDynamicSelectString(filter.Selects, scope, isInMemory, RowShape.Of(query), sourceOverrides);

        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (filter.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, filter.ConditionGroup, scope, isInMemory);
        }

        if (filter.Orders is not null)
        {
            carrier = ApplyOrders(carrier, filter.Orders, scope, isInMemory);
        }

        if (filter.Page is not null)
        {
            filter.Page.Validate<T>();
            carrier = carrier.Skip(Offset(filter.Page)).Take(filter.Page.PageSize);
        }

        return carrier.Project(selector);
    }

    internal static FilterResult<T> ToListTyped<T>(
        IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            return query.ToList(filter, getQueryString);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, filter.Joins, joinSources);
        ValidateTypedSelects(filter.Selects, scope);

        bool isInMemory = query.Provider is EnumerableQuery;
        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (filter.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, filter.ConditionGroup, scope, isInMemory);
        }

        IQueryable pagedCarrier = carrier;

        if (filter.Orders is not null)
        {
            pagedCarrier = ApplyOrders(pagedCarrier, filter.Orders, scope, isInMemory);
        }

        int pageNumber = 0, pageSize = 0;

        if (filter.Page is not null)
        {
            filter.Page.Validate<T>();
            pagedCarrier = pagedCarrier.Skip(Offset(filter.Page)).Take(filter.Page.PageSize);
            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        IQueryable<T> rootProjected = JoinComposer.SelectRoot<T>(pagedCarrier, scope);

        if (filter.Selects is not null)
        {
            rootProjected = rootProjected.Select(filter.Selects);
        }

        int totalCount = carrier.Count();
        int pageCount = PageCount(totalCount, pageSize);

        return new FilterResult<T>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,
            Data = rootProjected.ToList(),
            QueryString = getQueryString ? rootProjected.ToQueryString() : null
        };
    }

    internal static async Task<FilterResult<T>> ToListTypedAsync<T>(
        IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            return await query.ToListAsync(filter, getQueryString, cancellationToken);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, filter.Joins, joinSources);
        ValidateTypedSelects(filter.Selects, scope);

        bool isInMemory = query.Provider is EnumerableQuery;
        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (filter.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, filter.ConditionGroup, scope, isInMemory);
        }

        IQueryable pagedCarrier = carrier;

        if (filter.Orders is not null)
        {
            pagedCarrier = ApplyOrders(pagedCarrier, filter.Orders, scope, isInMemory);
        }

        int pageNumber = 0, pageSize = 0;

        if (filter.Page is not null)
        {
            filter.Page.Validate<T>();
            pagedCarrier = pagedCarrier.Skip(Offset(filter.Page)).Take(filter.Page.PageSize);
            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        IQueryable<T> rootProjected = JoinComposer.SelectRoot<T>(pagedCarrier, scope);

        if (filter.Selects is not null)
        {
            rootProjected = rootProjected.Select(filter.Selects);
        }

        int totalCount = await AsyncReads.CountAsync(carrier, cancellationToken);
        int pageCount = PageCount(totalCount, pageSize);

        List<T> data = rootProjected.Provider is Microsoft.EntityFrameworkCore.Query.IAsyncQueryProvider
            ? await rootProjected.ToListAsync(cancellationToken)
            : rootProjected.ToList();

        return new FilterResult<T>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,
            Data = data,
            QueryString = getQueryString ? rootProjected.ToQueryString() : null
        };
    }

    internal static FilterResult<dynamic> ToListDynamic<T>(
        IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            return query.ToListDynamic(filter, getQueryString);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, filter.Joins, joinSources);
        bool isInMemory = query.Provider is EnumerableQuery;
        string selector = BuildJoinedDynamicSelectString(filter.Selects, scope, isInMemory, RowShape.Of(query), sourceOverrides);

        // A set of names one too many runs under stand-ins and comes back under the caller's. A guarded
        // query sees to it itself, once its policy has read the rows.
        if (PolicyScope.Current is null && CallerNames.For(filter) is { } names)
        {
            return CallerNames.Run(
                names,
                trace: null,
                () => ToListDynamic(query, names.Stand(filter), joinSources, getQueryString, sourceOverrides),
                result => result.Data);
        }

        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (filter.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, filter.ConditionGroup, scope, isInMemory);
        }

        int totalCount = carrier.Count();
        IQueryable pagedCarrier = carrier;

        if (filter.Orders is not null)
        {
            pagedCarrier = ApplyOrders(pagedCarrier, filter.Orders, scope, isInMemory);
        }

        int pageNumber = 0, pageSize = 0;

        if (filter.Page is not null)
        {
            filter.Page.Validate<T>();
            pagedCarrier = pagedCarrier.Skip(Offset(filter.Page)).Take(filter.Page.PageSize);
            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        IQueryable projected = pagedCarrier.Project(selector);
        int pageCount = PageCount(totalCount, pageSize);

        return new FilterResult<dynamic>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,
            Data = projected.ToDynamicList(),
            QueryString = getQueryString ? projected.ToQueryString() : null
        };
    }

    internal static async Task<FilterResult<dynamic>> ToListDynamicAsync<T>(
        IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            return await query.ToListAsyncDynamic(filter, getQueryString, cancellationToken);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, filter.Joins, joinSources);
        bool isInMemory = query.Provider is EnumerableQuery;
        string selector = BuildJoinedDynamicSelectString(filter.Selects, scope, isInMemory, RowShape.Of(query), sourceOverrides);

        // A set of names one too many runs under stand-ins and comes back under the caller's. A guarded
        // query sees to it itself, once its policy has read the rows.
        if (PolicyScope.Current is null && CallerNames.For(filter) is { } names)
        {
            return await CallerNames.RunAsync(
                names,
                trace: null,
                () => ToListDynamicAsync(query, names.Stand(filter), joinSources, getQueryString, cancellationToken, sourceOverrides),
                result => result.Data);
        }

        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (filter.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, filter.ConditionGroup, scope, isInMemory);
        }

        int totalCount = await AsyncReads.CountAsync(carrier, cancellationToken);
        IQueryable pagedCarrier = carrier;

        if (filter.Orders is not null)
        {
            pagedCarrier = ApplyOrders(pagedCarrier, filter.Orders, scope, isInMemory);
        }

        int pageNumber = 0, pageSize = 0;

        if (filter.Page is not null)
        {
            filter.Page.Validate<T>();
            pagedCarrier = pagedCarrier.Skip(Offset(filter.Page)).Take(filter.Page.PageSize);
            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        IQueryable projected = pagedCarrier.Project(selector);
        int pageCount = PageCount(totalCount, pageSize);

        return new FilterResult<dynamic>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,
            Data = await AsyncReads.ToDynamicListAsync(projected, cancellationToken),
            QueryString = getQueryString ? projected.ToQueryString() : null
        };
    }

    internal static IQueryable SummaryQuery<T>(
        IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (summary is null) throw new ArgumentNullException(nameof(summary));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(summary);

        if (summary.Joins is null || summary.Joins.Count == 0)
        {
            return query.Summary(summary);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, summary.Joins, joinSources);
        bool isInMemory = query.Provider is EnumerableQuery;

        (string groupByString, string selectString, Dictionary<string, Type?> aliasTypes) =
            ValidateSummaryAndBuildGroupStrings(summary, scope, isInMemory);

        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (summary.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, summary.ConditionGroup, scope, isInMemory);
        }

        IQueryable grouped = carrier
            .GroupBy(DynamicLinq.Config, groupByString)
            .Project(selectString);

        if (summary.Having is not null)
        {
            string havingFilter = summary.Having.AsHavingString(aliasTypes);

            if (!string.IsNullOrWhiteSpace(havingFilter))
            {
                grouped = grouped.Where(DynamicLinq.Config, havingFilter);
            }
        }

        if (summary.Orders is { Count: > 0 })
        {
            string orderBy = BuildSummaryOrdersString(summary.Orders);

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                grouped = grouped.OrderBy(DynamicLinq.Config, orderBy);
            }
        }

        if (summary.Page is not null)
        {
            grouped = grouped.Skip(Offset(summary.Page)).Take(summary.Page.PageSize);
        }

        return grouped;
    }

    internal static SummaryResult ToListSummary<T>(
        IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (summary is null) throw new ArgumentNullException(nameof(summary));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(summary);

        if (summary.Joins is null || summary.Joins.Count == 0)
        {
            return query.ToList(summary, getQueryString);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, summary.Joins, joinSources);
        bool isInMemory = query.Provider is EnumerableQuery;

        (string groupByString, string selectString, Dictionary<string, Type?> aliasTypes) =
            ValidateSummaryAndBuildGroupStrings(summary, scope, isInMemory);

        // A set of names one too many runs under stand-ins and comes back under the caller's. A guarded
        // query sees to it itself, once its policy has read the rows.
        if (PolicyScope.Current is null && CallerNames.For(summary) is { } names)
        {
            return CallerNames.Run(
                names,
                trace: null,
                () => ToListSummary(query, names.Stand(summary), joinSources, getQueryString, sourceOverrides),
                result => result.Data);
        }

        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (summary.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, summary.ConditionGroup, scope, isInMemory);
        }

        IQueryable grouped = carrier
            .GroupBy(DynamicLinq.Config, groupByString)
            .Project(selectString);

        if (summary.Having is not null)
        {
            string havingFilter = summary.Having.AsHavingString(aliasTypes);

            if (!string.IsNullOrWhiteSpace(havingFilter))
            {
                grouped = grouped.Where(DynamicLinq.Config, havingFilter);
            }
        }

        int totalCount = grouped.Count();
        IQueryable pagedResult = grouped;

        if (summary.Orders is { Count: > 0 })
        {
            string orderBy = BuildSummaryOrdersString(summary.Orders);

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                pagedResult = pagedResult.OrderBy(DynamicLinq.Config, orderBy);
            }
        }

        int pageNumber = 0, pageSize = 0;

        if (summary.Page is not null)
        {
            pagedResult = pagedResult.Skip(Offset(summary.Page)).Take(summary.Page.PageSize);
            pageNumber = summary.Page.PageNumber;
            pageSize = summary.Page.PageSize;
        }

        int pageCount = PageCount(totalCount, pageSize);

        return new SummaryResult
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,
            Data = pagedResult.ToDynamicList(),
            QueryString = getQueryString ? pagedResult.ToQueryString() : null
        };
    }

    internal static async Task<SummaryResult> ToListSummaryAsync<T>(
        IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query is null) throw new ArgumentNullException(nameof(query));
        if (summary is null) throw new ArgumentNullException(nameof(summary));
        if (joinSources is null) throw new ArgumentNullException(nameof(joinSources));

        RequestShape.Refuse(summary);

        if (summary.Joins is null || summary.Joins.Count == 0)
        {
            return await query.ToListAsync(summary, getQueryString, cancellationToken);
        }

        JoinScope scope = BuildAndRequireScope(typeof(T), query, summary.Joins, joinSources);
        bool isInMemory = query.Provider is EnumerableQuery;

        (string groupByString, string selectString, Dictionary<string, Type?> aliasTypes) =
            ValidateSummaryAndBuildGroupStrings(summary, scope, isInMemory);

        // A set of names one too many runs under stand-ins and comes back under the caller's. A guarded
        // query sees to it itself, once its policy has read the rows.
        if (PolicyScope.Current is null && CallerNames.For(summary) is { } names)
        {
            return await CallerNames.RunAsync(
                names,
                trace: null,
                () => ToListSummaryAsync(query, names.Stand(summary), joinSources, getQueryString, cancellationToken, sourceOverrides),
                result => result.Data);
        }

        IQueryable carrier = JoinComposer.Compose(query, scope, sourceOverrides);

        if (summary.ConditionGroup is not null)
        {
            carrier = ApplyWhere(carrier, summary.ConditionGroup, scope, isInMemory);
        }

        IQueryable grouped = carrier
            .GroupBy(DynamicLinq.Config, groupByString)
            .Project(selectString);

        if (summary.Having is not null)
        {
            string havingFilter = summary.Having.AsHavingString(aliasTypes);

            if (!string.IsNullOrWhiteSpace(havingFilter))
            {
                grouped = grouped.Where(DynamicLinq.Config, havingFilter);
            }
        }

        int totalCount = await AsyncReads.CountAsync(grouped, cancellationToken);
        IQueryable pagedResult = grouped;

        if (summary.Orders is { Count: > 0 })
        {
            string orderBy = BuildSummaryOrdersString(summary.Orders);

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                pagedResult = pagedResult.OrderBy(DynamicLinq.Config, orderBy);
            }
        }

        int pageNumber = 0, pageSize = 0;

        if (summary.Page is not null)
        {
            pagedResult = pagedResult.Skip(Offset(summary.Page)).Take(summary.Page.PageSize);
            pageNumber = summary.Page.PageNumber;
            pageSize = summary.Page.PageSize;
        }

        int pageCount = PageCount(totalCount, pageSize);

        return new SummaryResult
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,
            Data = await AsyncReads.ToDynamicListAsync(pagedResult, cancellationToken),
            QueryString = getQueryString ? pagedResult.ToQueryString() : null
        };
    }

    // ------------------------------------------------------------------ Scope & Validation Helpers

    /// <summary>
    /// Builds the scope of a request's joins and refuses one joining a type that requires a policy context when none
    /// is in force.
    /// </summary>
    /// <remarks>
    /// Validates the joins as a request carrying them is validated, writing the trimmed and resolved names back into
    /// them. A joined query hands it copies.
    /// </remarks>
    internal static JoinScope BuildAndRequireScope(
        Type rootType,
        IQueryable rootQuery,
        List<JoinBy> joins,
        IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        JoinScope scope = JoinScope.Build(rootType, rootQuery, joins, joinSources);

        foreach (JoinScopeEntry entry in scope.Entries)
        {
            PolicyScope.Require(entry.TargetType);
        }

        return scope;
    }

    private static void ValidateTypedSelects(List<string>? selects, JoinScope scope)
    {
        if (selects is null)
        {
            return;
        }

        if (selects.Count == 0)
        {
            throw new LogicException(ErrorCode.MustHaveFields);
        }

        RequestShape.Names(selects);

        for (int i = 0; i < selects.Count; i++)
        {
            ResolvedJoinPath resolved = scope.ResolvePath(selects[i], allowWholeAlias: true);

            if (resolved.Join is not null)
            {
                throw new LogicException(ErrorCode.TypedSelectCannotProjectJoinedField(selects[i]), selects[i]);
            }

            selects[i] = resolved.NormalizedCallerPath;
        }
    }

    /// <summary>
    /// Refuses a condition group as running it against the scope would, without running it.
    /// </summary>
    /// <param name="query">The root query, read for its provider and, without joins, to build the plain condition on.</param>
    /// <param name="group">The caller's group. Never modified: the builders write names back, so they read a copy.</param>
    /// <param name="scope">The joins the condition may name.</param>
    /// <remarks>
    /// A joined query records its conditions and runs them when the chain ends. This is what lets it refuse a bad
    /// field where the caller wrote it, as <c>Where</c> on a plain query does. The builders are the ones the request
    /// runs through, so the check refuses nothing the request would take. With no joins the request runs as a plain
    /// query, so the plain <c>Where</c> builds the check.
    /// </remarks>
    /// <exception cref="LogicException">Thrown when the group holds a null entry, or a condition the request refuses.</exception>
    internal static void CheckWhere<T>(IQueryable<T> query, ConditionGroup group, JoinScope scope)
        where T : class
    {
        RequestShape.Refuse(group);

        ConditionGroup copy = group.Clone();

        if (!scope.HasJoins)
        {
            query.Where(copy);

            return;
        }

        BuildConditionGroupString(copy, scope, query.Provider is EnumerableQuery);
    }

    /// <summary>
    /// Refuses an ordering as running it against the scope would, without running it.
    /// </summary>
    /// <param name="query">The root query, read without joins to build the plain ordering on.</param>
    /// <param name="orders">The caller's orders. Never modified.</param>
    /// <param name="scope">The joins the orders may name.</param>
    /// <remarks>
    /// The SQL path and the path over rows in memory resolve and validate each field alike, and only the second goes
    /// on to build an expression from it. The check stops where they part.
    /// </remarks>
    /// <exception cref="LogicException">Thrown when the list holds a null entry, or an order the request refuses.</exception>
    internal static void CheckOrders<T>(IQueryable<T> query, List<OrderBy> orders, JoinScope scope)
        where T : class
    {
        RequestShape.Refuse(orders);

        List<OrderBy> copy = orders.ConvertAll(order => order.Clone());

        if (!scope.HasJoins)
        {
            query.Order(copy);

            return;
        }

        foreach (OrderBy order in copy)
        {
            BuildOrderString(order, scope);
        }
    }

    private static IQueryable ApplyWhere(IQueryable carrier, ConditionGroup group, JoinScope scope, bool isInMemory)
    {
        RequestShape.Refuse(group);
        string where = BuildConditionGroupString(group, scope, isInMemory);

        if (string.IsNullOrWhiteSpace(where))
        {
            return carrier;
        }

        return InsensitiveLike.ApplyNonGeneric(carrier.Where(DynamicLinq.Config, where));
    }

    private static IQueryable ApplyOrders(IQueryable carrier, List<OrderBy> orders, JoinScope scope, bool isInMemory)
    {
        RequestShape.Refuse(orders);

        if (orders.Count == 0)
        {
            return carrier;
        }

        if (isInMemory)
        {
            return ApplyInMemoryOrders(carrier, orders, scope);
        }

        string orderBy = string.Join(",", orders
            .OrderBy(o => o.Sort)
            .Select(o => BuildOrderString(o, scope))
            .Where(s => !string.IsNullOrWhiteSpace(s)));

        return string.IsNullOrWhiteSpace(orderBy)
            ? carrier
            : carrier.OrderBy(DynamicLinq.Config, orderBy);
    }

    private static string BuildConditionGroupString(ConditionGroup group, JoinScope scope, bool isInMemory)
    {
        group.Validate();

        string connector = group.Connector switch
        {
            Connector.And => " && ",
            Connector.Or => " || ",
            _ => string.Empty
        };

        List<string> terms = new();

        foreach (Condition condition in group.Conditions.OrderBy(c => c.Sort))
        {
            string built = BuildConditionString(condition, scope, isInMemory);

            if (!string.IsNullOrWhiteSpace(built))
            {
                terms.Add(built);
            }
        }

        foreach (ConditionGroup subGroup in group.SubConditionGroups.OrderBy(g => g.Sort))
        {
            string built = BuildConditionGroupString(subGroup, scope, isInMemory);

            if (!string.IsNullOrWhiteSpace(built))
            {
                terms.Add(built);
            }
        }

        return terms.Count > 0 ? $"({string.Join(connector, terms)})" : string.Empty;
    }

    private static string BuildConditionString(Condition condition, JoinScope scope, bool isInMemory)
    {
        if (condition is null)
        {
            throw new ArgumentNullException(nameof(condition));
        }

        condition.Values ??= new List<object>();

        if (string.IsNullOrWhiteSpace(condition.Field))
        {
            throw new LogicException(ErrorCode.InvalidField);
        }

        ResolvedJoinPath resolved = scope.ResolvePath(
            condition.Field, allowWholeAlias: false, ofRoot: condition is RootCondition);
        condition.Field = resolved.NormalizedCallerPath;

        Validator.ValidateValues(condition, resolved.OwnerType, resolved.RelativePath);

        string[] props = resolved.RelativePath.Split('.');
        Type type = resolved.OwnerType;
        Type parent = resolved.OwnerType;

        // Track outer reference navigation hops (before any collection Any) that can be null
        // due to a Left Join or an optional reference navigation.
        List<string> nullHops = new();

        if (resolved.SourceCanBeNull)
        {
            nullHops.Add(resolved.CarrierPrefix);
        }

        string pathSoFar = resolved.CarrierPrefix;
        string exprPrefix = $"{resolved.CarrierPrefix}.";
        int anyCount = 0;

        for (int i = 0; i < props.Length; i++)
        {
            string p = props[i];

            if (CacheReflection.IsCollectionType(parent))
            {
                // When evaluating in memory, ensure the collection property itself is non-null before .Any(...).
                if (isInMemory)
                {
                    nullHops.Add(pathSoFar);
                }

                exprPrefix += $"Any(i{i} => i{i}.{p}";
                anyCount++;
            }
            else
            {
                exprPrefix += p;
            }

            if (i < props.Length - 1)
            {
                PropertyInfo navProp = CacheReflection.FindProperty(type, p)!;
                type = parent = navProp.PropertyType;

                if (anyCount == 0 && !CacheReflection.IsCollectionType(type) && (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null))
                {
                    nullHops.Add($"{pathSoFar}.{p}");
                }

                pathSoFar = $"{pathSoFar}.{p}";
                exprPrefix += ".";

                if (CacheReflection.GetCollectionElementType(type) is { } elemType)
                {
                    type = elemType;
                }
            }
            else
            {
                string leafExpr = exprPrefix.Split(' ').Last().Trim();
                exprPrefix = exprPrefix[..^leafExpr.Length];

                PropertyInfo member = CacheReflection.FindProperty(type, p)!;
                Type memberType = member.PropertyType;
                bool leafIsNonNullableValue = memberType.IsValueType && Nullable.GetUnderlyingType(memberType) is null;

                // Special handling when outer hops can be null (e.g. Left Join) and operator tests nullability.
                if (anyCount == 0 && nullHops.Count > 0 && condition.Operator == Operator.IsNull)
                {
                    string hopsNull = string.Join(" || ", nullHops.Select(h => $"{h} == null"));

                    if (leafIsNonNullableValue)
                    {
                        return $"({hopsNull})";
                    }

                    string leafNull = Builder.BuildCondition(
                        condition.DataType,
                        Operator.IsNull,
                        leafExpr,
                        Normalizer.Normalize(condition.Values, condition.DataType, memberType),
                        memberType);

                    return $"({hopsNull} || ({leafNull}))";
                }

                if (anyCount == 0 && nullHops.Count > 0 && condition.Operator == Operator.IsNotNull && leafIsNonNullableValue)
                {
                    return $"({string.Join(" && ", nullHops.Select(h => $"{h} != null"))})";
                }

                string builtLeaf = Builder.BuildCondition(
                    condition.DataType,
                    condition.Operator,
                    leafExpr,
                    Normalizer.Normalize(condition.Values, condition.DataType, memberType),
                    memberType);

                exprPrefix += builtLeaf;
            }
        }

        for (int i = 0; i < anyCount; i++)
        {
            exprPrefix += ")";
        }

        if (nullHops.Count > 0 && condition.Operator != Operator.IsNull)
        {
            string guard = string.Join(" && ", nullHops.Select(h => $"{h} != null"));
            return $"({guard} && ({exprPrefix}))";
        }

        return $"({exprPrefix})";
    }

    private static string BuildOrderString(OrderBy order, JoinScope scope)
    {
        if (order is null)
        {
            throw new ArgumentNullException(nameof(order));
        }

        if (string.IsNullOrWhiteSpace(order.Field))
        {
            throw new LogicException(ErrorCode.InvalidField);
        }

        ResolvedJoinPath resolved = scope.ResolvePath(order.Field, allowWholeAlias: false);
        order.Field = resolved.NormalizedCallerPath;

        string relativeOrderExpr = Converter.BuildOrderPath(resolved.OwnerType, resolved.RelativePath, order.Direction);
        string carrierOrderExpr = $"{resolved.CarrierPrefix}.{relativeOrderExpr}";

        string dir = order.Direction == Direction.Ascending ? "asc" : "desc";
        return $"{carrierOrderExpr} {dir}";
    }

    private static IQueryable ApplyInMemoryOrders(IQueryable carrier, List<OrderBy> orders, JoinScope scope)
    {
        Type carrierType = carrier.ElementType;
        IQueryable current = carrier;
        int index = 0;

        foreach (OrderBy order in orders.OrderBy(o => o.Sort))
        {
            if (string.IsNullOrWhiteSpace(order.Field))
            {
                throw new LogicException(ErrorCode.InvalidField);
            }

            ResolvedJoinPath resolved = scope.ResolvePath(order.Field, allowWholeAlias: false);
            order.Field = resolved.NormalizedCallerPath;

            // Validate orderability (collection paths are aggregated via BuildOrderPath; non-collection paths must be simple).
            string relativeOrderExpr = Converter.BuildOrderPath(resolved.OwnerType, resolved.RelativePath, order.Direction);

            ParameterExpression cParam = Expression.Parameter(carrierType, "c");
            Expression ownerAccess = NavigateCarrierPath(cParam, resolved.CarrierPrefix);
            Expression keyBody;

            if (!relativeOrderExpr.Contains('('))
            {
                keyBody = BuildInMemorySafePropertyAccess(ownerAccess, resolved.SourceCanBeNull, resolved.RelativePath);
            }
            else
            {
                ParameterExpression ownerParam = Expression.Parameter(resolved.OwnerType, "x");
                LambdaExpression parsed = DynamicExpressionParser.ParseLambda(
                    DynamicLinq.Config,
                    createParameterCtor: false,
                    new[] { ownerParam },
                    resultType: null,
                    relativeOrderExpr);

                Expression invoked = Expression.Invoke(parsed, ownerAccess);

                if (resolved.SourceCanBeNull && !ownerAccess.Type.IsValueType)
                {
                    Type keyType = invoked.Type.IsValueType && Nullable.GetUnderlyingType(invoked.Type) is null
                        ? typeof(Nullable<>).MakeGenericType(invoked.Type)
                        : invoked.Type;
                    Expression lifted = invoked.Type == keyType ? invoked : Expression.Convert(invoked, keyType);
                    keyBody = Expression.Condition(
                        Expression.Equal(ownerAccess, Expression.Constant(null, ownerAccess.Type)),
                        Expression.Default(keyType),
                        lifted);
                }
                else
                {
                    keyBody = invoked;
                }
            }

            LambdaExpression keySelector = Expression.Lambda(keyBody, cParam);
            string methodName = index == 0
                ? (order.Direction == Direction.Ascending ? nameof(Queryable.OrderBy) : nameof(Queryable.OrderByDescending))
                : (order.Direction == Direction.Ascending ? nameof(Queryable.ThenBy) : nameof(Queryable.ThenByDescending));

            MethodInfo method = GetQueryableOrderMethod(methodName).MakeGenericMethod(carrierType, keyBody.Type);
            current = current.Provider.CreateQuery(
                Expression.Call(null, method, current.Expression, Expression.Quote(keySelector)));
            index++;
        }

        return current;
    }

    private static MethodInfo GetQueryableOrderMethod(string name) =>
        typeof(Queryable)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == name && m.GetParameters().Length == 2);

    private static Expression NavigateCarrierPath(Expression root, string dotted)
    {
        Expression cur = root;

        foreach (string seg in dotted.Split('.'))
        {
            cur = Expression.Property(cur, cur.Type.GetProperty(seg)!);
        }

        return cur;
    }

    private static Expression BuildInMemorySafePropertyAccess(Expression ownerAccess, bool ownerCanBeNull, string relativePath)
    {
        List<Expression> nullChecks = new();

        if (ownerCanBeNull && !ownerAccess.Type.IsValueType)
        {
            nullChecks.Add(Expression.Equal(ownerAccess, Expression.Constant(null, ownerAccess.Type)));
        }

        Expression cur = ownerAccess;
        string[] segments = relativePath.Split('.');

        for (int i = 0; i < segments.Length; i++)
        {
            if (Nullable.GetUnderlyingType(cur.Type) is not null)
            {
                nullChecks.Add(Expression.Not(Expression.Property(cur, nameof(Nullable<int>.HasValue))));
                cur = Expression.Property(cur, nameof(Nullable<int>.Value));
            }

            PropertyInfo prop = CacheReflection.FindProperty(cur.Type, segments[i])!;
            cur = Expression.Property(cur, prop);

            if (i < segments.Length - 1 && !cur.Type.IsValueType)
            {
                nullChecks.Add(Expression.Equal(cur, Expression.Constant(null, cur.Type)));
            }
        }

        if (nullChecks.Count == 0)
        {
            return cur;
        }

        Type resultType = cur.Type.IsValueType && Nullable.GetUnderlyingType(cur.Type) is null
            ? typeof(Nullable<>).MakeGenericType(cur.Type)
            : cur.Type;

        Expression lifted = cur.Type == resultType ? cur : Expression.Convert(cur, resultType);
        Expression cond = nullChecks.Aggregate(Expression.OrElse);
        return Expression.Condition(cond, Expression.Default(resultType), lifted);
    }

    private static string BuildNullGuardCondition(ResolvedJoinPath resolved)
    {
        List<string> checks = new();

        if (resolved.SourceCanBeNull)
        {
            checks.Add($"{resolved.CarrierPrefix} == null");
        }

        string[] segments = resolved.RelativePath.Split('.');
        Type currentType = resolved.OwnerType;
        string pathSoFar = resolved.CarrierPrefix;

        for (int i = 0; i < segments.Length - 1; i++)
        {
            PropertyInfo prop = CacheReflection.FindProperty(currentType, segments[i])!;
            currentType = prop.PropertyType;
            pathSoFar = $"{pathSoFar}.{segments[i]}";

            if (!currentType.IsValueType || Nullable.GetUnderlyingType(currentType) is not null)
            {
                checks.Add($"{pathSoFar} == null");
            }
        }

        return string.Join(" || ", checks);
    }

    private static string BuildJoinedDynamicSelectString(
        List<string>? selects,
        JoinScope scope,
        bool isInMemory,
        RowShape rootRows,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides)
    {
        string rootPrefix = scope.GetCarrierPrefix(null);

        if (selects is null)
        {
            List<string> defaultParts = new();

            foreach (string member in rootRows.DefaultMembers(scope.RootType))
            {
                defaultParts.Add($"{rootPrefix}.{member} as {member}");
            }

            foreach (JoinScopeEntry entry in scope.Entries)
            {
                string joinPrefix = scope.GetCarrierPrefix(entry.Index);
                defaultParts.Add($"{joinPrefix} as {entry.Alias}");
            }

            return $"new({string.Join(", ", defaultParts)})";
        }

        if (selects.Count == 0)
        {
            throw new LogicException(ErrorCode.MustHaveFields);
        }

        RequestShape.Names(selects);

        List<string> rootTerminals = new();
        List<(string fullPath, string remaining)> rootNested = new();
        HashSet<string> rootNestedTopSegments = new(StringComparer.Ordinal);

        List<JoinScopeEntry> aliasOrder = new();
        Dictionary<int, (bool WholeRequested, List<string> SubFields)> joinedSelections = new();

        for (int i = 0; i < selects.Count; i++)
        {
            ResolvedJoinPath resolved = scope.ResolvePath(selects[i], allowWholeAlias: true);
            selects[i] = resolved.NormalizedCallerPath;

            if (resolved.Join is null)
            {
                int dot = resolved.RelativePath.IndexOf('.');

                if (dot == -1)
                {
                    if (!rootTerminals.Contains(resolved.RelativePath, StringComparer.Ordinal))
                    {
                        rootTerminals.Add(resolved.RelativePath);
                    }
                }
                else
                {
                    rootNestedTopSegments.Add(resolved.RelativePath[..dot]);
                    rootNested.Add(($"{rootPrefix}.{resolved.RelativePath}", resolved.RelativePath));
                }
            }
            else
            {
                int idx = resolved.Join.Index;

                if (!joinedSelections.TryGetValue(idx, out (bool WholeRequested, List<string> SubFields) bucket))
                {
                    bucket = (false, new List<string>());
                    joinedSelections[idx] = bucket;
                    aliasOrder.Add(resolved.Join);
                }

                if (resolved.IsWholeAlias)
                {
                    joinedSelections[idx] = (true, bucket.SubFields);
                }
                else if (!bucket.SubFields.Contains(resolved.RelativePath, StringComparer.Ordinal))
                {
                    bucket.SubFields.Add(resolved.RelativePath);
                }
            }
        }

        List<string> parts = new();

        foreach (string rootProp in rootTerminals)
        {
            if (rootNestedTopSegments.Contains(rootProp))
            {
                continue;
            }

            parts.Add($"{rootPrefix}.{rootProp} as {rootProp}");
        }

        if (rootNested.Count > 0)
        {
            parts.Add(Converter.BuildDynamicSelectStringCore(
                rootNested,
                scope.RootType,
                isRoot: true,
                lambdaPrefix: null,
                lambdaDepth: 0,
                nullPropagateReferences: isInMemory,
                useCastForNullableValues: !isInMemory));
        }

        foreach (JoinScopeEntry entry in aliasOrder)
        {
            (bool whole, List<string> subFields) = joinedSelections[entry.Index];
            string joinPrefix = scope.GetCarrierPrefix(entry.Index);

            if (subFields.Count == 0 && whole)
            {
                parts.Add($"{joinPrefix} as {entry.Alias}");
                continue;
            }

            var pairs = subFields
                .Select(rel => (fullPath: $"{joinPrefix}.{rel}", remaining: rel))
                .ToList();

            IQueryable? effectiveSource = sourceOverrides is not null && sourceOverrides.TryGetValue(entry.Index, out IQueryable? ov)
                ? ov
                : entry.Source;

            bool canTestObjectNull = entry.CanBeNull
                && (isInMemory
                    || (effectiveSource is not null
                        && !QueryRoot.Reshapes(effectiveSource.Expression)
                        && QueryRoot.EntityType(effectiveSource.Expression, entry.TargetType)?.FindPrimaryKey() is not null));

            string innerBody = Converter.BuildDynamicSelectStringCore(
                pairs,
                entry.TargetType,
                isRoot: false,
                lambdaPrefix: null,
                lambdaDepth: 0,
                nullPropagateReferences: isInMemory && entry.CanBeNull && !canTestObjectNull,
                useCastForNullableValues: !isInMemory);

            parts.Add(canTestObjectNull
                ? $"iif({joinPrefix} == null, null, new({innerBody})) as {entry.Alias}"
                : $"new({innerBody}) as {entry.Alias}");
        }

        return $"new({string.Join(", ", parts)})";
    }

    private static (string GroupByString, string SelectString, Dictionary<string, Type?> AliasTypes)
        ValidateSummaryAndBuildGroupStrings(Summary summary, JoinScope scope, bool isInMemory)
    {
        GroupBy groupBy = summary.GroupBy ?? throw new LogicException(ErrorCode.GroupByMustHaveFields);
        groupBy.Fields ??= new List<string>();
        groupBy.AggregateBy ??= new List<AggregateBy>();

        if (groupBy.Fields.Count == 0)
        {
            throw new LogicException(ErrorCode.GroupByMustHaveFields);
        }

        List<string> normalizedFields = new(groupBy.Fields.Count);
        List<ResolvedJoinPath> resolvedGroupFields = new(groupBy.Fields.Count);
        HashSet<string> seenFields = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenOutputColumns = new(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < groupBy.Fields.Count; i++)
        {
            string raw = groupBy.Fields[i];

            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new LogicException(ErrorCode.InvalidField);
            }

            ResolvedJoinPath resolved = scope.ResolvePath(raw, allowWholeAlias: false);
            string outputCol = resolved.NormalizedCallerPath.Replace(".", string.Empty);

            if (!seenFields.Add(resolved.NormalizedCallerPath) || !seenOutputColumns.Add(outputCol))
            {
                throw new LogicException(ErrorCode.GroupByFieldsMustBeUnique);
            }

            if (CacheReflection.IsCollectionType(resolved.FieldType))
            {
                throw new LogicException(ErrorCode.GroupByFieldCannotBeCollection);
            }

            if (!CacheReflection.IsSimpleType(resolved.FieldType))
            {
                throw new LogicException(ErrorCode.GroupByFieldCannotBeComplexType);
            }

            normalizedFields.Add(resolved.NormalizedCallerPath);
            resolvedGroupFields.Add(resolved);
        }

        groupBy.Fields = normalizedFields;

        Dictionary<string, Type?> aliasTypes = new(StringComparer.OrdinalIgnoreCase);
        List<(AggregateBy Aggregate, ResolvedJoinPath? ResolvedField)> resolvedAggregates = new(groupBy.AggregateBy.Count);

        if (groupBy.AggregateBy.Count > 0)
        {
            HashSet<string> aliasSet = new(StringComparer.OrdinalIgnoreCase);

            foreach (AggregateBy aggregate in groupBy.AggregateBy)
            {
                if (!Validator.IsIdentifier(aggregate.Alias))
                {
                    throw new LogicException(ErrorCode.InvalidAlias);
                }

                if (string.IsNullOrWhiteSpace(aggregate.Field) && aggregate.Aggregator != Aggregator.Count)
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                ResolvedJoinPath? resolvedAgg = null;

                if (!string.IsNullOrWhiteSpace(aggregate.Field))
                {
                    resolvedAgg = scope.ResolvePath(
                        aggregate.Field, allowWholeAlias: false, ofRoot: aggregate is GroupFloor.SizeColumn { OfRoot: true });
                    aggregate.Field = resolvedAgg.NormalizedCallerPath;

                    if (CacheReflection.IsCollectionType(resolvedAgg.FieldType))
                    {
                        throw new LogicException(ErrorCode.AggregationFieldCannotBeCollection);
                    }

                    // The group floor counts a source by its key, which may be a value object of the host's own.
                    if (!CacheReflection.IsSimpleType(resolvedAgg.FieldType) && aggregate is not GroupFloor.SizeColumn)
                    {
                        throw new LogicException(ErrorCode.AggregationFieldMustBeSimpleType);
                    }

                    Validator.ValidateAggregatorForType(aggregate.Aggregator, resolvedAgg.FieldType);
                }
                else
                {
                    Validator.ValidateAggregatorForType(aggregate.Aggregator, null);
                }

                if (seenFields.Contains(aggregate.Alias!) || seenOutputColumns.Contains(aggregate.Alias!))
                {
                    throw new LogicException(ErrorCode.AggregationAliasCannotBeGroupByField(aggregate.Alias!));
                }

                if (!aliasSet.Add(aggregate.Alias!))
                {
                    throw new LogicException(ErrorCode.AggregationAliasesMustBeUnique);
                }

                Type? resultType = resolvedAgg is not null
                    && aggregate.Aggregator is Aggregator.Minimum or Aggregator.Maximum or Aggregator.FirstOrDefault or Aggregator.LastOrDefault
                    ? resolvedAgg.FieldType
                    : null;

                aliasTypes[aggregate.Alias!] = resultType;
                resolvedAggregates.Add((aggregate, resolvedAgg));
            }
        }

        // Validate Orders against GroupBy fields (both dotted and dot-stripped) and AggregateBy aliases.
        if (summary.Orders is { Count: > 0 })
        {
            HashSet<string> validOrderFields = new(StringComparer.OrdinalIgnoreCase);

            foreach (string f in groupBy.Fields)
            {
                validOrderFields.Add(f);
                validOrderFields.Add(f.Replace(".", string.Empty));
            }

            foreach (string alias in aliasTypes.Keys)
            {
                validOrderFields.Add(alias);
            }

            foreach (OrderBy order in summary.Orders)
            {
                if (string.IsNullOrWhiteSpace(order.Field))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                if (!validOrderFields.Contains(order.Field))
                {
                    throw new LogicException(ErrorCode.SummaryOrderFieldMustExistInGroupByOrAggregate(order.Field));
                }
            }
        }

        summary.Page?.Validate<object>();

        if (summary.Having is not null)
        {
            Validator.ValidateHavingConditionGroup(summary.Having, aliasTypes);
        }

        // Build collision-free GroupBy key selector and Select projection.
        List<string> keyParts = new(resolvedGroupFields.Count);
        List<string> selectParts = new(resolvedGroupFields.Count + resolvedAggregates.Count);

        for (int i = 0; i < resolvedGroupFields.Count; i++)
        {
            ResolvedJoinPath gf = resolvedGroupFields[i];
            string keyExpr = WrapWithNullPropagationIfNeeded(gf, isInMemory, forAggregate: false);
            string internalKeyName = $"__k{i}";
            string outputAlias = gf.NormalizedCallerPath.Replace(".", string.Empty);

            keyParts.Add($"{keyExpr} as {internalKeyName}");
            selectParts.Add($"Key.{internalKeyName} as {outputAlias}");
        }

        string groupByString = $"new ({string.Join(", ", keyParts)})";

        foreach ((AggregateBy aggregate, ResolvedJoinPath? rf) in resolvedAggregates)
        {
            string? fieldExpr = rf is null ? null : WrapWithNullPropagationIfNeeded(rf, isInMemory, forAggregate: true);

            string aggExpr = aggregate.Aggregator switch
            {
                Aggregator.Count => "Count()",


                // SQL leaves NULL out of COUNT(DISTINCT) and LINQ to objects counts it, so over rows in memory a
                // floor would take an unmatched left join for one more record.
                Aggregator.CountDistinct when isInMemory && aggregate is GroupFloor.SizeColumn =>
                    $"Select({fieldExpr}).Where($ != null).Distinct().Count()",
                Aggregator.CountDistinct => $"Select({fieldExpr}).Distinct().Count()",
                Aggregator.Sumation => $"Sum({fieldExpr})",
                Aggregator.Average => $"Average({fieldExpr})",
                Aggregator.Minimum => $"Min({fieldExpr})",
                Aggregator.Maximum => $"Max({fieldExpr})",
                Aggregator.FirstOrDefault => $"Select({fieldExpr}).OrderBy($).FirstOrDefault()",
                Aggregator.LastOrDefault => $"Select({fieldExpr}).OrderByDescending($).FirstOrDefault()",
                _ => throw new LogicException(ErrorCode.UnsupportedAggregatorForType(aggregate.Aggregator.ToString(), "Unknown"))
            };

            selectParts.Add($"{aggExpr} as {aggregate.Alias}");
        }

        string selectString = $"new ({string.Join(", ", selectParts)})";

        return (groupByString, selectString, aliasTypes);
    }

    private static string WrapWithNullPropagationIfNeeded(ResolvedJoinPath path, bool isInMemory, bool forAggregate)
    {
        bool nonNullableValueType = path.FieldType.IsValueType && Nullable.GetUnderlyingType(path.FieldType) is null;

        if (isInMemory)
        {
            string guard = BuildNullGuardCondition(path);

            if (!string.IsNullOrEmpty(guard))
            {
                return $"({guard} ? null : {path.CarrierPath})";
            }

            return nonNullableValueType && forAggregate
                ? $"(true ? {path.CarrierPath} : null)"
                : path.CarrierPath;
        }

        // EF Core SQL translation: never test carrier != null (which breaks GroupBy aggregate translation);
        // lift non-nullable value types over nullable sources or intermediate navigations to Nullable<T> so SQL NULL shapes cleanly.
        if (nonNullableValueType && (path.SourceCanBeNull || path.RelativePath.Contains('.') || forAggregate))
        {
            return $"(true ? {path.CarrierPath} : null)";
        }

        return path.CarrierPath;
    }

    private static string BuildSummaryOrdersString(List<OrderBy> orders) =>
        string.Join(",", orders
            .OrderBy(x => x.Sort)
            .Select(x => $"{x.Field?.Replace(".", string.Empty)} {(x.Direction == Direction.Ascending ? "asc" : "desc")}"));

    private static int PageCount(int totalCount, int pageSize) =>
        pageSize == 0
            ? (totalCount == 0 ? 0 : 1)
            : (int)Math.Ceiling((double)totalCount / pageSize);

    private static int Offset(PageBy page) =>
        (int)Math.Min((long)(page.PageNumber - 1) * page.PageSize, int.MaxValue);
}
