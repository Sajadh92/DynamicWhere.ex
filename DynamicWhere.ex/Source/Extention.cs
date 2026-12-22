using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;
using Microsoft.EntityFrameworkCore;
using System.Linq.Dynamic.Core;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Extension methods for building dynamic LINQ queries over <see cref="IQueryable{T}"/> and <see cref="IEnumerable{T}"/>.
/// These helpers rely on <c>System.Linq.Dynamic.Core</c> to translate string-based expressions.
/// Enhanced with reflection caching for improved performance.
/// </summary>
public static class Extension
{
    /// <summary>
    /// Projects each element of the source query to a new instance of type T containing only the specified fields.
    /// </summary>
    /// <remarks>This method creates a projection that includes only the specified fields for each element in
    /// the query. The resulting <see cref="IQueryable{T}"/> can be further composed in LINQ queries. All field names
    /// must match properties on type T. If the select string is empty or whitespace, the original query is returned.</remarks>
    /// <typeparam name="T">The type of the elements in the source query. Must be a reference type with a parameterless constructor.</typeparam>
    /// <param name="query">The source query to project fields from. Cannot be null.</param>
    /// <param name="fields">A list of field names to include in the projection. Each field must correspond to a property on type T. Cannot
    /// be null or empty.</param>
    /// <returns>An <see cref="IQueryable{T}"/> where each element contains only the specified fields from the original query.</returns>
    /// <exception cref="ArgumentNullException">Thrown if query or fields is null.</exception>
    /// <exception cref="LogicException">Thrown if fields is empty or holds a name that is null or blank, or if type T does not have a parameterless constructor.</exception>
    public static IQueryable<T> Select<T>(this IQueryable<T> query, List<string> fields) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (fields == null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        if (fields.Count == 0)
        {
            throw new LogicException(ErrorCode.MustHaveFields);
        }

        // A name that is null or blank is a malformed request, refused as one rather than by the lookup.
        RequestShape.Names(fields);

        // Validate each field if it exists in the query.
        for (int i = 0; i < fields.Count; i++)
        {
            fields[i] = fields[i].Validate<T>();
        }

        // Apply the select to the query and return a new query.
        // Build a strongly-typed projection to T so EF Core can translate it.
        // This keeps the public API returning IQueryable<T> while selecting only requested scalar members.
        // Requirement: T must have a parameterless constructor.
        if (typeof(T).GetConstructor(Type.EmptyTypes) is null)
        {
            // The short name, as the old sentence had: Subject is meant for an error envelope, and a
            // namespace tells a client how the server is laid out without helping it fix the request.
            throw new LogicException(
                ErrorCode.SelectTypeMustHaveParameterlessConstructor, typeof(T).Name);
        }

        // Build the strongly-typed projection expression.
        var selector = Converter.BuildTypedSelectExpression<T>(fields);

        // Apply the projection to the query.
        return query.Select(selector);
    }

    /// <summary>
    /// Projects each element of the source query into a dynamic anonymous type containing only the specified fields,
    /// using <c>System.Linq.Dynamic.Core</c>'s string-based <c>Select</c>.
    /// </summary>
    /// <remarks>
    /// Fields are projected as follows:
    /// <list type="bullet">
    ///   <item><description>
    ///     <b>Direct scalar or whole-object paths</b> (non-dotted) — projected as-is
    ///     (e.g., <c>"Id"</c>, <c>"Category"</c> (whole object), <c>"Brands"</c> (whole collection)).
    ///   </description></item>
    ///   <item><description>
    ///     <b>Dotted paths through reference navigations</b> — projected as nested dynamic objects:
    ///     <c>"Category.Name"</c> → <c>Category: { Name: "…" }</c>,
    ///     <c>"Category.SubCategory.Name"</c> → <c>Category: { SubCategory: { Name: "…" } }</c>.
    ///   </description></item>
    ///   <item><description>
    ///     <b>Dotted paths through collection navigations</b> — each collection segment is projected
    ///     using a typed <c>Select</c> lambda so individual element fields can be extracted:
    ///     <c>"Category.Vendors.Id"</c> → <c>Category: { Vendors: [{ Id: … }] }</c>.
    ///     Nested collections are supported at any depth.
    ///   </description></item>
    /// </list>
    /// <para>
    /// When both a whole-navigation field (e.g., <c>"Category"</c>) and sub-field paths sharing the same
    /// root segment (e.g., <c>"Category.Name"</c>) are requested, the sub-field projection takes precedence
    /// and the whole-navigation entry is silently dropped to avoid duplicate property names.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The type of the elements in the source query. Must be a reference type.</typeparam>
    /// <param name="query">The source query to project fields from. Cannot be null.</param>
    /// <param name="fields">A list of field names to include in the projection. Each field must correspond to a property on type T. Cannot be null or empty.</param>
    /// <returns>An <see cref="IQueryable"/> where each element is a dynamic object containing only the specified fields.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="query"/> or <paramref name="fields"/> is null.</exception>
    /// <exception cref="LogicException">Thrown if <paramref name="fields"/> is empty or contains an invalid field name.</exception>
    public static IQueryable SelectDynamic<T>(this IQueryable<T> query, List<string> fields) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (fields == null)
        {
            throw new ArgumentNullException(nameof(fields));
        }

        if (fields.Count == 0)
        {
            throw new LogicException(ErrorCode.MustHaveFields);
        }

        // A name that is null or blank is a malformed request, refused as one rather than by the lookup.
        RequestShape.Names(fields);

        // Validate each field against type T.
        for (int i = 0; i < fields.Count; i++)
        {
            fields[i] = fields[i].Validate<T>();
        }

        // Build a type-aware "new(...)" selector string that reflects the navigation hierarchy.
        // Non-dotted fields are projected as-is; dotted paths through collections use Select lambdas.
        string selector = Converter.BuildDynamicSelectString(fields, typeof(T), InMemory(query));

        // Apply the string-based Dynamic LINQ select and return the non-generic IQueryable.
        fields.ForEach(ReservedNames.RefuseOperator);

