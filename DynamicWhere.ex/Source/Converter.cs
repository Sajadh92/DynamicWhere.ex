using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Optimization.Cache.Source;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Provides utility methods for constructing dynamic LINQ projection and predicate expressions, including support for
/// projecting selected fields and converting filter and sort conditions to dynamic query strings.
/// </summary>
/// <remarks>The methods in this class are intended for internal use in scenarios where dynamic query generation
/// is required, such as building LINQ expressions based on user-specified fields or conditions. These utilities support
/// navigation through nested properties and collections, and handle validation of property paths and condition
/// structures. All members are static and thread-safe.</remarks>
internal static class Converter
{
    /// <summary>
    /// Builds a strongly-typed projection expression that selects only the specified fields from type T,
    /// supporting direct properties, nested reference navigation properties, and collection navigations.
    /// </summary>
    /// <remarks>This method is typically used to construct dynamic projections for LINQ queries, such as when
    /// selecting a subset of properties from an entity. Nested properties can be specified using dot notation (e.g.,
    /// "Category.Name"). Fields not included in the list will not be populated in the resulting object.</remarks>
    /// <typeparam name="T">The type of the object to project. Must be a reference type.</typeparam>
    /// <param name="normalizedFields">A list of field paths, using dot notation for nested properties, that specify which fields to include in the
    /// projection. Each entry must be a non-empty string.</param>
    /// <returns>An expression that, when compiled and invoked, returns a new instance of T with only the specified fields
    /// populated. All other fields are set to their default values.</returns>
    public static Expression<Func<T, T>> BuildTypedSelectExpression<T>(List<string> normalizedFields) where T : class
    {
        // Define the parameter for the lambda expression.
        var param = Expression.Parameter(typeof(T), "e");

        // Gather requested fields into a tree by path segments.
        // Example: ["Id", "Name", "Category.Name", "Category.ParentCategory.Name"]
        // becomes a tree that can be projected recursively.
        var tree = new ProjectionNode(typeof(T));

        // Add each requested field path to the projection tree.
        foreach (var f in normalizedFields)
        {
            if (string.IsNullOrWhiteSpace(f))
            {
                continue;
            }

            tree.AddPath(f);
        }

        // Build the MemberInit expression recursively based on the projection tree.
        var body = BuildTypedMemberInitExpression(typeof(T), param, tree);

        // Return the final lambda expression.
        return Expression.Lambda<Func<T, T>>(body, param);
    }

