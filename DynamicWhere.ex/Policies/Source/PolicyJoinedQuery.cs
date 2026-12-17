using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Source;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// A guarded query joined to other sources, built clause by clause and judged as one request when the chain ends.
/// </summary>
/// <typeparam name="T">The root entity type.</typeparam>
/// <remarks>
/// Returned by <see cref="PolicyQueryable{T}.Join(JoinBy, IReadOnlyDictionary{string, IQueryable})"/>, and the guarded
/// counterpart of <see cref="JoinedQuery{T}"/>, method for method. It records each clause, and the method that ends
/// the chain hands the request they add up to, a <see cref="Filter"/> or a <see cref="Summary"/> carrying the joins,
/// to the joined methods of the handle it came from. So the policy judges the whole request once, through the code
/// that judges the same request sent as a filter: forced predicates, masks, join keys, cardinality, caps, the group
/// floor and the audit.
/// <para>
/// When a clause is recorded, only its arguments and its shape are checked. Names, types and permissions are judged
/// when the chain ends, so nothing is refused, traced or audited twice, and no early check tells a caller under the
/// strict tier what a field is before the policy has decided whether they may know.
/// </para>
/// <para>
/// Immutable, and <c>Page</c> is the last clause, for the reasons <see cref="JoinedQuery{T}"/> gives.
/// </para>
/// </remarks>
public sealed class PolicyJoinedQuery<T> where T : class
{
    private readonly PolicyQueryable<T> _handle;
    private readonly JoinedRequest _request;

    internal PolicyJoinedQuery(PolicyQueryable<T> handle, JoinedRequest request)
    {
        _handle = handle;
        _request = request;
    }

    /// <summary>
    /// What the policy did to the most recent call on the handle this chain came from.
    /// </summary>
    /// <remarks>
    /// The handle's own <see cref="PolicyQueryable{T}.LastTrace"/>. Recording a clause decides nothing, so it is set
    /// by the method that ends the chain, and a composable ending, which returns a query with nowhere to carry the
    /// record, is read here.
    /// </remarks>
    public PolicyTrace? LastTrace => _handle.LastTrace;

    // ------------------------------------------------------------------ clauses

    /// <summary>Joins one more source, after the joins already made.</summary>
    /// <param name="join">The join. Its <see cref="JoinBy.Sort"/> orders it among the joins of this call only.</param>
    /// <param name="joinSources">The sources the join may name, keyed by target name. Only its own target is read.</param>
    /// <returns>A joined query carrying the new join.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="join"/> or <paramref name="joinSources"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when the join is of no known type, or when its target names a different query
    /// than another join of the chain took for it.
    /// </exception>
    public PolicyJoinedQuery<T> Join(JoinBy join, IReadOnlyDictionary<string, IQueryable> joinSources)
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
    /// Thrown after <see cref="Page"/>, when the list holds a null entry or a join of no known type, or when a target
    /// names a different query than another join of the chain took for it.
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