        return query.Project(selector);
    }

    /// <summary>
    /// Applies filtering conditions to the <see cref="IQueryable{T}"/> based on a <see cref="Condition"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to filter.</param>
    /// <param name="condition">The <see cref="Condition"/> containing filtering conditions.</param>
    /// <returns>The filtered <see cref="IQueryable{T}"/> based on the <see cref="Condition"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="condition"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="condition"/> contains invalid data.</exception>
    public static IQueryable<T> Where<T>(this IQueryable<T> query, Condition condition) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (condition == null)
        {
            throw new ArgumentNullException(nameof(condition));
        }

        // Convert Condition to a string representation and apply filtering.
        string where = condition.AsString<T>(InMemory(query));

        ReservedNames.RefuseOperator(condition.Field);

        // If the resulting where string is null or empty, return the original query.
        if (string.IsNullOrWhiteSpace(where))
        {
            return query;
        }

        // Apply the filter to the query and return the result, its pattern operators matched by ILIKE when
        // the process chose TextMatching.ILike and EF Core translates the query.
        return InsensitiveLike.Apply(query.Where(DynamicLinq.Config, where));
    }

    /// <summary>
    /// Applies filtering conditions to the <see cref="IQueryable{T}"/> based on a <see cref="ConditionGroup"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to filter.</param>
    /// <param name="group">The <see cref="ConditionGroup"/> containing filtering conditions.</param>
    /// <returns>The filtered <see cref="IQueryable{T}"/> based on the <see cref="ConditionGroup"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="group"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="group"/> contains invalid data.</exception>
    public static IQueryable<T> Where<T>(this IQueryable<T> query, ConditionGroup group) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (group == null)
        {
            throw new ArgumentNullException(nameof(group));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(group);

        // Convert ConditionGroup to a string representation and apply filtering.
        string where = group.AsString<T>(InMemory(query));

        ReservedNames.RefuseOperators(group);

        // If the resulting where string is null or empty, return the original query.
        if (string.IsNullOrWhiteSpace(where))
        {
            return query;
        }

        // Apply the filter to the query and return the result, its pattern operators matched by ILIKE when
        // the process chose TextMatching.ILike and EF Core translates the query.
        return InsensitiveLike.Apply(query.Where(DynamicLinq.Config, where));
    }

    /// <summary>
    /// Groups the elements of an <see cref="IQueryable{T}"/> sequence based on the specified <see cref="GroupBy"/> instance.
    /// Returns a dynamic query result containing the grouped fields and any specified aggregations.
    /// </summary>
    /// <typeparam name="T">The type of elements in the source sequence.</typeparam>
    /// <param name="query">The source <see cref="IQueryable{T}"/> sequence to group.</param>
    /// <param name="groupBy">The <see cref="GroupBy"/> instance that defines the grouping fields and aggregations.</param>
    /// <returns>
    /// An <see cref="IQueryable"/> containing dynamic objects with the grouped fields and aggregation results.
    /// Each result object contains properties for each grouping field and each aggregation alias.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="groupBy"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="groupBy"/> contains invalid data.</exception>
    /// <remarks>
    /// This method uses System.Linq.Dynamic.Core to build the GroupBy and Select expressions.
    /// The result is a dynamic IQueryable that can be further processed or materialized.
    /// </remarks>
    public static IQueryable Group<T>(this IQueryable<T> query, GroupBy groupBy) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (groupBy == null)
        {
            throw new ArgumentNullException(nameof(groupBy));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(groupBy);

        // Convert GroupBy to dynamic LINQ strings.
        var (groupByString, selectString) = groupBy.AsString<T>(InMemory(query));

        ReservedNames.RefuseOperators(groupBy);

        // Apply GroupBy and Select using dynamic LINQ.
        return query.GroupBy(DynamicLinq.Config, groupByString).Project(selectString);
    }

    /// <summary>
    /// Orders the elements of an <see cref="IQueryable{T}"/> sequence based on the specified <see cref="OrderBy"/> instance.
    /// </summary>
    /// <typeparam name="T">The type of elements in the sequence.</typeparam>
    /// <param name="query">The source <see cref="IQueryable{T}"/> sequence to order.</param>
    /// <param name="order">The <see cref="OrderBy"/> instance that defines the sorting criteria.</param>
    /// <returns>An <see cref="IQueryable{T}"/> that contains elements from the input sequence ordered as specified by <paramref name="order"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="order"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="order"/> contains invalid data.</exception>
    public static IQueryable<T> Order<T>(this IQueryable<T> query, OrderBy order) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (order == null)
        {
            throw new ArgumentNullException(nameof(order));
        }

        // Convert OrderBy to a string representation and apply ordering.
        string orderBy = order.AsString<T>(InMemory(query));

        ReservedNames.RefuseOperator(order.Field);

        // If the resulting order string is empty or whitespace, return the original query.
        if (string.IsNullOrWhiteSpace(orderBy))
        {
            return query;
        }

        // Apply the ordering to the query and return the result.
        return query.OrderBy(InMemory(query) ? DynamicLinq.InMemoryOrders : DynamicLinq.Config, orderBy);
    }

    /// <summary>
    /// Orders the elements of an <see cref="IQueryable{T}"/> sequence based on a list of <see cref="OrderBy"/> instances.
    /// </summary>
    /// <typeparam name="T">The type of elements in the sequence.</typeparam>
    /// <param name="query">The source <see cref="IQueryable{T}"/> sequence to order.</param>
    /// <param name="orders">A list of <see cref="OrderBy"/> instances that define the sorting criteria. Items are applied by their <see cref="OrderBy.Sort"/> value.</param>
    /// <returns>
    /// An <see cref="IQueryable{T}"/> that contains elements from the input sequence ordered as specified by the list of <see cref="OrderBy"/> instances.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="orders"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="orders"/> contains invalid data.</exception>
    public static IQueryable<T> Order<T>(this IQueryable<T> query, List<OrderBy> orders) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (orders == null)
        {
            throw new ArgumentNullException(nameof(orders));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(orders);

        // Concatenate the individual order strings into a single comma-separated string.
        string orderBy = string.Join(",", orders
                               .OrderBy(x => x.Sort)
                               .Select(x => x.AsString<T>(InMemory(query)))
                               .Where(x => !string.IsNullOrWhiteSpace(x)));

        orders.ForEach(order => ReservedNames.RefuseOperator(order.Field));

        // If the resulting order string is empty or whitespace, return the original query.
        if (string.IsNullOrWhiteSpace(orderBy))
        {
            return query;
        }

        // Apply the ordering to the query and return the result.
        return query.OrderBy(InMemory(query) ? DynamicLinq.InMemoryOrders : DynamicLinq.Config, orderBy);
    }

    /// <summary>
    /// Paginates the elements of an <see cref="IQueryable{T}"/> sequence based on the specified <see cref="PageBy"/> object.
    /// </summary>
    /// <typeparam name="T">The type of elements in the sequence.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> sequence to paginate.</param>
    /// <param name="page">The <see cref="PageBy"/> object containing pagination information.</param>
    /// <returns>An <see cref="IQueryable{T}"/> representing a single page of data.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="page"/> is null.</exception>
    public static IQueryable<T> Page<T>(this IQueryable<T> query, PageBy page) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (page == null)
        {
            throw new ArgumentNullException(nameof(page));
        }

        page.Validate<T>();

        // Skip the required number of items to reach the desired page,
        // and then take the specified number of items for the page.
        return QueryPaging.Apply(query, page);
    }

    /// <summary>
    /// Applies a <see cref="Classes.Complex.Filter"/> to an <see cref="IQueryable{T}"/> data source based on the provided filter criteria.
    /// </summary>
    /// <typeparam name="T">The type of elements in the data source.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> data source to filter.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> criteria containing a condition group, order-by criteria, and pagination settings.</param>
    /// <returns>An <see cref="IQueryable{T}"/> data source with the filter applied.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static IQueryable<T> Filter<T>(this IQueryable<T> query, Filter filter) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (filter == null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        JoinQueryEngine.RefuseUnexpectedJoins(filter.Joins);

        // Apply the filter criteria to the query.
        if (filter.ConditionGroup != null)
        {
            query = query.Where(filter.ConditionGroup);
        }

        // Apply the order-by criteria to the query.
        if (filter.Orders != null)
        {
            query = query.Order(filter.Orders);
        }

        // Apply the pagination criteria to the query.
        if (filter.Page != null)
        {
            query = query.Page(filter.Page);
        }

        // Apply the select criteria last so ordering and pagination use the original field names.
        if (filter.Selects != null)
        {
            query = query.Select(filter.Selects);
        }

        // Return the filtered query.
        return query;
    }

    /// <summary>
    /// Applies a <see cref="Classes.Complex.Filter"/> to an <see cref="IQueryable{T}"/> data source and returns a dynamic <see cref="IQueryable"/>
    /// using <see cref="SelectDynamic{T}"/> for the field projection.
    /// Ordering and pagination are applied on the typed query before the dynamic projection.
    /// </summary>
    /// <typeparam name="T">The type of elements in the data source.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> data source to filter.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> criteria containing a condition group, order-by criteria, and pagination settings.</param>
    /// <returns>An <see cref="IQueryable"/> containing dynamic objects with the filter applied.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static IQueryable FilterDynamic<T>(this IQueryable<T> query, Filter filter) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (filter == null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        JoinQueryEngine.RefuseUnexpectedJoins(filter.Joins);

        // Apply the filter criteria to the query.
        if (filter.ConditionGroup != null)
        {
            query = query.Where(filter.ConditionGroup);
        }

        // Apply ordering on the typed query before projection.
        if (filter.Orders != null)
        {
            query = query.Order(filter.Orders);
        }

        // Apply pagination on the typed query before projection.
        if (filter.Page != null)
        {
            query = query.Page(filter.Page);
        }

        // Apply dynamic select and return IQueryable.
        if (filter.Selects != null)
        {
            return query.SelectDynamic(filter.Selects);
        }

        // Return the filtered query (IQueryable<T> is assignable to IQueryable).
        return query;
    }

    /// <summary>
    /// Retrieves a list of entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> containing entities that match the filter conditions in the <see cref="Classes.Complex.Filter"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static FilterResult<T> ToList<T>(this IQueryable<T> query, Filter filter, bool getQueryString = false) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (filter == null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        JoinQueryEngine.RefuseUnexpectedJoins(filter.Joins);

        // Apply the filter criteria to the query.
        if (filter.ConditionGroup != null)
        {
            query = query.Where(filter.ConditionGroup);
        }

        // Create a new query to apply ordering and pagination.
        var newQuery = query;

        // Apply the order-by criteria to the new query.
        if (filter.Orders != null)
        {
            newQuery = newQuery.Order(filter.Orders);
        }

        // Initialize variables for pagination.
        int pageNumber = 0, pageSize = 0;

        // Apply the pagination criteria to the new query.
        if (filter.Page != null)
        {
            newQuery = newQuery.Page(filter.Page);

            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        // Apply the select criteria last so ordering and pagination use the original field names.
        if (filter.Selects != null)
        {
            newQuery = newQuery.Select(filter.Selects);
        }

        // Calculate the total count of entities before pagination.
        int totalCount = query.Count();

        // Calculate the total page count based on the page size. An unpaged query is one page of
        // everything: dividing by one reported as many pages as there were rows, which read as a
        // paging shape nobody could page through.
        int pageCount = QueryPaging.PageCount(totalCount, pageSize);

        // Create and return a FilterResult containing the result data and pagination information.
        return new FilterResult<T>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,

            // Execute the query to retrieve the data.
            Data = newQuery.ToList(),
            QueryString = getQueryString ? newQuery.ToQueryString() : null
        };
    }

    /// <summary>
    /// Retrieves a list of dynamic objects from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>,
    /// using <see cref="SelectDynamic{T}"/> for the field projection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> of <c>dynamic</c> containing dynamic objects that match the filter conditions with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static FilterResult<dynamic> ToListDynamic<T>(this IQueryable<T> query, Filter filter, bool getQueryString = false) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (filter == null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        JoinQueryEngine.RefuseUnexpectedJoins(filter.Joins);

        // Apply the filter criteria to the query.
        if (filter.ConditionGroup != null)
        {
            query = query.Where(filter.ConditionGroup);
        }

        // Calculate the total count of entities before pagination.
        int totalCount = query.Count();

        // Create a new query to apply ordering and pagination.
        IQueryable<T> newQuery = query;

        // Apply the order-by criteria to the new query.
        if (filter.Orders != null)
        {
            newQuery = newQuery.Order(filter.Orders);
        }

        // Initialize variables for pagination.
        int pageNumber = 0, pageSize = 0;

        // Apply the pagination criteria to the new query.
        if (filter.Page != null)
        {
            newQuery = newQuery.Page(filter.Page);

            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        // Apply dynamic select projection.
        IQueryable result = filter.Selects != null
            ? newQuery.SelectDynamic(filter.Selects)
            : newQuery;

        // Calculate the total page count based on the page size. An unpaged query is one page of
        // everything: dividing by one reported as many pages as there were rows, which read as a
        // paging shape nobody could page through.
        int pageCount = QueryPaging.PageCount(totalCount, pageSize);

        // Create and return a FilterResult containing the dynamic result data and pagination information.
        return new FilterResult<dynamic>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,

            // Execute the query to retrieve the dynamic data.
            Data = result.ToDynamicList(),
            QueryString = getQueryString ? result.ToQueryString() : null
        };
    }

    /// <summary>
    /// Retrieves a list of entities from an in-memory <see cref="IEnumerable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IEnumerable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> containing entities that match the filter conditions in the <see cref="Classes.Complex.Filter"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static FilterResult<T> ToList<T>(this IEnumerable<T> query, Filter filter, bool getQueryString = false) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        return query.AsQueryable().ToList(filter, getQueryString);
    }

    /// <summary>
    /// Retrieves a list of dynamic objects from an in-memory <see cref="IEnumerable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>,
    /// using <see cref="SelectDynamic{T}"/> for the field projection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IEnumerable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> of <c>dynamic</c> containing dynamic objects that match the filter conditions with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static FilterResult<dynamic> ToListDynamic<T>(this IEnumerable<T> query, Filter filter, bool getQueryString = false) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        return query.AsQueryable().ToListDynamic(filter, getQueryString);
    }

    /// <summary>
    /// Asynchronously retrieves a list of entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> containing entities that match the filter conditions in the <see cref="Classes.Complex.Filter"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static Task<FilterResult<T>> ToListAsync<T>(this IQueryable<T> query, Filter filter, bool getQueryString = false) where T : class =>
        query.ToListAsync(filter, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a list of entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="FilterResult{T}"/> containing entities that match the filter conditions in the <see cref="Classes.Complex.Filter"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<FilterResult<T>> ToListAsync<T>(this IQueryable<T> query, Filter filter, CancellationToken cancellationToken) where T : class =>
        query.ToListAsync(filter, false, cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a list of entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="FilterResult{T}"/> containing entities that match the filter conditions in the <see cref="Classes.Complex.Filter"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<FilterResult<T>> ToListAsync<T>(this IQueryable<T> query, Filter filter, bool getQueryString, CancellationToken cancellationToken) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (filter == null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        JoinQueryEngine.RefuseUnexpectedJoins(filter.Joins);

        // Apply the filter criteria to the query.
        if (filter.ConditionGroup != null)
        {
            query = query.Where(filter.ConditionGroup);
        }

        // Create a new query to apply ordering and pagination.
        var newQuery = query;

        // Apply the order-by criteria to the new query.
        if (filter.Orders != null)
        {
            newQuery = newQuery.Order(filter.Orders);
        }

        // Initialize variables for pagination.
        int pageNumber = 0, pageSize = 0;

        // Apply the pagination criteria to the new query.
        if (filter.Page != null)
        {
            newQuery = newQuery.Page(filter.Page);

            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        // Apply the select criteria last so ordering and pagination use the original field names.
        if (filter.Selects != null)
        {
            newQuery = newQuery.Select(filter.Selects);
        }

        // Calculate the total count of entities before pagination.
        int totalCount = await query.CountAsync(cancellationToken);

        // Calculate the total page count based on the page size. An unpaged query is one page of
        // everything: dividing by one reported as many pages as there were rows, which read as a
        // paging shape nobody could page through.
        int pageCount = QueryPaging.PageCount(totalCount, pageSize);

        // Create and return a FilterResult containing the result data and pagination information.
        return new FilterResult<T>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,

            // Execute the query to retrieve the data.
            Data = await newQuery.ToListAsync(cancellationToken),
            QueryString = getQueryString ? newQuery.ToQueryString() : null
        };
    }

    /// <summary>
    /// Asynchronously retrieves a list of dynamic objects from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>,
    /// using <see cref="SelectDynamic{T}"/> for the field projection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> of <c>dynamic</c> containing dynamic objects that match the filter conditions with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic<T>(this IQueryable<T> query, Filter filter, bool getQueryString = false) where T : class =>
        query.ToListAsyncDynamic(filter, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a list of dynamic objects from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>,
    /// using <see cref="SelectDynamic{T}"/> for the field projection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="FilterResult{T}"/> of <c>dynamic</c> containing dynamic objects that match the filter conditions with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic<T>(this IQueryable<T> query, Filter filter, CancellationToken cancellationToken) where T : class =>
        query.ToListAsyncDynamic(filter, false, cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a list of dynamic objects from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Filter"/>,
    /// using <see cref="SelectDynamic{T}"/> for the field projection.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="FilterResult{T}"/> of <c>dynamic</c> containing dynamic objects that match the filter conditions with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<FilterResult<dynamic>> ToListAsyncDynamic<T>(this IQueryable<T> query, Filter filter, bool getQueryString, CancellationToken cancellationToken) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (filter == null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        JoinQueryEngine.RefuseUnexpectedJoins(filter.Joins);

        // Apply the filter criteria to the query.
        if (filter.ConditionGroup != null)
        {
            query = query.Where(filter.ConditionGroup);
        }

        // Calculate the total count of entities before pagination.
        int totalCount = await query.CountAsync(cancellationToken);

        // Create a new query to apply ordering and pagination.
        IQueryable<T> newQuery = query;

        // Apply the order-by criteria to the new query.
        if (filter.Orders != null)
        {
            newQuery = newQuery.Order(filter.Orders);
        }

        // Initialize variables for pagination.
        int pageNumber = 0, pageSize = 0;

        // Apply the pagination criteria to the new query.
        if (filter.Page != null)
        {
            newQuery = newQuery.Page(filter.Page);

            pageNumber = filter.Page.PageNumber;
            pageSize = filter.Page.PageSize;
        }

        // Apply dynamic select projection.
        IQueryable result = filter.Selects != null
            ? newQuery.SelectDynamic(filter.Selects)
            : newQuery;

        // Calculate the total page count based on the page size. An unpaged query is one page of
        // everything: dividing by one reported as many pages as there were rows, which read as a
        // paging shape nobody could page through.
        int pageCount = QueryPaging.PageCount(totalCount, pageSize);

        // Create and return a FilterResult containing the dynamic result data and pagination information.
        return new FilterResult<dynamic>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,

            // Execute the query to retrieve the dynamic data asynchronously.
            Data = await AsyncReads.ToDynamicListAsync(result, cancellationToken),
            QueryString = getQueryString ? result.ToQueryString() : null
        };
    }

    /// <summary>
    /// Applies a <see cref="Classes.Complex.Summary"/> to an <see cref="IQueryable{T}"/> data source
    /// </summary>
    /// <typeparam name="T">The type of elements in the data source.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> data source to summarize.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> criteria containing a condition group, group-by criteria, order-by criteria, and pagination settings.</param>
    /// <returns>An <see cref="IQueryable"/> containing dynamic grouped objects with the summary applied.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="summary"/> contains invalid data.</exception>
    public static IQueryable Summary<T>(this IQueryable<T> query, Summary summary) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (summary == null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(summary);
        JoinQueryEngine.RefuseUnexpectedJoins(summary.Joins);

        // Validate the Summary (including order fields against grouped fields).
        summary.Validate<T>();

        // Apply the filter criteria to the query.
        if (summary.ConditionGroup != null)
        {
            query = query.Where(summary.ConditionGroup);
        }

        // Apply GroupBy (required).
        IQueryable result = query.Group(summary.GroupBy!);

        // Apply Having filter on grouped results.
        if (summary.Having != null)
        {
            string havingFilter = summary.Having.AsHavingString(summary.GroupBy!.AliasTypes<T>());

            if (!string.IsNullOrWhiteSpace(havingFilter))
            {
                result = result.Where(DynamicLinq.Config, havingFilter);
            }
        }

        // Apply ordering on grouped results.
        // Dots are stripped from field names (e.g. "CreatedAt.Year" → "CreatedAtYear") to match
        // the aliases emitted by the GroupBy Select projection.
        if (summary.Orders != null && summary.Orders.Count > 0)
        {
            string orderBy = string.Join(",", summary.Orders
                .OrderBy(x => x.Sort)
                .Select(x => $"{x.Field?.Replace(".", "")} {(x.Direction == Direction.Ascending ? "asc" : "desc")}"));

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                result = result.OrderBy(DynamicLinq.Config, orderBy);
            }
        }

        // Apply pagination.
        if (summary.Page != null)
        {
            result = QueryPaging.Apply(result, summary.Page);
        }

        // Return the summarized query.
        return result;
    }

    /// <summary>
    /// Retrieves a list of dynamic grouped entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Summary"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve grouped entities from.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> containing filter conditions, group-by criteria, and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="SummaryResult"/> containing grouped entities that match the summary criteria with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="summary"/> contains invalid data.</exception>
    public static SummaryResult ToList<T>(this IQueryable<T> query, Summary summary, bool getQueryString = false) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (summary == null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(summary);
        JoinQueryEngine.RefuseUnexpectedJoins(summary.Joins);

        // Validate the Summary (including order fields against grouped fields).
        summary.Validate<T>();

        // A set of names one too many runs under stand-ins and comes back under the caller's. A guarded
        // query sees to it itself, once its policy has read the rows.
        if (PolicyScope.Current is null && CallerNames.For(summary) is { } names)
        {
            return CallerNames.Run(
                names, trace: null, () => query.ToList(names.Stand(summary), getQueryString), result => result.Data);
        }

        // Apply the filter criteria to the query.
        if (summary.ConditionGroup != null)
        {
            query = query.Where(summary.ConditionGroup);
        }

        // Apply GroupBy (required).
        IQueryable result = query.Group(summary.GroupBy!);

        // Apply Having filter on grouped results.
        if (summary.Having != null)
        {
            string havingFilter = summary.Having.AsHavingString(summary.GroupBy!.AliasTypes<T>());

            if (!string.IsNullOrWhiteSpace(havingFilter))
            {
                result = result.Where(DynamicLinq.Config, havingFilter);
            }
        }

        // Calculate the total count of grouped entities before pagination.
        int totalCount = result.Count();

        // Create a new query to apply ordering and pagination.
        IQueryable newResult = result;

        // Apply ordering on grouped results.
        // Dots are stripped from field names (e.g. "CreatedAt.Year" → "CreatedAtYear") to match
        // the aliases emitted by the GroupBy Select projection.
        if (summary.Orders != null && summary.Orders.Count > 0)
        {
            string orderBy = string.Join(",", summary.Orders
                .OrderBy(x => x.Sort)
                .Select(x => $"{x.Field?.Replace(".", "")} {(x.Direction == Direction.Ascending ? "asc" : "desc")}"));

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                newResult = newResult.OrderBy(DynamicLinq.Config, orderBy);
            }
        }

        // Initialize variables for pagination.
        int pageNumber = 0, pageSize = 0;

        // Apply pagination.
        if (summary.Page != null)
        {
            newResult = QueryPaging.Apply(newResult, summary.Page);

            pageNumber = summary.Page.PageNumber;
            pageSize = summary.Page.PageSize;
        }

        // Calculate the total page count based on the page size. An unpaged query is one page of
        // everything: dividing by one reported as many pages as there were rows, which read as a
        // paging shape nobody could page through.
        int pageCount = QueryPaging.PageCount(totalCount, pageSize);

        // Create and return a SummaryResult containing the result data and pagination information.
        return new SummaryResult
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,

            // Execute the query to retrieve the data.
            Data = newResult.ToDynamicList(),
            QueryString = getQueryString ? newResult.ToQueryString() : null
        };
    }

    /// <summary>
    /// Retrieves a list of dynamic grouped entities from an in-memory <see cref="IEnumerable{T}"/>
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IEnumerable{T}"/> to retrieve grouped entities from.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> containing filter conditions, group-by criteria, and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="SummaryResult"/> containing grouped entities that match the summary criteria with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="summary"/> contains invalid data.</exception>
    public static SummaryResult ToList<T>(this IEnumerable<T> query, Summary summary, bool getQueryString = false) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        return query.AsQueryable().ToList(summary, getQueryString);
    }

    /// <summary>
    /// Asynchronously retrieves a list of dynamic grouped entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Summary"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve grouped entities from.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> containing filter conditions, group-by criteria, and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="SummaryResult"/> containing grouped entities that match the summary criteria with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="summary"/> contains invalid data.</exception>
    public static Task<SummaryResult> ToListAsync<T>(this IQueryable<T> query, Summary summary, bool getQueryString = false) where T : class =>
        query.ToListAsync(summary, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a list of dynamic grouped entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Summary"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve grouped entities from.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> containing filter conditions, group-by criteria, and optional pagination settings.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="SummaryResult"/> containing grouped entities that match the summary criteria with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<SummaryResult> ToListAsync<T>(this IQueryable<T> query, Summary summary, CancellationToken cancellationToken) where T : class =>
        query.ToListAsync(summary, false, cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a list of dynamic grouped entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Classes.Complex.Summary"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve grouped entities from.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> containing filter conditions, group-by criteria, and optional pagination settings.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="SummaryResult"/> containing grouped entities that match the summary criteria with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<SummaryResult> ToListAsync<T>(this IQueryable<T> query, Summary summary, bool getQueryString, CancellationToken cancellationToken) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (summary == null)
        {
            throw new ArgumentNullException(nameof(summary));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(summary);
        JoinQueryEngine.RefuseUnexpectedJoins(summary.Joins);

        // Validate the Summary (including order fields against grouped fields).
        summary.Validate<T>();

        // A set of names one too many runs under stand-ins and comes back under the caller's. A guarded
        // query sees to it itself, once its policy has read the rows.
        if (PolicyScope.Current is null && CallerNames.For(summary) is { } names)
        {
            return await CallerNames.RunAsync(
                names,
                trace: null,
                () => query.ToListAsync(names.Stand(summary), getQueryString, cancellationToken),
                result => result.Data);
        }

        // Apply the filter criteria to the query.
        if (summary.ConditionGroup != null)
        {
            query = query.Where(summary.ConditionGroup);
        }

        // Apply GroupBy (required).
        IQueryable result = query.Group(summary.GroupBy!);

        // Apply Having filter on grouped results.
        if (summary.Having != null)
        {
            string havingFilter = summary.Having.AsHavingString(summary.GroupBy!.AliasTypes<T>());

            if (!string.IsNullOrWhiteSpace(havingFilter))
            {
                result = result.Where(DynamicLinq.Config, havingFilter);
            }
        }

        // Calculate the total count of grouped entities before pagination.
        int totalCount = await AsyncReads.CountAsync(result, cancellationToken);

        // Create a new query to apply ordering and pagination.
        IQueryable newResult = result;

        // Apply ordering on grouped results.
        // Dots are stripped from field names (e.g. "CreatedAt.Year" → "CreatedAtYear") to match
        // the aliases emitted by the GroupBy Select projection.
        if (summary.Orders != null && summary.Orders.Count > 0)
        {
            string orderBy = string.Join(",", summary.Orders
                .OrderBy(x => x.Sort)
                .Select(x => $"{x.Field?.Replace(".", "")} {(x.Direction == Direction.Ascending ? "asc" : "desc")}"));

            if (!string.IsNullOrWhiteSpace(orderBy))
            {
                newResult = newResult.OrderBy(DynamicLinq.Config, orderBy);
            }
        }

        // Initialize variables for pagination.
        int pageNumber = 0, pageSize = 0;

        // Apply pagination.
        if (summary.Page != null)
        {
            newResult = QueryPaging.Apply(newResult, summary.Page);

            pageNumber = summary.Page.PageNumber;
            pageSize = summary.Page.PageSize;
        }

        // Calculate the total page count based on the page size. An unpaged query is one page of
        // everything: dividing by one reported as many pages as there were rows, which read as a
        // paging shape nobody could page through.
        int pageCount = QueryPaging.PageCount(totalCount, pageSize);

        // Create and return a SummaryResult containing the result data and pagination information.
        return new SummaryResult
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            PageCount = pageCount,
            TotalCount = totalCount,

            // Execute the query to retrieve the data asynchronously.
            Data = await AsyncReads.ToDynamicListAsync(newResult, cancellationToken),
            QueryString = getQueryString ? newResult.ToQueryString() : null
        };
    }

    /// <summary>
    /// Asynchronously retrieves a list of entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Segment"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="segment">The <see cref="Segment"/> containing filter conditions and optional pagination settings.</param>
    /// <returns>A <see cref="SegmentResult{T}"/> containing entities that match the filter conditions in the <see cref="Segment"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="segment"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="segment"/> contains invalid data.</exception>
    /// <remarks>
    /// The condition sets become one query, which the database answers: Union and Intersect combine the
    /// sets' conditions, Except excludes the rows of its set by primary key, and a type with no primary
    /// key is combined with the database's UNION, INTERSECT and EXCEPT. Ordering, paging, projection and
    /// the total count then run exactly as they do for a <see cref="Classes.Complex.Filter"/>, so only the requested page
    /// is read.
    /// </remarks>
    public static Task<SegmentResult<T>> ToListAsync<T>(this IQueryable<T> query, Segment segment) where T : class =>
        query.ToListAsync(segment, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a list of entities from the <see cref="IQueryable{T}"/> with optional filtering based on a <see cref="Segment"/>.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="query">The <see cref="IQueryable{T}"/> to retrieve entities from.</param>
    /// <param name="segment">The <see cref="Segment"/> containing filter conditions and optional pagination settings.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A <see cref="SegmentResult{T}"/> containing entities that match the filter conditions in the <see cref="Segment"/> with pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either <paramref name="query"/> or <paramref name="segment"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <paramref name="segment"/> contains invalid data.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    /// <remarks>
    /// The condition sets become one query, which the database answers, exactly as they do for the
    /// overload without a token.
    /// </remarks>
    public static async Task<SegmentResult<T>> ToListAsync<T>(this IQueryable<T> query, Segment segment, CancellationToken cancellationToken) where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();
        // Validate input parameters.
        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (segment == null)
        {
            throw new ArgumentNullException(nameof(segment));
        }

        // A null entry in a list is a malformed request, refused as one before anything reads the list.
        RequestShape.Refuse(segment);

        // Validate and retrieve ConditionSets from the Segment, in Sort order.
        List<ConditionSet> sets = segment.ValidateAndGetSets();

        // Combine the sets into one query. With no sets there is nothing to combine, and every row is
        // returned (respecting select/order/page).
        IQueryable<T> combined = sets.Count == 0 ? query : SegmentComposer.Compose(query, sets);

        // Order, page, project and count the combined query the way a filter does, in the database.
        Filter filter = new()
        {
            ConditionGroup = null,
            Selects = segment.Selects,
            Orders = segment.Orders,
            Page = segment.Page
        };

        FilterResult<T> fresult = await combined.ToListAsync<T>(filter, false, cancellationToken);

        // Return the results as a SegmentResult.
        return new()
        {
            PageNumber = fresult.PageNumber,
            PageSize = fresult.PageSize,
            PageCount = fresult.PageCount,
            TotalCount = fresult.TotalCount,
            Data = fresult.Data
        };
    }

    /// <summary>True when the rows are objects in memory, which no provider answers null for what is missing from.</summary>
    private static bool InMemory(IQueryable query) => query.Provider is EnumerableQuery;

    // =========================================================================
    // Dynamic JOIN Overloads (Filter & Summary over IReadOnlyDictionary<string, IQueryable>)
    // =========================================================================

    /// <summary>
    /// Applies a <see cref="Classes.Complex.Filter"/> with dynamic <see cref="JoinBy"/> clauses to an <see cref="IQueryable{T}"/>
    /// and projects the root entity type <typeparamref name="T"/> back out.
    /// Joined aliases may be referenced in <see cref="Filter.ConditionGroup"/> and <see cref="Filter.Orders"/>.
    /// </summary>
    public static IQueryable<T> Filter<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources)
        where T : class =>
        JoinQueryEngine.FilterTyped(query, filter, joinSources);

    /// <summary>
    /// Applies a <see cref="Classes.Complex.Filter"/> with dynamic <see cref="JoinBy"/> clauses to an <see cref="IQueryable{T}"/>
    /// and returns a dynamic <see cref="IQueryable"/> supporting fields across both the root entity and joined aliases.
    /// </summary>
    public static IQueryable FilterDynamic<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources)
        where T : class =>
        JoinQueryEngine.FilterDynamic(query, filter, joinSources);

    /// <summary>
    /// Retrieves a paginated list of <typeparamref name="T"/> entities from <paramref name="query"/> after composing dynamic joins.
    /// </summary>
    public static FilterResult<T> ToList<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class =>
        JoinQueryEngine.ToListTyped(query, filter, joinSources, getQueryString);

    /// <summary>
    /// Retrieves a paginated list of <typeparamref name="T"/> entities from an in-memory <see cref="IEnumerable{T}"/> after composing dynamic joins.
    /// </summary>
    public static FilterResult<T> ToList<T>(
        this IEnumerable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query == null) throw new ArgumentNullException(nameof(query));
        return JoinQueryEngine.ToListTyped(query.AsQueryable(), filter, joinSources, getQueryString);
    }

    /// <summary>
    /// Asynchronously retrieves a paginated list of <typeparamref name="T"/> entities after composing dynamic joins.
    /// </summary>
    public static Task<FilterResult<T>> ToListAsync<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class =>
        JoinQueryEngine.ToListTypedAsync(query, filter, joinSources, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a paginated list of <typeparamref name="T"/> entities after composing dynamic joins.
    /// </summary>
    public static Task<FilterResult<T>> ToListAsync<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        CancellationToken cancellationToken)
        where T : class =>
        JoinQueryEngine.ToListTypedAsync(query, filter, joinSources, false, cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a paginated list of <typeparamref name="T"/> entities after composing dynamic joins.
    /// </summary>
    public static Task<FilterResult<T>> ToListAsync<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken)
        where T : class =>
        JoinQueryEngine.ToListTypedAsync(query, filter, joinSources, getQueryString, cancellationToken);

    /// <summary>
    /// Retrieves a paginated list of dynamic objects projecting fields across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static FilterResult<dynamic> ToListDynamic<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class =>
        JoinQueryEngine.ToListDynamic(query, filter, joinSources, getQueryString);

    /// <summary>
    /// Retrieves a paginated list of dynamic objects from an in-memory <see cref="IEnumerable{T}"/> and any joined sources.
    /// </summary>
    public static FilterResult<dynamic> ToListDynamic<T>(
        this IEnumerable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query == null) throw new ArgumentNullException(nameof(query));
        return JoinQueryEngine.ToListDynamic(query.AsQueryable(), filter, joinSources, getQueryString);
    }

    /// <summary>
    /// Asynchronously retrieves a paginated list of dynamic objects projecting fields across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class =>
        JoinQueryEngine.ToListDynamicAsync(query, filter, joinSources, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a paginated list of dynamic objects projecting fields across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        CancellationToken cancellationToken)
        where T : class =>
        JoinQueryEngine.ToListDynamicAsync(query, filter, joinSources, false, cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a paginated list of dynamic objects projecting fields across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic<T>(
        this IQueryable<T> query,
        Filter filter,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken)
        where T : class =>
        JoinQueryEngine.ToListDynamicAsync(query, filter, joinSources, getQueryString, cancellationToken);

    /// <summary>
    /// Applies a <see cref="Classes.Complex.Summary"/> with dynamic <see cref="JoinBy"/> clauses and returns the grouped dynamic <see cref="IQueryable"/>.
    /// </summary>
    public static IQueryable Summary<T>(
        this IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources)
        where T : class =>
        JoinQueryEngine.SummaryQuery(query, summary, joinSources);

    /// <summary>
    /// Retrieves a paginated grouped <see cref="SummaryResult"/> across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static SummaryResult ToList<T>(
        this IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class =>
        JoinQueryEngine.ToListSummary(query, summary, joinSources, getQueryString);

    /// <summary>
    /// Retrieves a paginated grouped <see cref="SummaryResult"/> across an in-memory <see cref="IEnumerable{T}"/> and any joined sources.
    /// </summary>
    public static SummaryResult ToList<T>(
        this IEnumerable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class
    {
        PolicyScope.Require<T>();
        if (query == null) throw new ArgumentNullException(nameof(query));
        return JoinQueryEngine.ToListSummary(query.AsQueryable(), summary, joinSources, getQueryString);
    }

    /// <summary>
    /// Asynchronously retrieves a paginated grouped <see cref="SummaryResult"/> across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static Task<SummaryResult> ToListAsync<T>(
        this IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString = false)
        where T : class =>
        JoinQueryEngine.ToListSummaryAsync(query, summary, joinSources, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously retrieves a paginated grouped <see cref="SummaryResult"/> across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static Task<SummaryResult> ToListAsync<T>(
        this IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        CancellationToken cancellationToken)
        where T : class =>
        JoinQueryEngine.ToListSummaryAsync(query, summary, joinSources, false, cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a paginated grouped <see cref="SummaryResult"/> across <typeparamref name="T"/> and any joined sources.
    /// </summary>
    public static Task<SummaryResult> ToListAsync<T>(
        this IQueryable<T> query,
        Summary summary,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        bool getQueryString,
        CancellationToken cancellationToken)
        where T : class =>
        JoinQueryEngine.ToListSummaryAsync(query, summary, joinSources, getQueryString, cancellationToken);

    /// <summary>
    /// Joins one source to <paramref name="query"/> and starts a chain of clauses over the joined rows.
    /// </summary>
    /// <typeparam name="T">The root entity type.</typeparam>
    /// <param name="query">The root query.</param>
    /// <param name="join">The join. Never modified.</param>
    /// <param name="joinSources">
    /// The sources the join may name, keyed by target name. Only the join's own target is read, and the query found
    /// for it is kept for the rest of the chain.
    /// </param>
    /// <returns>
    /// A <see cref="JoinedQuery{T}"/>, on which <c>Where</c>, <c>Order</c> and <c>Page</c> may name the root and the
    /// alias, and which ends with a projection, a filter, a summary or a list.
    /// </returns>
    /// <remarks>
    /// Written as a chain, the request a <see cref="Classes.Complex.Filter"/> carrying the same joins makes:
    /// <c>query.Join(join, sources).Where(group).SelectDynamic(fields)</c> runs as
    /// <c>query.FilterDynamic(new Filter { Joins = ..., ConditionGroup = group, Selects = fields }, sources)</c>, with
    /// the same SQL. A joined row is no <typeparamref name="T"/>, so what comes back is not an
    /// <see cref="IQueryable{T}"/>; <c>SelectRoot()</c> returns to one.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="query"/>, <paramref name="join"/> or <paramref name="joinSources"/> is null.
    /// </exception>
    /// <exception cref="LogicException">
    /// Thrown when the join is invalid or names a target <paramref name="joinSources"/> does not hold.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown when <typeparamref name="T"/> or the joined type requires a policy context and none is in force.
    /// </exception>
    public static JoinedQuery<T> Join<T>(
        this IQueryable<T> query,
        JoinBy join,
        IReadOnlyDictionary<string, IQueryable> joinSources)
        where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();

        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (join == null)
        {
            throw new ArgumentNullException(nameof(join));
        }

        if (joinSources == null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        return JoinedQuery<T>.Start(query, new List<JoinBy> { join }, joinSources);
    }

    /// <summary>
    /// Joins several sources to <paramref name="query"/> and starts a chain of clauses over the joined rows.
    /// </summary>
    /// <typeparam name="T">The root entity type.</typeparam>
    /// <param name="query">The root query.</param>
    /// <param name="joins">
    /// The joins, in the order of their <see cref="JoinBy.Sort"/> values; a later one may name an earlier one's alias.
    /// An empty list joins nothing, and the chain runs as a plain query. Never modified.
    /// </param>
    /// <param name="joinSources">
    /// The sources the joins may name, keyed by target name. Only the joins' own targets are read, and the queries
    /// found for them are kept for the rest of the chain.
    /// </param>
    /// <returns>
    /// A <see cref="JoinedQuery{T}"/>, on which <c>Where</c>, <c>Order</c> and <c>Page</c> may name the root and the
    /// aliases, and which ends with a projection, a filter, a summary or a list.
    /// </returns>
    /// <remarks>
    /// Written as a chain, the request a <see cref="Classes.Complex.Filter"/> carrying the same joins makes, with the
    /// same SQL. See <see cref="Join{T}(IQueryable{T}, JoinBy, IReadOnlyDictionary{string, IQueryable})"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="query"/>, <paramref name="joins"/> or <paramref name="joinSources"/> is null.
    /// </exception>
    /// <exception cref="LogicException">
    /// Thrown when a join is invalid or names a target <paramref name="joinSources"/> does not hold.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown when <typeparamref name="T"/> or a joined type requires a policy context and none is in force.
    /// </exception>
    public static JoinedQuery<T> Join<T>(
        this IQueryable<T> query,
        List<JoinBy> joins,
        IReadOnlyDictionary<string, IQueryable> joinSources)
        where T : class
    {
        // Refuse a type that requires a policy context when the call is not inside one.
        PolicyScope.Require<T>();

        if (query == null)
        {
            throw new ArgumentNullException(nameof(query));
        }

        if (joins == null)
        {
            throw new ArgumentNullException(nameof(joins));
        }

        if (joinSources == null)
        {
            throw new ArgumentNullException(nameof(joinSources));
        }

        return JoinedQuery<T>.Start(query, joins, joinSources);
    }

    // ------------------------------------------------------------------ From (single-endpoint source selection)

    /// <summary>
    /// Resolves a named root source (<c>From</c>) from <paramref name="sources"/> as a typed query, the
    /// start of a chain of <c>Where</c>, <c>Order</c>, <c>Select</c>, <c>Page</c> or <c>Join</c>.
    /// </summary>
    /// <typeparam name="T">The row type of the source, which must be the source's own element type.</typeparam>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="from">
    /// The source name. A key written exactly as the name is taken; otherwise the one key equal to it ignoring
    /// case and surrounding spaces. Null or whitespace names the sole source of a one-entry dictionary.
    /// </param>
    /// <returns>The source, as the <see cref="IQueryable{T}"/> the host put in the dictionary.</returns>
    /// <remarks>
    /// Reads no policy configuration: <c>DwPolicyOptions.RequireFrom</c>, <c>DefaultFrom</c> and
    /// <c>RequireCatalogForFrom</c> belong to the guarded handle <c>sources.ApplyPolicy(context)</c>, whose
    /// <c>From&lt;T&gt;</c> answers with a guarded query. Every <c>Filter</c>, <c>Summary</c> and
    /// <c>Segment</c> dictionary extension resolves its root source by the same rule.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> is null.</exception>
    /// <exception cref="LogicException">
    /// Thrown with <c>FromMustHasValidSource</c> when no name can be resolved or the name is longer than 256
    /// characters; with <c>FromSource[name]NotFound</c> when no source, or more than one key, answers to the
    /// name, or the source holds rows of another type than <typeparamref name="T"/>; with
    /// <c>FromSource[name]ElementTypeMustBeReferenceType</c> when the source is not a typed query of a class.
    /// </exception>
    /// <exception cref="PolicyException">
    /// Thrown with <c>PolicyRequired</c>, naming <paramref name="from"/>, when <typeparamref name="T"/> requires
    /// a policy context and none is in force.
    /// </exception>
    public static IQueryable<T> From<T>(
        this IReadOnlyDictionary<string, IQueryable> sources,
        string? from = null)
        where T : class =>
        (IQueryable<T>)FromQueryEngine.Resolve(sources, from, typeof(T)).Query;

    /// <summary>
    /// Builds a dynamic query against the root source named by <see cref="Filter.From"/> in <paramref name="sources"/>.
    /// Any dynamic <see cref="Filter.Joins"/> resolve targets from the same dictionary.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> to apply, whose <c>From</c> names the root source.</param>
    /// <returns>The filtered, ordered, paged and projected query of dynamic rows, not yet run.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    public static IQueryable FilterDynamic(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter) =>
        FromQueryEngine.FilterDynamic(sources, filter);

    /// <summary>
    /// Executes a dynamic filter against the root source named by <see cref="Filter.From"/> in <paramref name="sources"/>.
    /// Any dynamic <see cref="Filter.Joins"/> resolve targets from the same dictionary.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="FilterResult{T}"/> of <c>dynamic</c> with the matching rows and pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    public static FilterResult<dynamic> ToListDynamic(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter,
        bool getQueryString = false) =>
        FromQueryEngine.ToListDynamic(sources, filter, getQueryString);

    /// <summary>
    /// Asynchronously executes a dynamic filter against the root source named by <see cref="Filter.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A task for a <see cref="FilterResult{T}"/> of <c>dynamic</c>. Every error arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter,
        bool getQueryString = false) =>
        FromQueryEngine.ToListAsyncDynamic(sources, filter, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes a dynamic filter against the root source named by <see cref="Filter.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for a <see cref="FilterResult{T}"/> of <c>dynamic</c>. Every error arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter,
        CancellationToken cancellationToken) =>
        FromQueryEngine.ToListAsyncDynamic(sources, filter, getQueryString: false, cancellationToken);

    /// <summary>
    /// Asynchronously executes a dynamic filter against the root source named by <see cref="Filter.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="filter">The <see cref="Classes.Complex.Filter"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for a <see cref="FilterResult{T}"/> of <c>dynamic</c>. Every error arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="filter"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<FilterResult<dynamic>> ToListAsyncDynamic(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Filter filter,
        bool getQueryString,
        CancellationToken cancellationToken) =>
        FromQueryEngine.ToListAsyncDynamic(sources, filter, getQueryString, cancellationToken);

    /// <summary>
    /// Builds a dynamic summary query against the root source named by <see cref="Summary.From"/> in <paramref name="sources"/>.
    /// Any dynamic <see cref="Summary.Joins"/> resolve targets from the same dictionary.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> to apply, whose <c>From</c> names the root source.</param>
    /// <returns>The grouped, aggregated, ordered and paged query of dynamic rows, not yet run.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    public static IQueryable Summary(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary) =>
        FromQueryEngine.Summary(sources, summary);

    /// <summary>
    /// Executes a dynamic summary against the root source named by <see cref="Summary.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A <see cref="SummaryResult"/> with the grouped rows and pagination information.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    public static SummaryResult ToList(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary,
        bool getQueryString = false) =>
        FromQueryEngine.ToList(sources, summary, getQueryString);

    /// <summary>
    /// Asynchronously executes a dynamic summary against the root source named by <see cref="Summary.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <returns>A task for a <see cref="SummaryResult"/>. Every error arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    public static Task<SummaryResult> ToListAsync(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary,
        bool getQueryString = false) =>
        FromQueryEngine.ToListAsync(sources, summary, getQueryString, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes a dynamic summary against the root source named by <see cref="Summary.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for a <see cref="SummaryResult"/>. Every error arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<SummaryResult> ToListAsync(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary,
        CancellationToken cancellationToken) =>
        FromQueryEngine.ToListAsync(sources, summary, getQueryString: false, cancellationToken);

    /// <summary>
    /// Asynchronously executes a dynamic summary against the root source named by <see cref="Summary.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="summary">The <see cref="Classes.Complex.Summary"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="getQueryString">If true, includes the generated query string in the result.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>A task for a <see cref="SummaryResult"/>. Every error arrives in the task.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="summary"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="summary"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type, or a joined one, requires a policy context and none is in force.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<SummaryResult> ToListAsync(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Summary summary,
        bool getQueryString,
        CancellationToken cancellationToken) =>
        FromQueryEngine.ToListAsync(sources, summary, getQueryString, cancellationToken);

    /// <summary>
    /// Asynchronously executes a dynamic segment against the root source named by <see cref="Segment.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="segment">The <see cref="Classes.Complex.Segment"/> to apply, whose <c>From</c> names the root source.</param>
    /// <returns>
    /// A task for a <see cref="SegmentResult{T}"/> of <c>dynamic</c>. The rows are whole entities of the source's
    /// type, as the typed segment returns them, so a member outside <c>Selects</c> holds its default. Every
    /// error arrives in the task.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="segment"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="segment"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type requires a policy context and none is in force.</exception>
    public static Task<SegmentResult<dynamic>> ToListAsync(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Segment segment) =>
        FromQueryEngine.ToListAsync(sources, segment, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes a dynamic segment against the root source named by <see cref="Segment.From"/> in <paramref name="sources"/>.
    /// </summary>
    /// <param name="sources">The named sources, keyed by the name a request may write.</param>
    /// <param name="segment">The <see cref="Classes.Complex.Segment"/> to apply, whose <c>From</c> names the root source.</param>
    /// <param name="cancellationToken">Cancels the count and the read.</param>
    /// <returns>
    /// A task for a <see cref="SegmentResult{T}"/> of <c>dynamic</c>. The rows are whole entities of the source's
    /// type, as the typed segment returns them, so a member outside <c>Selects</c> holds its default. Every
    /// error arrives in the task.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sources"/> or <paramref name="segment"/> is null.</exception>
    /// <exception cref="LogicException">Thrown when <c>From</c> names no usable source, or <paramref name="segment"/> contains invalid data.</exception>
    /// <exception cref="PolicyException">Thrown when the source's row type requires a policy context and none is in force.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static Task<SegmentResult<dynamic>> ToListAsync(
        this IReadOnlyDictionary<string, IQueryable> sources,
        Segment segment,
        CancellationToken cancellationToken) =>
        FromQueryEngine.ToListAsync(sources, segment, cancellationToken);
}