    /// <summary>
    /// Recursively builds a <see cref="MemberInitExpression"/> that projects the specified scalar properties and
    /// navigation properties of an object based on the provided <see cref="ProjectionNode"/>.
    /// </summary>
    /// <remarks>This method recursively constructs projections for nested navigation properties and
    /// collections, including only the fields specified in the projection node. For collection navigation properties,
    /// only element types with a parameterless constructor are supported for projection. The method includes the
    /// 'Id' property by default for nested entities only when that property exists on the type. Properties that
    /// cannot be written to or do not meet the required criteria are skipped.</remarks>
    /// <param name="type">The type of the object to be projected. Must have a parameterless constructor for nested entity or complex type
    /// projections.</param>
    /// <param name="instance">The expression representing the instance from which property values are read.</param>
    /// <param name="node">The projection node that specifies which scalar and navigation properties to include in the projection.</param>
    /// <returns>A MemberInitExpression that initializes a new instance of the specified type with the selected properties and
    /// navigation properties populated according to the projection node.</returns>
    private static MemberInitExpression BuildTypedMemberInitExpression(Type type, Expression instance, ProjectionNode node)
    {
        var bindings = new List<MemberBinding>();

        // Scalars on this node — skip any that also appear as navigation children
        // to prevent duplicate MemberBinding when both "Category" and "Category.Name" are requested.
        foreach (var scalar in node.Scalars)
        {
            if (node.Children.ContainsKey(scalar))
            {
                continue;
            }

            var prop = CacheReflection.FindProperty(type, scalar);
            if (prop == null || !prop.CanWrite)
            {
                continue;
            }

            bindings.Add(Expression.Bind(prop, Expression.Property(instance, prop)));
        }

        // Children = reference navigations
        foreach (var (navName, childNode) in node.Children)
        {
            var navProp = CacheReflection.FindProperty(type, navName);
            if (navProp == null || !navProp.CanWrite)
            {
                continue;
            }

            var navType = navProp.PropertyType;
            if (navType == typeof(string) || navType.IsValueType)
            {
                // A path beneath a struct, a string or a date: ValueMembers decides what the row carries.
                if (ValueMembers.Bind(navProp, instance, childNode, BuildTypedMemberInitExpression) is { } bound)
                {
                    bindings.Add(bound);
                }

                continue;
            }

            if (CacheReflection.IsCollectionType(navType))
            {
                var elementType = CacheReflection.GetCollectionElementType(navType);
                if (elementType == null)
                {
                    continue;
                }

                // Scalar collections (e.g., List<string>) can be bound directly.
                if (elementType.IsValueType || elementType == typeof(string))
                {
                    // Scalars whole, and a collection of structs element by element: ValueMembers decides.
                    if (ValueMembers.BindElements(navProp, instance, childNode, elementType, BuildTypedMemberInitExpression) is { } elements)
                    {
                        bindings.Add(elements);
                    }

                    continue;
                }

                // Entity/complex collections: try to project selected fields onto element type.
                // Build: e.Nav.Select(x => new Element { ... }).ToList()
                if (elementType.GetConstructor(Type.EmptyTypes) is null)
                {
                    continue;
                }

                // Include Id by default for nested entities only when the type actually has one.
                if (CacheReflection.FindProperty(elementType, "Id") != null)
                {
                    childNode.Scalars.Add("Id");
                }

                var collectionAccess = Expression.Property(instance, navProp);
                var asQueryable = Expression.Call(
                    typeof(Queryable),
                    nameof(Queryable.AsQueryable),
                    new[] { elementType },
                    collectionAccess);

                var p = Expression.Parameter(elementType, "c");
                var childInit = BuildTypedMemberInitExpression(elementType, p, childNode);
                var selector = Expression.Lambda(childInit, p);

                var selectCall = Expression.Call(
                    typeof(Queryable),
                    nameof(Queryable.Select),
                    new[] { elementType, elementType },
                    asQueryable,
                    selector);

                var listType = typeof(List<>).MakeGenericType(elementType);
                var toListCall = Expression.Call(
                    typeof(Enumerable),
                    nameof(Enumerable.ToList),
                    new[] { elementType },
                    selectCall);

                // Only bind if the property can accept List<T> (common: ICollection<T>, IEnumerable<T>, List<T>)
                if (navType.IsAssignableFrom(listType))
                {
                    bindings.Add(Expression.Bind(navProp, toListCall));
                }

                continue;
            }

            if (navType.GetConstructor(Type.EmptyTypes) is null)
            {
                continue;
            }

            // Include Id by default for nested entities only when the type actually has one.
            if (CacheReflection.FindProperty(navType, "Id") != null)
            {
                childNode.Scalars.Add("Id");
            }

            var navAccess = Expression.Call(
                typeof(EF),
                nameof(EF.Property),
                new[] { navType },
                instance,
                Expression.Constant(navProp.Name));

            var nested = BuildTypedMemberInitExpression(navType, navAccess, childNode);

            // Safe null handling based on FK if available
            Expression navValue;
            var fkProp = CacheReflection.FindProperty(type, navName + "Id");
            if (fkProp != null)
            {
                var fkAccess = Expression.Property(instance, fkProp);
                var fkDefault = Expression.Default(fkProp.PropertyType);
                navValue = Expression.Condition(
                    Expression.Equal(fkAccess, fkDefault),
                    Expression.New(navType),
                    nested);
            }
            else
            {
                navValue = Expression.Condition(
                    Expression.Equal(navAccess, Expression.Constant(null, navType)),
                    Expression.New(navType),
                    nested);
            }

            bindings.Add(Expression.Bind(navProp, navValue));
        }

        return Expression.MemberInit(Expression.New(type), bindings);
    }

    /// <summary>
    /// Builds a complete Dynamic LINQ <c>new(...)</c> selector string for the specified fields,
    /// supporting direct scalar properties, whole navigation objects/collections, dotted reference
    /// navigation paths, and dotted paths through collection navigations via <c>Select</c> lambdas.
    /// </summary>
    /// <remarks>
    /// Examples of generated output:
    /// <list type="bullet">
    ///   <item><description><c>"Id"</c> → <c>new(Id)</c></description></item>
    ///   <item><description><c>"Category"</c> → <c>new(Category)</c></description></item>
    ///   <item><description><c>"Category.Name"</c> → <c>new(new(Category.Name as Name) as Category)</c></description></item>
    ///   <item><description><c>"Category.Vendors.Id"</c> → <c>new(new(Category.Vendors.Select(v0 =&gt; new(v0.Id as Id)) as Vendors) as Category)</c></description></item>
    /// </list>
    /// </remarks>
    /// <param name="normalizedFields">Validated, normalized field paths to include in the projection.</param>
    /// <param name="rootType">The CLR type of the root entity.</param>
    /// <returns>A complete <c>new(...)</c> Dynamic LINQ selector string ready for <c>IQueryable.Select(string)</c>.</returns>
    public static string BuildDynamicSelectString(List<string> normalizedFields, Type rootType) =>
        BuildDynamicSelectString(normalizedFields, rootType, inMemory: false);

    /// <summary>
    /// Builds the selector as <see cref="BuildDynamicSelectString(List{string}, Type)"/> does, asking about each
    /// object a path passes through when the rows are in memory.
    /// </summary>
    internal static string BuildDynamicSelectString(List<string> normalizedFields, Type rootType, bool inMemory)
    {
        var pairs = normalizedFields.Select(f => (fullPath: f, remaining: f)).ToList();
        string body = BuildDynamicSelectStringCore(
            pairs, rootType, isRoot: true, lambdaPrefix: null, lambdaDepth: 0, inMemory: inMemory);
        return $"new({body})";
    }

