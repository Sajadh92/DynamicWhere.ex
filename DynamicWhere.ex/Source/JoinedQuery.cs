using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Source;

namespace DynamicWhere.ex.Source;

/// <summary>
/// A query joined to other sources, built clause by clause and run as one request when the chain ends.
/// </summary>
/// <typeparam name="T">The root entity type.</typeparam>
/// <remarks>
/// Returned by <see cref="Extension.Join{T}(IQueryable{T}, JoinBy, IReadOnlyDictionary{string, IQueryable})"/>.
/// After a join a row is an internal carrier, so there is no <see cref="IQueryable{T}"/> that still knows the
/// aliases, and this type is not one. It records each clause, and the method that ends the chain runs them as the
/// <see cref="Filter"/> or <see cref="Summary"/> carrying the same joins would run: the same meaning, the same
/// SQL. <see cref="SelectRoot"/> is the way back to plain LINQ.
/// <para>
/// A clause is checked where it is written, as on a plain query: an unknown field, alias or target, a bad page or a
/// bad join is refused by the call that names it.
/// </para>
/// <para>
/// Immutable. Each clause returns a new joined query, everything it is given is copied when it is called, and
/// nothing the caller hands over is modified, so one joined query can end more than once: a list and a summary of
/// the same rows, for instance.
/// </para>
/// <para>
/// <c>Page</c> is the last clause. A clause after it is refused with
/// <see cref="ErrorCode.JoinedQueryAlreadyPaged"/>: on a plain query <c>Page(...).Where(...)</c> filters the page,
/// and a recorded chain would apply the condition before it.
/// </para>
/// </remarks>
public sealed class JoinedQuery<T> where T : class
{
    private readonly IQueryable<T> _query;
    private readonly JoinedRequest _request;
    private readonly JoinScope _scope;

    private JoinedQuery(IQueryable<T> query, JoinedRequest request, JoinScope scope)
    {
        _query = query;
        _request = request;
        _scope = scope;
    }

    /// <summary>Starts a chain from the joins of the first <c>Join</c> call.</summary>
    internal static JoinedQuery<T> Start(
        IQueryable<T> query, List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        JoinedRequest request = JoinedRequest.Of(joins, joinSources);

        return new JoinedQuery<T>(query, request, Scope(query, request));
    }

    // Direct entry points for Filter/Summary overloads carrying joinSources:
    // keep JoinedQuery<T> as the sole caller of JoinQueryEngine without cloning or double-validating clauses.
    internal static IQueryable<T> FilterDirect(
        IQueryable<T> query, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources) =>
        JoinQueryEngine.FilterTyped(query, filter, joinSources);

    internal static IQueryable FilterDynamicDirect(
        IQueryable<T> query, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources) =>
        JoinQueryEngine.FilterDynamic(query, filter, joinSources);

    internal static FilterResult<T> ToListDirect(
        IQueryable<T> query, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources, bool getQueryString) =>
        JoinQueryEngine.ToListTyped(query, filter, joinSources, getQueryString);

    internal static Task<FilterResult<T>> ToListAsyncDirect(
        IQueryable<T> query, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources, bool getQueryString, CancellationToken cancellationToken) =>
        JoinQueryEngine.ToListTypedAsync(query, filter, joinSources, getQueryString, cancellationToken);

    internal static FilterResult<dynamic> ToListDynamicDirect(
        IQueryable<T> query, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources, bool getQueryString) =>
        JoinQueryEngine.ToListDynamic(query, filter, joinSources, getQueryString);

    internal static Task<FilterResult<dynamic>> ToListDynamicAsyncDirect(
        IQueryable<T> query, Filter filter, IReadOnlyDictionary<string, IQueryable> joinSources, bool getQueryString, CancellationToken cancellationToken) =>
        JoinQueryEngine.ToListDynamicAsync(query, filter, joinSources, getQueryString, cancellationToken);

    internal static IQueryable SummaryDirect(
        IQueryable<T> query, Summary summary, IReadOnlyDictionary<string, IQueryable> joinSources) =>
        JoinQueryEngine.SummaryQuery(query, summary, joinSources);

    internal static SummaryResult ToListSummaryDirect(
        IQueryable<T> query, Summary summary, IReadOnlyDictionary<string, IQueryable> joinSources, bool getQueryString) =>
        JoinQueryEngine.ToListSummary(query, summary, joinSources, getQueryString);