        return new PolicyJoinedQuery<T>(_handle, _request.Join(joins, joinSources));
    }

    /// <summary>Filters by one condition, on the root or on a joined alias.</summary>
    /// <param name="condition">The condition. Combined with the conditions already given by AND.</param>
    /// <returns>A joined query carrying the condition.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="condition"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>.</exception>
    public PolicyJoinedQuery<T> Where(Condition condition)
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
    /// AND, so a chain of <c>Where</c> calls grows no deeper against <c>DwCaps.MaxConditionDepth</c>.
    /// </param>
    /// <returns>A joined query carrying the conditions.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when the group holds a null entry.</exception>
    public PolicyJoinedQuery<T> Where(ConditionGroup group)
    {
        if (group is null)
        {
            throw new ArgumentNullException(nameof(group));
        }

        return new PolicyJoinedQuery<T>(_handle, _request.Where(group));
    }

    /// <summary>Orders by one field, on the root or on a joined alias.</summary>
    /// <param name="order">The order. Replaces the orders already given, as a later <c>Order</c> does on a plain query.</param>
    /// <returns>A joined query carrying the order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="order"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>.</exception>
    public PolicyJoinedQuery<T> Order(OrderBy order)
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
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when the list holds a null entry.</exception>
    public PolicyJoinedQuery<T> Order(List<OrderBy> orders)
    {
        if (orders is null)
        {
            throw new ArgumentNullException(nameof(orders));
        }

        return new PolicyJoinedQuery<T>(_handle, _request.Order(orders));
    }

    /// <summary>Takes one page of the joined rows. The last clause of the chain.</summary>
    /// <param name="page">The page, held to the configured caps when the chain ends.</param>
    /// <returns>A joined query carrying the page, which takes a projection and no other clause.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after another <see cref="Page"/>.</exception>
    public PolicyJoinedQuery<T> Page(PageBy page)
    {
        if (page is null)
        {
            throw new ArgumentNullException(nameof(page));
        }

        return new PolicyJoinedQuery<T>(_handle, _request.Page(page));
    }

    // ------------------------------------------------------------------ composable endings

    /// <summary>
    /// Ends the chain with the whole root entities the joins and conditions keep, as a guarded handle to go on
    /// composing.
    /// </summary>
    /// <returns>A handle over the root rows, filtered, ordered and paged as the chain says.</returns>
    /// <remarks>
    /// Runs as <see cref="PolicyQueryable{T}.Filter(Filter, IReadOnlyDictionary{string, IQueryable})"/> with no
    /// projection, so a chain with no <c>Page</c> takes the default page, <c>DwCaps.DefaultPageSize</c>, when the
    /// deployment sets one.
    /// </remarks>
    /// <exception cref="LogicException">Thrown when the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public PolicyQueryable<T> SelectRoot() =>
        _handle.Filter(_request.ToFilter(new Filter()), _request.Sources);

    /// <summary>Ends the chain with the allowed subset of the named fields of the root entities.</summary>
    /// <param name="fields">Root fields only: a typed row has nowhere to put a joined one.</param>
    /// <returns>A handle over the root rows with only the allowed fields filled in.</returns>
    /// <remarks>
    /// Runs as <see cref="PolicyQueryable{T}.Filter(Filter, IReadOnlyDictionary{string, IQueryable})"/>, so a chain with
    /// no <c>Page</c> takes the default page, <c>DwCaps.DefaultPageSize</c>, when the deployment sets one.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when a field is joined, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses every field, or part of the request.</exception>
    public PolicyQueryable<T> Select(List<string> fields)
    {
        if (fields is null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        return _handle.Filter(_request.ToFilter(new Filter { Selects = fields }), _request.Sources);
    }

    /// <summary>Ends the chain with the allowed subset of the named fields of the root and the aliases, as dynamic objects.</summary>
    /// <param name="fields">Root fields, joined fields such as <c>alias.Field</c>, or a whole alias.</param>
    /// <returns>A dynamic query the caller runs, one object per joined row.</returns>
    /// <remarks>
    /// Runs as <see cref="PolicyQueryable{T}.FilterDynamic(Filter, IReadOnlyDictionary{string, IQueryable})"/>, so a
    /// chain with no <c>Page</c> takes the default page, <c>DwCaps.DefaultPageSize</c>, when the deployment sets one.
    /// A type whose values are transformed on the way out is refused here: the library never sees the rows of a query
    /// its caller runs. <see cref="ToListDynamic(Filter, bool)"/> transforms them.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the request is invalid.</exception>
    /// <exception cref="PolicyException">
    /// Thrown when the policy refuses part of the request, or with
    /// <see cref="Enums.PolicyErrorCode.TransformRequiresMaterialization"/> when a value would be transformed.
    /// </exception>
    public IQueryable SelectDynamic(List<string> fields)
    {
        if (fields is null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        return _handle.FilterDynamic(
            _request.ToFilter(new Filter { Selects = fields }),
            _request.Sources,
            nameof(SelectDynamic),
            nameof(ToListDynamic));
    }

    /// <summary>Ends the chain by grouping the joined rows and aggregating them, unless the policy refuses a key or an aggregate.</summary>
    /// <param name="groupBy">The grouping fields and aggregates, on the root or on the joined aliases.</param>
    /// <returns>A dynamic query the caller runs, one object per group.</returns>
    /// <remarks>
    /// Runs through the summary pipeline, as <see cref="PolicyQueryable{T}.Group(GroupBy)"/> does, so the group floor
    /// holds and its own count is projected back out. It takes no page, not even the default one: the caller pages
    /// what comes back, or ends the chain with a <see cref="Summary"/>, which carries a page. The chain's orders are
    /// left out: they order rows, and a grouping has none.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="groupBy"/> is null.</exception>
    /// <exception cref="LogicException">Thrown after <see cref="Page"/>, or when the grouping or the request is invalid.</exception>
    /// <exception cref="PolicyException">
    /// Thrown when the policy refuses a key, an aggregate or part of the request, or with
    /// <see cref="Enums.PolicyErrorCode.TransformRequiresMaterialization"/> when a value would be transformed.
    /// </exception>
    public IQueryable Group(GroupBy groupBy)
    {
        if (groupBy is null)
        {
            throw new ArgumentNullException(nameof(groupBy));
        }

        return _handle.Group(_request.ToSummary(new Summary { GroupBy = groupBy }), _request.Sources);
    }

    /// <summary>Ends the chain with a filter, returning a guarded handle over the root entities without running the query.</summary>
    /// <param name="filter">
    /// The filter. Its conditions are combined with the chain's by AND, its orders and page replace the chain's when it
    /// has them, and its projection names root fields. It carries no joins. Never modified.
    /// </param>
    /// <returns>A handle over the root rows of the combined request.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown when the filter carries joins, brings a condition, an order or a page after <see cref="Page"/>, or the
    /// request is invalid.
    /// </exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public PolicyQueryable<T> Filter(Filter filter)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return _handle.Filter(_request.ToFilter(filter), _request.Sources);
    }

    /// <summary>Ends the chain with a filter, returning a dynamic query without running it.</summary>
    /// <param name="filter">
    /// The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Its projection
    /// may name joined fields. Never modified.
    /// </param>
    /// <returns>A dynamic query the caller runs, one object per joined row.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">
    /// Thrown when the policy refuses part of the request, or with
    /// <see cref="Enums.PolicyErrorCode.TransformRequiresMaterialization"/> when a value would be transformed.
    /// </exception>
    public IQueryable FilterDynamic(Filter filter)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return _handle.FilterDynamic(_request.ToFilter(filter), _request.Sources);
    }

    /// <summary>Ends the chain with a summary, returning the grouped query without running it.</summary>
    /// <param name="summary">
    /// The summary. Its conditions are combined with the chain's by AND; the chain's orders are left out, since they
    /// order rows and a summary orders groups. It carries no joins. Never modified.
    /// </param>
    /// <returns>A dynamic query the caller runs, one object per group.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when the summary carries joins, or when the request is invalid.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown when the policy refuses part of the request, or with
    /// <see cref="Enums.PolicyErrorCode.TransformRequiresMaterialization"/> when a value would be transformed.
    /// </exception>
    public IQueryable Summary(Summary summary)
    {
        if (summary is null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        return _handle.Summary(_request.ToSummary(summary), _request.Sources, nameof(Summary), "ToList(Summary)");
    }

    // ------------------------------------------------------------------ terminal, filter

    /// <summary>Ends the chain with a filter and returns the matching page of root entities.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public FilterResult<T> ToList(Filter filter, bool getQueryString = false)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return _handle.ToList(_request.ToFilter(filter), _request.Sources, getQueryString);
    }

    /// <summary>Ends the chain with a filter and returns the matching page of root entities asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public Task<FilterResult<T>> ToListAsync(Filter filter, bool getQueryString = false) =>
        ToListAsync(filter, getQueryString, CancellationToken.None);

    /// <summary>Ends the chain with a filter and returns the matching page of root entities asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<T>> ToListAsync(Filter filter, CancellationToken cancellationToken) =>
        ToListAsync(filter, false, cancellationToken);

    /// <summary>Ends the chain with a filter and returns the matching page of root entities asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="Filter(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<T>> ToListAsync(Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return await _handle.ToListAsync(_request.ToFilter(filter), _request.Sources, getQueryString, cancellationToken);
    }

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, transformed and renamed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public FilterResult<dynamic> ToListDynamic(Filter filter, bool getQueryString = false)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return _handle.ToListDynamic(_request.ToFilter(filter), _request.Sources, getQueryString);
    }

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page, transformed and renamed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, bool getQueryString = false) =>
        ToListAsyncDynamic(filter, getQueryString, CancellationToken.None);

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, transformed and renamed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<FilterResult<dynamic>> ToListAsyncDynamic(Filter filter, CancellationToken cancellationToken) =>
        ToListAsyncDynamic(filter, false, cancellationToken);

    /// <summary>Ends the chain with a filter and returns the matching page as dynamic objects asynchronously.</summary>
    /// <param name="filter">The filter, combined with the chain as <see cref="FilterDynamic(Classes.Complex.Filter)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page, transformed and renamed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the filter cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<FilterResult<dynamic>> ToListAsyncDynamic(
        Filter filter, bool getQueryString, CancellationToken cancellationToken)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return await _handle.ToListAsyncDynamic(
            _request.ToFilter(filter), _request.Sources, getQueryString, cancellationToken);
    }

    // ------------------------------------------------------------------ terminal, summary

    /// <summary>Ends the chain with a summary and returns the grouped page.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page of groups, held to the group floor and transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown after <see cref="Page"/>, when the summary carries joins, or when the request is invalid.
    /// </exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public SummaryResult ToList(Summary summary, bool getQueryString = false)
    {
        if (summary is null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        return _handle.ToList(_request.ToSummary(summary), _request.Sources, getQueryString);
    }

    /// <summary>Ends the chain with a summary and returns the grouped page asynchronously.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <returns>The page of groups, held to the group floor and transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the summary cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString = false) =>
        ToListAsync(summary, getQueryString, CancellationToken.None);

    /// <summary>Ends the chain with a summary and returns the grouped page asynchronously.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page of groups, held to the group floor and transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the summary cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<SummaryResult> ToListAsync(Summary summary, CancellationToken cancellationToken) =>
        ToListAsync(summary, false, cancellationToken);

    /// <summary>Ends the chain with a summary and returns the grouped page asynchronously.</summary>
    /// <param name="summary">The summary, combined with the chain as <see cref="Summary(Classes.Complex.Summary)"/> combines it. Never modified.</param>
    /// <param name="getQueryString">When true, includes the generated SQL in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>The page of groups, held to the group floor and transformed as the policy says.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when the summary cannot end this chain, or the request is invalid.</exception>
    /// <exception cref="PolicyException">Thrown when the policy refuses part of the request or its joins.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<SummaryResult> ToListAsync(Summary summary, bool getQueryString, CancellationToken cancellationToken)
    {
        if (summary is null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        return await _handle.ToListAsync(_request.ToSummary(summary), _request.Sources, getQueryString, cancellationToken);
    }
}