    /// <summary>
    /// Recursively builds the inner body of a Dynamic LINQ <c>new(...)</c> expression, handling
    /// reference navigation (nested objects), collection navigation (via <c>Select</c> lambdas),
    /// and scalar/terminal properties.
    /// </summary>
    /// <param name="fields">Pairs of (fullPath, remaining) where fullPath is the absolute root-relative path
    /// and remaining is the path suffix relative to the current nesting level.</param>
    /// <param name="currentType">The CLR type being projected at the current recursion level.</param>
    /// <param name="isRoot"><see langword="true"/> for the top-level call; terminal fields are emitted without an alias.
    /// <see langword="false"/> for nested calls; terminal fields are aliased with their segment name.</param>
    /// <param name="lambdaPrefix">The lambda parameter expression prefix (e.g., <c>"v0"</c>, <c>"v0.Product"</c>)
    /// when inside a collection <c>Select</c> lambda; <see langword="null"/> when at the root level or navigating
    /// through reference properties from the root.</param>
    /// <param name="lambdaDepth">Depth counter used to generate unique lambda parameter names (<c>v0</c>, <c>v1</c>, …)
    /// for nested collection traversals.</param>
    /// <param name="nullPropagateReferences">When true, wraps nested reference-type leaf properties in <c>np(...)</c> for in-memory null safety.</param>
    /// <param name="useCastForNullableValues">
    /// When true, lifts non-nullable value-type leaves to <see cref="Nullable{T}"/> with <c>(true ? expr : null)</c> instead of <c>np(expr)</c>.
    /// Over a joined row <c>np</c> also asks whether the row itself is null, which EF Core can only answer by reading every
    /// column of every joined source.
    /// </param>
    /// <param name="inMemory">When true, asks whether each object a path passes through is there before reading beneath it.</param>
    /// <param name="hops">The objects passed through since the root, or since the element of the innermost collection.</param>
    internal static string BuildDynamicSelectStringCore(
        List<(string fullPath, string remaining)> fields,
        Type currentType,
        bool isRoot,
        string? lambdaPrefix,
        int lambdaDepth,
        bool nullPropagateReferences = false,
        bool useCastForNullableValues = false,
        bool inMemory = false,
        List<string>? hops = null)
    {
        hops ??= new List<string>();

        var terminals = new List<(string fullPath, string remaining)>();
        var groups = new Dictionary<string, List<(string fullPath, string remaining)>>(StringComparer.Ordinal);

        foreach (var (fullPath, remaining) in fields)
        {
            int dotIndex = remaining.IndexOf('.');

            if (dotIndex == -1)
            {
                terminals.Add((fullPath, remaining));
            }
            else
            {
                string segment = remaining[..dotIndex];
                string newRemaining = remaining[(dotIndex + 1)..];

                if (!groups.TryGetValue(segment, out var list))
                {
                    list = new List<(string, string)>();
                    groups[segment] = list;
                }

                list.Add((fullPath, newRemaining));
            }
        }

        var parts = new List<string>();

        // Emit terminal (leaf) fields, skipping any whose name is also a navigation group key
        // to avoid duplicate property names when both "Category" and "Category.Name" are requested.
        foreach (var (fullPath, remaining) in terminals)
        {
            if (groups.ContainsKey(remaining))
            {
                continue;
            }

            string expr = lambdaPrefix != null ? $"{lambdaPrefix}.{remaining}" : fullPath;

            // Non-nullable value types (Guid, int, decimal, bool …) accessed through a reference
            // navigation that may be null via a LEFT JOIN must be wrapped with np() so Dynamic LINQ
            // produces the nullable variant (Guid?, int?, …) instead of the non-nullable struct.
            // Without this, EF Core throws "Nullable object must have a value" when materialising
            // a NULL SQL column.  Reference types (string, objects) are left as-is on EF Core and naturally
            // materialise as null when the parent navigation is absent; in memory over nullable joins,
            // nullPropagateReferences wraps them as well to prevent NullReferenceException.
            if (!isRoot && lambdaPrefix == null)
            {
                var prop = CacheReflection.FindProperty(currentType, remaining);
                if (prop != null)
                {
                    bool nonNullableVal = prop.PropertyType.IsValueType && Nullable.GetUnderlyingType(prop.PropertyType) == null;

                    if (nonNullableVal && useCastForNullableValues)
                    {
                        expr = $"(true ? {expr} : null)";
                    }
                    else if (nonNullableVal || nullPropagateReferences)
                    {
                        expr = $"np({expr})";
                    }
                    else if (inMemory)
                    {
                        expr = NullHops.OrNull(hops, expr);
                    }
                }
            }
            else if (hops.Count > 0 && CacheReflection.FindProperty(currentType, remaining) is { } leaf)
            {
                // Beneath a navigation of a collection's element, which is absent as any other can be.
                expr = inMemory ? NullHops.OrNull(hops, expr) : NullHops.Lifted(leaf.PropertyType, expr);
            }

            parts.Add(isRoot ? expr : $"{expr} as {remaining}");
        }

        // Emit navigation groups as nested new(...) or collection Select(...) projections.
        foreach (var (segment, subFields) in groups)
        {
            var segmentProp = CacheReflection.FindProperty(currentType, segment);
            var segmentType = segmentProp?.PropertyType ?? currentType;
            var elementType = CacheReflection.GetCollectionElementType(segmentType);

            if (elementType != null)
            {
                // Collection navigation: generate CollectionPath.Select(vN => new(inner)) as Segment.
                // When inside a lambda, the collection is accessed via the lambda prefix.
                // When not inside a lambda, the absolute collection path is extracted from fullPath.
                string collectionExpr = lambdaPrefix != null
                    ? $"{lambdaPrefix}.{segment}"
                    : subFields[0].fullPath[..(subFields[0].fullPath.Length - subFields[0].remaining.Length - 1)];

                string lambdaParam = $"v{lambdaDepth}";

                // Inside the collection lambda, paths are relative to the element (lambda parameter).
                var elementSubFields = subFields
                    .Select(f => (fullPath: f.remaining, f.remaining))
                    .ToList();

                string innerBody = BuildDynamicSelectStringCore(
                    elementSubFields, elementType, isRoot: false, lambdaPrefix: lambdaParam, lambdaDepth: lambdaDepth + 1,
                    nullPropagateReferences: false, inMemory: inMemory);

                string elements = $"{collectionExpr}.Select({lambdaParam} => new({innerBody}))";

                // A provider answers with no elements where the collection or its owner is missing.
                parts.Add($"{(inMemory ? NullHops.OrNull(hops.Append(collectionExpr).ToList(), elements) : elements)} as {segment}");
            }
            else
            {
                // Reference navigation: generate new(nested fields) as Segment.
                // Extend lambdaPrefix into this segment when inside a lambda.
                string? nestedPrefix = lambdaPrefix != null ? $"{lambdaPrefix}.{segment}" : null;

                string passed = nestedPrefix
                    ?? subFields[0].fullPath[..(subFields[0].fullPath.Length - subFields[0].remaining.Length - 1)];

                string nested = BuildDynamicSelectStringCore(
                    subFields, segmentType, isRoot: false, lambdaPrefix: nestedPrefix, lambdaDepth: lambdaDepth,
                    nullPropagateReferences: nullPropagateReferences, useCastForNullableValues: useCastForNullableValues,
                    inMemory: inMemory, hops: NullHops.CanBeNull(segmentType) ? hops.Append(passed).ToList() : hops);

                parts.Add($"new({nested}) as {segment}");
            }
        }

        return string.Join(", ", parts);
    }