    internal static Task<SummaryResult> ToListSummaryAsyncDirect(
        IQueryable<T> query, Summary summary, IReadOnlyDictionary<string, IQueryable> joinSources, bool getQueryString, CancellationToken cancellationToken) =>
        JoinQueryEngine.ToListSummaryAsync(query, summary, joinSources, getQueryString, cancellationToken);

    /// <summary>
    /// Validates every join so far as the request will, and refuses a joined type that requires a policy context.
    /// </summary>
    private static JoinScope Scope(IQueryable<T> query, JoinedRequest request)
    {
        PolicyScope.Require<T>();

        return JoinQueryEngine.BuildAndRequireScope(typeof(T), query, request.CopyJoins(), request.Sources);
    }

    // ------------------------------------------------------------------ clauses

    /// <summary>Joins one more source, after the joins already made.</summary>
    /// <param name="join">The join. Its <see cref="JoinBy.Sort"/> orders it among the joins of this call only.</param>
    /// <param name="joinSources">The sources the join may name, keyed by target name. Only its own target is read.</param>
    /// <returns>A joined query carrying the new join.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="join"/> or <paramref name="joinSources"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when the join is invalid or names a target the sources do not hold, or when its
    /// target names a different query than another join of the chain took for it.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown when the joined type requires a policy context and none is in force.
    /// </exception>
    public JoinedQuery<T> Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        if (join is null)
        {
            throw new ArgumentNullException(nameof(join));
        }