    /// <summary>
    /// Converts a <see cref="Condition"/> into a dynamic LINQ predicate string.
    /// Supports navigation through nested properties and collections, automatically
    /// inserting Any(...) for collection navigations.
    /// </summary>
    /// <typeparam name="T">The root entity type being queried.</typeparam>
    /// <param name="condition">The condition to convert.</param>
    /// <returns>
    /// A dynamic LINQ predicate string enclosed in parentheses, suitable for <c>Where(string)</c>.
    /// </returns>
    /// <exception cref="LogicException">Thrown if the condition contains invalid data.</exception>
    public static string AsString<T>(this Condition condition) => condition.AsString<T>(inMemory: false);

    /// <summary>
    /// Converts a condition as <see cref="AsString{T}(Condition)"/> does, asking about each object its path passes
    /// through when the rows are in memory. What is beneath a missing one is null, as it is to a database.
    /// </summary>
    internal static string AsString<T>(this Condition condition, bool inMemory)
    {
        // Validate the condition.
        condition.Validate<T>();

        // Split the field into individual property names.
        string[] props = condition.Field!.Trim().Replace(" ", "").Split('.');

        Type type = typeof(T), parent = typeof(T);

        // Initialize variables to build the condition string.
        string conditionAsString = ""; int any = 0;

        // Where the innermost Any(...) begins, and the objects passed through since.
        int level = 0; List<string> hops = new();

        for (int i = 0; i < props.Length; i++)
        {
            string p = props[i];

            // Check if the parent is a collection type using cached lookup.
            if (CacheReflection.IsCollectionType(parent))
            {
                if (inMemory)
                {
                    conditionAsString = conditionAsString.Insert(level, $"{NullHops.Present(hops)} && ");
                    hops.Clear();
                }

                conditionAsString += $"Any(i{i} => "; level = conditionAsString.Length;
                conditionAsString += $"i{i}.{p}"; any++;
            }
            else
            {
                conditionAsString += p;
            }

            if (i < props.Length - 1)
            {
                // Since condition.Validate<T>() already validated the property path,
                // We know the property exists. Use cached lookup for type information only.
                type = parent = CacheReflection.FindProperty(type, p)!.PropertyType;

                if (NullHops.CanBeNull(type))
                {
                    hops.Add(conditionAsString[level..]);
                }

                // Append a dot for navigation to the next property.
                conditionAsString += ".";

                // Check if the current type is a collection and get its element type.
                var elementType = CacheReflection.GetCollectionElementType(type);
                if (elementType != null)
                {
                    type = elementType;
                }
            }
            else
            {
                // For the last property, build the actual condition string.
                string last = conditionAsString.Split(' ').Last().Trim();

                conditionAsString = conditionAsString[..^last.Length];

                // The member's own type goes with it: a date predicate cannot be written correctly
                // without knowing whether the member can be null and which of the two date types it
                // is. Validation has already resolved the path, so the lookup cannot miss.
                var member = CacheReflection.FindProperty(type, p)!;

                string built = Builder.BuildCondition(
                    condition.DataType,
                    condition.Operator,
                    last,
                    Normalizer.Normalize(condition.Values, condition.DataType, member.PropertyType),
                    member.PropertyType);

                if (inMemory && hops.Count > 0)
                {
                    built = condition.Operator == Operator.IsNull
                        ? $"(!({NullHops.Present(hops)}) || ({built}))"
                        : $"({NullHops.Present(hops)} && ({built}))";
                }

                conditionAsString += built;
            }
        }

        // Close any 'Any' lambda expressions.
        for (int i = 0; i < any; i++)
        {
            conditionAsString += ")";
        }

        return $"({conditionAsString})";
    }

    /// <summary>
    /// Converts a <see cref="ConditionGroup"/> into its dynamic LINQ predicate string representation.
    /// Child conditions and subgroups are combined using the group's <see cref="Connector"/>.
    /// </summary>
    /// <typeparam name="T">The root entity type to validate the conditions against.</typeparam>
    /// <param name="group">The <see cref="ConditionGroup"/> to convert.</param>
    /// <returns>
    /// A dynamic LINQ predicate string enclosed in parentheses, or an empty string when the group has no conditions.
    /// </returns>
    /// <exception cref="LogicException">Thrown when the group or its members are invalid (e.g., duplicate Sort values).</exception>
    public static string AsString<T>(this ConditionGroup group) => group.AsString<T>(inMemory: false);

    /// <inheritdoc cref="AsString{T}(Condition, bool)" />
    internal static string AsString<T>(this ConditionGroup group, bool inMemory)
    {
        // Validate the ConditionGroup.
        group.Validate();

        // Define the connector based on the Connector enum.
        string connector = group.Connector switch
        {
            Connector.And => " && ",
            Connector.Or => " || ",
            _ => string.Empty
        };

        List<string> conditions = new();

        // Iterate through and convert each Condition in the group.
        foreach (Condition condition in group.Conditions.OrderBy(x => x.Sort))
        {
            string conditionAsString = condition.AsString<T>(inMemory);

            // Add non-empty condition strings to the list.
            if (!string.IsNullOrWhiteSpace(conditionAsString))
            {
                conditions.Add(conditionAsString);
            }
        }

        // Iterate through and convert each sub ConditionGroup in the group.
        foreach (ConditionGroup subGroup in group.SubConditionGroups.OrderBy(x => x.Sort))
        {
            string subGroupConditionsAsString = subGroup.AsString<T>(inMemory);

            // Add non-empty sub-group condition strings to the list.
            if (!string.IsNullOrWhiteSpace(subGroupConditionsAsString))
            {
                conditions.Add(subGroupConditionsAsString);
            }
        }

        // Combine conditions using the specified connector.
        if (conditions.Any())
        {
            return $"({string.Join(connector, conditions)})";
        }

        return string.Empty;
    }

    /// <summary>
    /// Converts a <see cref="GroupBy"/> instance into a dynamic LINQ GroupBy and Select expression string.
    /// </summary>
    /// <typeparam name="T">The type used to validate field names and aggregations.</typeparam>
    /// <param name="groupBy">The <see cref="GroupBy"/> instance to convert.</param>
    /// <returns>
    /// A tuple containing:
    /// - GroupByString: The dynamic LINQ GroupBy key selector (e.g., "new { Field1, Field2 }")
    /// - SelectString: The dynamic LINQ Select projection including grouping fields and aggregations
    /// </returns>
    /// <exception cref="LogicException">Thrown if validation fails or fields/aggregations are invalid.</exception>
    public static (string GroupByString, string SelectString) AsString<T>(this GroupBy groupBy) =>
        groupBy.AsString<T>(inMemory: false);