        return Join(new List<JoinBy> { join }, joinSources);
    }

    /// <summary>Joins more sources, after the joins already made.</summary>
    /// <param name="joins">
    /// The joins, in the order of their <see cref="JoinBy.Sort"/> values. They follow the joins already made whatever
    /// those values are, and may name their aliases.
    /// </param>
    /// <param name="joinSources">The sources the joins may name, keyed by target name. Only their own targets are read.</param>
    /// <returns>A joined query carrying the new joins.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="joins"/> or <paramref name="joinSources"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when a join is invalid or names a target the sources do not hold, or when a
    /// target names a different query than another join of the chain took for it.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown when a joined type requires a policy context and none is in force.
    /// </exception>
    public JoinedQuery<T> Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        if (joins is null)
        {
            throw new ArgumentNullException(nameof(joins));
        }

        if (joinSources is null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        JoinedRequest request = _request.Join(joins, joinSources);

        return new JoinedQuery<T>(_query, request, Scope(_query, request));
    }

    /// <summary>Filters by one condition, on the root or on a joined alias.</summary>
    /// <param name="condition">The condition. Combined with the conditions already given by AND.</param>
    /// <returns>A joined query carrying the condition.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="condition"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when the condition is invalid.</exception>
    public JoinedQuery<T> Where(Condition condition)
    {
        if (condition is null)
        {
            throw new ArgumentNullException(nameof(condition));
        }

        return Where(new ConditionGroup { Conditions = new List<Condition> { condition } });
    }

    /// <summary>Filters by a group of conditions, on the root or on the joined aliases.</summary>
    /// <param name="group">
    /// The group. Combined with the conditions already given by AND, without nesting a group whose own connector is
    /// AND, so a chain of <c>Where</c> calls grows no deeper.
    /// </param>
    /// <returns>A joined query carrying the conditions.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when a condition is invalid.</exception>
    public JoinedQuery<T> Where(ConditionGroup group)
    {
        if (group is null)
        {
            throw new ArgumentNullException(nameof(group));
        }

        JoinedRequest request = _request.Where(group);

        JoinQueryEngine.CheckWhere(_query, group, _scope);

        return new JoinedQuery<T>(_query, request, _scope);
    }

    /// <summary>Orders by one field, on the root or on a joined alias.</summary>
    /// <param name="order">The order. Replaces the orders already given, as a later <c>Order</c> does on a plain query.</param>
    /// <returns>A joined query carrying the order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="order"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when the order is invalid.</exception>
    public JoinedQuery<T> Order(OrderBy order)
    {
        if (order is null)
        {
            throw new ArgumentNullException(nameof(order));
        }

        return Order(new List<OrderBy> { order });
    }

    /// <summary>Orders by several fields, on the root or on the joined aliases.</summary>
    /// <param name="orders">
    /// The orders, applied by their <see cref="OrderBy.Sort"/> values. They replace the orders already given; an empty
    /// list changes nothing.
    /// </param>
    /// <returns>A joined query carrying the orders.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="orders"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when an order is invalid.</exception>
    public JoinedQuery<T> Order(List<OrderBy> orders)
    {
        if (orders is null)
        {
            throw new ArgumentNullException(nameof(orders));
        }

        JoinedRequest request = _request.Order(orders);

        JoinQueryEngine.CheckOrders(_query, orders, _scope);

        return new JoinedQuery<T>(_query, request, _scope);
    }

    /// <summary>Takes one page of the joined rows. The last clause of the chain.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A joined query carrying the page, which takes a projection and no other clause.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after another <see cref="Page"/>, or when the page number or size is invalid.</exception>
    public JoinedQuery<T> Page(PageBy page)
    {
        if (page is null)
        {
            throw new ArgumentNullException(nameof(page));
        }

        JoinedRequest request = _request.Page(page);

        page.Clone().Validate<T>();

        return new JoinedQuery<T>(_query, request, _scope);
    }

    // ------------------------------------------------------------------ composable endings

    /// <summary>
    /// Ends the chain with the whole root entities the joins and conditions keep, as a plain query to go on composing.
    /// </summary>
    /// <returns>The root rows, filtered, ordered and paged as the chain says.</returns>
    /// <remarks>The same query <c>Filter(filter, joinSources)</c> returns for the request with no projection.</remarks>
    /// <exception cref="LogicException">Thrown when the request is invalid.</exception>
    public IQueryable<T> SelectRoot() =>
        JoinQueryEngine.FilterTyped(_query, _request.ToFilter(new Filter()), _request.Sources);

    /// <summary>Ends the chain with the named fields of the root entities.</summary>
    /// <param name="fields">Root fields only: a typed row has nowhere to put a joined one.</param>
    /// <returns>The root rows with only <paramref name="fields"/> filled in.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when a field is empty, unknown or joined, or the request is invalid.</exception>
    public IQueryable<T> Select(List<string> fields)
    {
        if (fields is null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        return JoinQueryEngine.FilterTyped(_query, _request.ToFilter(new Filter { Selects = fields }), _request.Sources);
    }

    /// <summary>Ends the chain with the named fields of the root and the joined aliases, as dynamic objects.</summary>
    /// <param name="fields">Root fields, joined fields such as <c>alias.Field</c>, or a whole alias.</param>
    /// <returns>A dynamic query, one object per joined row.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when a field is empty or unknown, or the request is invalid.</exception>
    public IQueryable SelectDynamic(List<string> fields)
    {
        if (fields is null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        return JoinQueryEngine.FilterDynamic(_query, _request.ToFilter(new Filter { Selects = fields }), _request.Sources);
    }

    /// <summary>Ends the chain by grouping the joined rows and aggregating them.</summary>
    /// <param name="groupBy">The grouping fields and aggregates, on the root or on the joined aliases.</param>
    /// <returns>A dynamic query, one object per group.</returns>
    /// <remarks>The orders given to the chain are left out: they order rows, and a grouping has none.</remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="groupBy"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when the grouping or the request is invalid.</exception>
    public IQueryable Group(GroupBy groupBy)
    {
        if (groupBy is null)
        {
            throw new ArgumentNullException(nameof(groupBy));
        }

        return JoinQueryEngine.SummaryQuery(_query, _request.ToSummary(new Summary { GroupBy = groupBy }), _request.Sources);
    }

    /// <summary>Ends the chain with a filter, returning the root entities without running the query.</summary>
    /// <param name="filter">
    /// The filter. Its conditions are combined with the chain's by AND, its orders and page replace the chain's when it
    /// has them, and its projection names root fields. It carries no joins. Never modified.
    /// </param>
    /// <returns>The root rows of the combined request.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown when the filter carries joins, brings a condition, an order or a page after <see cref="Page"/>, or the
    /// request is invalid.
    /// </exception>
    public IQueryable<T> Filter(Filter filter)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return JoinQueryEngine.FilterTyped(_query, _request.ToFilter(filter), _request.Sources);
    }

    /// <summary>Ends the chain with a filter, returning dynamic objects without running the query.</summary>
    /// <param name="filter">
    /// The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Its projection
    /// may name joined fields. Never modified.
    /// </param>
    /// <returns>A dynamic query, one object per joined row.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown when the filter carries joins, brings a condition, an order or a page after <see cref="Page"/>, or the
    /// request is invalid.
    /// </exception>
    public IQueryable FilterDynamic(Filter filter)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return JoinQueryEngine.FilterDynamic(_query, _request.ToFilter(filter), _request.Sources);
    }

    /// <summary>Ends the chain with a summary, returning the groups without running the query.</summary>
    /// <param name="summary">
    /// The summary. Its conditions are combined with the chain's by AND; the chain's orders are left out, since they
    /// order rows and a summary orders groups. It carries no joins. Never modified.
    /// </param>
    /// <returns>A dynamic query, one object per group.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when the summary carries joins, or when the request is invalid.
    /// </exception>
    public IQueryable Summary(Summary summary)
    {
        if (summary is null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        return JoinQueryEngine.SummaryQuery(_query, _request.ToSummary(summary), _request.Sources);
    }

    // ------------------------------------------------------------------ terminal, filter

    /// <summary>Ends the chain with a filter and returns the matching page of root entities.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown when the filter carries joins, brings a condition, an order or a page after <see cref="Page"/>, or the
    /// request is invalid.
    /// </exception>
    public FilterResult<T> ToList(Filter filter, bool getQueryString = false)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return JoinQueryEngine.ToListTyped(_query, _request.ToFilter(filter), _request.Sources, getQueryString);
    }

    /// <summary>Ends the chain with a filter and returns the matching page of root entities asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    public Task<FilterResult<T>> ToListAsync(Filter filter, bool getQueryString = false) =>
        ToListAsync(filter, getQueryString, CancellationToken.None);

    /// <summary>Ends the chain with a filter and returns the matching page of root entities asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<T>> ToListAsync(Filter filter, CancellationToken cancellationToken) =>
        ToListAsync(filter, false, cancellationToken);

    /// <summary>Ends the chain with a filter and returns the matching page of root entities asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<T>> ToListAsync(Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return await JoinQueryEngine.ToListTypedAsync(
            _query, _request.ToFilter(filter), _request.Sources, getQueryString, cancellationToken);
    }

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    public FilterResult<dynamic> ToListDynamic(Filter filter, bool getQueryString = false)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return JoinQueryEngine.ToListDynamic(_query, _request.ToFilter(filter), _request.Sources, getQueryString);
    }

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, bool getQueryString = false) =>
        ToListAsyncDynamic(filter, getQueryString, CancellationToken.None);

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken) =>
        ToListAsyncDynamic(filter, false, cancellationToken);

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, with the total count of the joined rows.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return await JoinQueryEngine.ToListDynamicAsync(
            _query, _request.ToFilter(filter), _request.Sources, getQueryString, cancellationToken);
    }

    // ------------------------------------------------------------------ terminal, summary

    /// <summary>Ends the chain with a summary and returns the grouped page.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page of groups, with the total count of groups.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when the summary carries joins, or when the request is invalid.
    /// </exception>
    public SummaryResult ToList(Summary summary, bool getQueryString = false)
    {
        if (summary is null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        return JoinQueryEngine.ToListSummary(_query, _request.ToSummary(summary), _request.Sources, getQueryString);
    }

    /// <summary>Ends the chain with a summary and returns the grouped page asynchronously.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page of groups, with the total count of groups.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the summary cannot end this chain, or the request is invalid.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString = false) =>
        ToListAsync(summary, getQueryString, CancellationToken.None);

    /// <summary>Ends the chain with a summary and returns the grouped page asynchronously.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page of groups, with the total count of groups.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the summary cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, CancellationToken cancellationToken) =>
        ToListAsync(summary, false, cancellationToken);

    /// <summary>Ends the chain with a summary and returns the grouped page asynchronously.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page of groups, with the total count of groups.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the summary cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString, CancellationToken cancellationToken)
    {
        if (summary is null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        return await JoinQueryEngine.ToListSummaryAsync(
            _query, _request.ToSummary(summary), _request.Sources, getQueryString, cancellationToken);
    }
}