    /// <summary>
    /// Converts a grouping as <see cref="AsString{T}(GroupBy)"/> does, asking about each object a path passes
    /// through when the rows are in memory.
    /// </summary>
    internal static (string GroupByString, string SelectString) AsString<T>(this GroupBy groupBy, bool inMemory)
    {
        // Validate the GroupBy
        groupBy.Validate<T>();

        // Build the GroupBy key selector
        string Value(string? field) => NullHops.Value(typeof(T), field!, inMemory);

        // Each part of a key of several fields is named by its place: named by the member it ends on, as the
        // parser would, Name and Category.Name were one name twice.
        string groupByString = groupBy.Fields.Count == 1
            ? Value(groupBy.Fields[0])
            : $"new ({string.Join(", ", groupBy.Fields.Select((field, i) => $"{Value(field)} as k{i}"))})";

        // Build the Select projection
        var selectParts = new List<string>();

        // Add grouping fields to select
        // Aliases must be valid identifiers, so a dotted path (e.g., "CreatedAt.Year") loses its dots.
        if (groupBy.Fields.Count == 1)
        {
            // Single field: use Key directly; sanitize alias in case the field is a dotted path
            selectParts.Add($"Key as {groupBy.Fields[0].Replace(".", "")}");
        }
        else
        {
            // Multiple fields: access Key by place; sanitize alias for dotted paths
            for (int i = 0; i < groupBy.Fields.Count; i++)
            {
                selectParts.Add($"Key.k{i} as {groupBy.Fields[i].Replace(".", "")}");
            }
        }

        // Add aggregations to select
        foreach (var aggregate in groupBy.AggregateBy)
        {
            string aggregationExpression = aggregate.Aggregator switch
            {
                Aggregator.Count => "Count()",
                Aggregator.CountDistinct => $"Select({Value(aggregate.Field)}).Distinct().Count()",
                Aggregator.Sumation => $"Sum({Value(aggregate.Field)})",
                Aggregator.Average => $"Average({Value(aggregate.Field)})",
                Aggregator.Minimum => $"Min({Value(aggregate.Field)})",
                Aggregator.Maximum => $"Max({Value(aggregate.Field)})",
                // $ is the current element; the library parses with the "it" keyword switched off.
                Aggregator.FirstOrDefault => $"Select({Value(aggregate.Field)}).OrderBy($).FirstOrDefault()",
                Aggregator.LastOrDefault => $"Select({Value(aggregate.Field)}).OrderByDescending($).FirstOrDefault()",
                _ => throw new LogicException(ErrorCode.UnsupportedAggregatorForType(
                    aggregate.Aggregator.ToString(),
                    "Unknown"))
            };

            selectParts.Add($"{aggregationExpression} as {aggregate.Alias}");
        }

        string selectString = $"new ({string.Join(", ", selectParts)})";

        return (groupByString, selectString);
    }

    /// <summary>
    /// Converts an <see cref="OrderBy"/> instance into a dynamic LINQ order-by expression string.
    /// Supports navigation through nested properties and collections, automatically aggregating
    /// collection segments so the path resolves to a single comparable value.
    /// </summary>
    /// <typeparam name="T">The type used to validate the field name.</typeparam>
    /// <param name="order">The <see cref="OrderBy"/> instance to convert.</param>
    /// <returns>
    /// A dynamic LINQ order-by expression such as <c>"Name asc"</c>, <c>"Age desc"</c>,
    /// or <c>"Tags.Min(Value) asc"</c> for paths that traverse a collection.
    /// </returns>
    /// <exception cref="LogicException">Thrown if the field name is invalid or empty.</exception>
    public static string AsString<T>(this OrderBy order) => order.AsString<T>(inMemory: false);

    /// <summary>
    /// Converts an order as <see cref="AsString{T}(OrderBy)"/> does, asking about each object its path passes
    /// through when the rows are in memory.
    /// </summary>
    internal static string AsString<T>(this OrderBy order, bool inMemory)
    {
        order.Validate<T>();

        return $"{BuildOrderPath(typeof(T), order.Field!, order.Direction, inMemory)} " +
               $"{(order.Direction == Direction.Ascending ? "asc" : "desc")}";
    }

    /// <summary>
    /// Builds the dynamic LINQ expression used to sort by a (possibly nested) property path.
    /// </summary>
    /// <remarks>
    /// A path that never crosses a collection is emitted unchanged (e.g. <c>"Category.Name"</c>).
    /// A path that crosses a collection cannot be emitted verbatim — <c>List&lt;Tag&gt;</c> has no
    /// <c>Value</c> member — so each collection segment is aggregated down to a single value:
    /// the smallest element when sorting ascending, the largest when sorting descending
    /// (e.g. <c>"Tags.Value"</c> → <c>"Tags.Min(Value)"</c> ascending, <c>"Tags.Max(Value)"</c> descending).
    /// </remarks>
    /// <param name="rootType">The CLR type of the root entity.</param>
    /// <param name="field">The validated, normalized property path.</param>
    /// <param name="direction">The sort direction, which selects the aggregate applied to collections.</param>
    /// <param name="inMemory">Whether to ask about each object the path passes through before reading beneath it.</param>
    /// <returns>A dynamic LINQ expression that resolves to a single comparable value.</returns>
    /// <exception cref="LogicException">
    /// Thrown when the path ends on a collection whose elements are not simple values, leaving nothing to sort by.
    /// </exception>
    internal static string BuildOrderPath(Type rootType, string field, Direction direction, bool inMemory = false)
    {
        string[] props = field.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Walk the path once to resolve the terminal type and learn whether a collection is crossed.
        // The path was already validated, so every segment is known to exist.
        Type type = rootType;
        bool crossesCollection = false, endsOnCollection = false;

        foreach (string prop in props)
        {
            Type propType = CacheReflection.FindProperty(type, prop)!.PropertyType;
            Type? elementType = CacheReflection.GetCollectionElementType(propType);

            endsOnCollection = elementType != null;

            if (elementType != null)
            {
                crossesCollection = true;
            }

            type = elementType ?? propType;
        }

        // No collection in the path: the property path is already a valid ordering expression.
        if (!crossesCollection)
        {
            return inMemory ? NullHops.OrNull(NullHops.Of(rootType, field)!, field) : field;
        }

        // Ordering by a collection of entities is meaningless — there is no single value to compare.
        if (endsOnCollection && !CacheReflection.IsSimpleType(type))
        {
            throw new LogicException(ErrorCode.OrderFieldCannotEndOnComplexCollection(field));
        }

        // Min/Max over an empty collection throws "Sequence contains no elements" in LINQ to Objects
        // when the value is a non-nullable value type (int, decimal, DateTime …). DefaultIfEmpty()
        // substitutes the type default so in-memory queries keep working. Reference and nullable
        // types already yield null for an empty collection, so they use the leaner aggregate form
        // that translates to a plain correlated MIN/MAX subquery.
        bool defaultIfEmpty = type.IsValueType && Nullable.GetUnderlyingType(type) == null;

        string aggregate = direction == Direction.Ascending ? "Min" : "Max";

        return BuildOrderPathCore(rootType, props, 0, aggregate, defaultIfEmpty, inMemory);
    }

    /// <summary>
    /// Recursively builds the ordering expression for the path segments starting at <paramref name="index"/>,
    /// relative to <paramref name="type"/>.
    /// </summary>
    /// <param name="type">The CLR type the remaining segments are resolved against.</param>
    /// <param name="props">All segments of the property path.</param>
    /// <param name="index">The index of the first segment to emit.</param>
    /// <param name="aggregate">The aggregate applied at each collection segment (<c>Min</c> or <c>Max</c>).</param>
    /// <param name="defaultIfEmpty">Whether empty collections need a default value substituted.</param>
    /// <param name="inMemory">Whether to ask about each object the path passes through.</param>
    /// <returns>A dynamic LINQ expression relative to <paramref name="type"/>.</returns>
    private static string BuildOrderPathCore(
        Type type, string[] props, int index, string aggregate, bool defaultIfEmpty, bool inMemory)
    {
        string path = string.Empty;
        List<string> hops = new();

        string Read(string expression) => inMemory ? NullHops.OrNull(hops, expression) : expression;

        for (int i = index; i < props.Length; i++)
        {
            path = path.Length == 0 ? props[i] : $"{path}.{props[i]}";

            Type propType = CacheReflection.FindProperty(type, props[i])!.PropertyType;
            Type? elementType = CacheReflection.GetCollectionElementType(propType);

            if (NullHops.CanBeNull(propType) && (elementType != null || i < props.Length - 1))
            {
                hops.Add(path);
            }

            // Reference navigation or scalar: keep extending the dotted path.
            if (elementType == null)
            {
                type = propType;
                continue;
            }

            // Collection of simple values at the end of the path (e.g. List<string>):
            // aggregate the elements themselves.
            if (i == props.Length - 1)
            {
                return Read(defaultIfEmpty
                    ? $"{path}.DefaultIfEmpty().{aggregate}()"
                    : $"{path}.{aggregate}()");
            }

            // Collection segment: aggregate the remaining path over its elements.
            string inner = BuildOrderPathCore(elementType, props, i + 1, aggregate, defaultIfEmpty, inMemory);

            return Read(defaultIfEmpty
                ? $"{path}.Select({inner}).DefaultIfEmpty().{aggregate}()"
                : $"{path}.{aggregate}({inner})");
        }

        return Read(path);
    }

    /// <summary>
    /// Converts a <see cref="Condition"/> inside a HAVING clause into a dynamic LINQ predicate string.
    /// The condition's field is treated as an aggregate-by alias (already validated by <see cref="Validator"/>).
    /// </summary>
    /// <param name="condition">The <see cref="Condition"/> to convert.</param>
    /// <returns>A dynamic LINQ predicate snippet enclosed in parentheses.</returns>
    /// <param name="aliasTypes">
    /// Each alias with the type it stands for, from <c>GroupBy.AliasTypes</c>. Without it a date
    /// condition keeps the shape it had before the builder learned member types.
    /// </param>
    public static string AsHavingString(
        this Condition condition, IReadOnlyDictionary<string, Type?>? aliasTypes = null)
    {
        condition.Values ??= new List<object>();

        Type? aliasType = null;
        aliasTypes?.TryGetValue(condition.Field!, out aliasType);

        return $"({Builder.BuildCondition(condition.DataType, condition.Operator, condition.Field!, Normalizer.Normalize(condition.Values, condition.DataType, aliasType), aliasType)})";
    }

    /// <summary>
    /// Converts a <see cref="ConditionGroup"/> used as a HAVING clause into its dynamic LINQ predicate string.
    /// Condition fields reference aggregate-by aliases rather than entity properties.
    /// </summary>
    /// <param name="group">The <see cref="ConditionGroup"/> to convert.</param>
    /// <returns>
    /// A dynamic LINQ predicate string enclosed in parentheses, or an empty string when the group has no conditions.
    /// </returns>
    /// <param name="aliasTypes">Each alias with the type it stands for; see the condition overload.</param>
    public static string AsHavingString(
        this ConditionGroup group, IReadOnlyDictionary<string, Type?>? aliasTypes = null)
    {
        // Validate structure (duplicate sort values, etc.).
        group.Validate();

        string connector = group.Connector switch
        {
            Connector.And => " && ",
            Connector.Or => " || ",
            _ => string.Empty
        };

        var conditions = new List<string>();

        foreach (Condition condition in group.Conditions.OrderBy(x => x.Sort))
        {
            string conditionAsString = condition.AsHavingString(aliasTypes);

            if (!string.IsNullOrWhiteSpace(conditionAsString))
            {
                conditions.Add(conditionAsString);
            }
        }

        foreach (ConditionGroup subGroup in group.SubConditionGroups.OrderBy(x => x.Sort))
        {
            string subGroupAsString = subGroup.AsHavingString(aliasTypes);

            if (!string.IsNullOrWhiteSpace(subGroupAsString))
            {
                conditions.Add(subGroupAsString);
            }
        }

        if (conditions.Any())
        {
            return $"({string.Join(connector, conditions)})";
        }

        return string.Empty;
    }
}

/// <summary>
/// Represents a node in a projection tree, describing which scalar properties and child projections are included for a
/// given type.
/// </summary>
/// <remarks>A ProjectionNode is used to build and navigate a hierarchical structure that specifies which
/// properties of an object graph should be included in a projection. Each node corresponds to a specific type and
/// tracks both scalar property names and nested child projections. This is typically used in scenarios such as
/// selective data shaping or serialization, where only certain fields of an object and its children are
/// required.</remarks>
internal sealed class ProjectionNode
{
    /// <summary>
    /// Gets the runtime type of the current instance.
    /// </summary>
    public Type Type { get; }

    /// <summary>
    /// Gets the collection of scalar value names used by this instance.
    /// </summary>
    /// <remarks>The collection is case-sensitive and does not allow duplicate entries. Modifications to the
    /// returned set affect the scalars recognized by this instance.</remarks>
    public HashSet<string> Scalars { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the collection of child projection nodes associated with this node.
    /// </summary>
    /// <remarks>The collection uses case-sensitive string keys based on ordinal comparison. The returned
    /// dictionary is read-only; to modify the set of children, use the appropriate methods on the parent node, if
    /// available.</remarks>
    public Dictionary<string, ProjectionNode> Children { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the ProjectionNode class for the specified type.
    /// </summary>
    /// <param name="type">The type to associate with this projection node. Cannot be null.</param>
    public ProjectionNode(Type type) => Type = type;

    /// <summary>
    /// Adds a hierarchical path to the current structure using a dot-delimited string.
    /// </summary>
    /// <param name="path">A string representing the path to add, with segments separated by periods ('.'). Leading, trailing, and
    /// consecutive periods are ignored.</param>
    public void AddPath(string path)
    {
        var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Add(parts, 0);
    }

    /// <summary>
    /// Adds a scalar or child node to the projection tree based on the specified path segments.
    /// </summary>
    /// <remarks>If the specified path does not correspond to a valid property on the current node's type, the
    /// method does not add a node for that segment. This method is intended for internal use when building or extending
    /// the projection tree structure.</remarks>
    /// <param name="parts">An array of strings representing the path segments to add to the projection tree. Cannot be null.</param>
    /// <param name="index">The zero-based index in the parts array indicating the current segment to process. Must be greater than or equal
    /// to 0 and less than or equal to the length of parts.</param>
    private void Add(string[] parts, int index)
    {
        if (index >= parts.Length)
        {
            return;
        }

        var head = parts[index];
        if (index == parts.Length - 1)
        {
            Scalars.Add(head);
            return;
        }

        if (!Children.TryGetValue(head, out var child))
        {
            // Infer child type from property.
            var prop = CacheReflection.FindProperty(Type, head);
            if (prop == null)
            {
                return;
            }

            var nodeType = prop.PropertyType;
            var elementType = CacheReflection.GetCollectionElementType(nodeType);
            if (elementType != null)
            {
                nodeType = elementType;
            }
            child = new ProjectionNode(nodeType);
            Children[head] = child;
        }

        child.Add(parts, index + 1);
    }
}
