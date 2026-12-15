using System.Collections;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Optimization.Cache.Source;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Composes dynamic <c>INNER JOIN</c> (<see cref="Queryable.Join{TOuter,TInner,TKey,TResult}(IQueryable{TOuter},IEnumerable{TInner},Expression{Func{TOuter,TKey}},Expression{Func{TInner,TKey}},Expression{Func{TOuter,TInner,TResult}})"/>)
/// and <c>LEFT JOIN</c> (<c>GroupJoin</c> + <c>SelectMany</c> + <c>DefaultIfEmpty</c>) expression trees onto a root <see cref="IQueryable{T}"/>
/// using static generic carrier types (<c>DwJoinRow</c> / <c>DwJoinNode</c>) and compiler-generated anonymous composite keys,
/// requiring zero runtime <c>Reflection.Emit</c> allocations of its own. The projection that follows still emits
/// one row type for each distinct set of column names, a caller's aliases among them, as every dynamic projection does.
/// </summary>
internal static class JoinComposer
{
    private static readonly Type[] FlatCarrierTypes =
    {
        typeof(DwJoinRow<,>),
        typeof(DwJoinRow<,,>),
        typeof(DwJoinRow<,,,>),
        typeof(DwJoinRow<,,,,>),
        typeof(DwJoinRow<,,,,,>),
        typeof(DwJoinRow<,,,,,,>),
        typeof(DwJoinRow<,,,,,,,>),
        typeof(DwJoinRow<,,,,,,,,>)
    };

    // Compiler-generated open generic anonymous types for composite join keys and GroupJoin transparent identifiers.
    private static readonly Type OpenGroupWrapperType =
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, object>>)((o, g) => new { Outer = o, Group = g }));

    // One flat type per number of key columns, from two. EF Core compares the arguments of a key's constructor one
    // by one and goes no deeper, so a key nesting another inside it loses every column past the first.
    private static readonly Type[] OpenAnonKeys =
    {
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, object>>)((a, b) => new { K1 = a, K2 = b })),
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, int, object>>)((a, b, c) => new { K1 = a, K2 = b, K3 = c })),
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, int, int, object>>)(
            (a, b, c, d) => new { K1 = a, K2 = b, K3 = c, K4 = d })),
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, int, int, int, object>>)(
            (a, b, c, d, e) => new { K1 = a, K2 = b, K3 = c, K4 = d, K5 = e })),
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, int, int, int, int, object>>)(
            (a, b, c, d, e, f) => new { K1 = a, K2 = b, K3 = c, K4 = d, K5 = e, K6 = f })),
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, int, int, int, int, int, object>>)(
            (a, b, c, d, e, f, g) => new { K1 = a, K2 = b, K3 = c, K4 = d, K5 = e, K6 = f, K7 = g })),
        ExtractAnonymousOpenGeneric((Expression<Func<int, int, int, int, int, int, int, int, object>>)(
            (a, b, c, d, e, f, g, h) => new { K1 = a, K2 = b, K3 = c, K4 = d, K5 = e, K6 = f, K7 = g, K8 = h }))
    };

    private static readonly MethodInfo QueryableJoin4 = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Queryable.Join) && m.GetParameters().Length == 5);

    private static readonly MethodInfo QueryableJoin5Comparer = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Queryable.Join) && m.GetParameters().Length == 6);

    private static readonly MethodInfo QueryableGroupJoin4 = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Queryable.GroupJoin) && m.GetParameters().Length == 5);

    private static readonly MethodInfo QueryableGroupJoin5Comparer = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Queryable.GroupJoin) && m.GetParameters().Length == 6);

    private static readonly MethodInfo QueryableSelectManyCollection = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m =>
            m.Name == nameof(Queryable.SelectMany)
            && m.GetParameters().Length == 3
            && m.GetGenericArguments().Length == 3
            && IsCollectionSelectorWithoutIndex(m.GetParameters()[1].ParameterType));

    private static readonly MethodInfo QueryableSelect = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m =>
            m.Name == nameof(Queryable.Select)
            && m.GetParameters().Length == 2
            && IsSimpleSelectorWithoutIndex(m.GetParameters()[1].ParameterType));

    private static readonly MethodInfo QueryableWhere = typeof(Queryable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m =>
            m.Name == nameof(Queryable.Where)
            && m.GetParameters().Length == 2
            && IsSimplePredicateWithoutIndex(m.GetParameters()[1].ParameterType));

    private static readonly MethodInfo EnumerableDefaultIfEmpty = typeof(Enumerable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Enumerable.DefaultIfEmpty) && m.GetParameters().Length == 1);

    /// <summary>
    /// Composes all validated joins in <paramref name="scope"/> sequentially onto <paramref name="rootQuery"/>.
    /// </summary>
    /// <param name="rootQuery">The root entity query.</param>
    /// <param name="scope">The validated join scope.</param>
    /// <param name="sourceOverrides">
    /// Optional per-join index overrides for inner <see cref="IQueryable"/> sources (used by the policy layer
    /// to supply <c>AsNoTracking()</c> and forced-predicate-scoped inner queries without mutating caller sources).
    /// </param>
    /// <returns>The composed carrier <see cref="IQueryable"/>.</returns>
    internal static IQueryable Compose(
        IQueryable rootQuery,
        JoinScope scope,
        IReadOnlyDictionary<int, IQueryable>? sourceOverrides = null)
    {
        if (!scope.HasJoins)
        {
            return rootQuery;
        }

        bool isInMemory = rootQuery.Provider is EnumerableQuery;
        bool useFlatCarrier = scope.Entries.Count <= JoinScope.MaxFlatJoins;
        IQueryable currentQuery = rootQuery;

        List<Type> joinedTypesSoFar = new(scope.Entries.Count);

        for (int step = 0; step < scope.Entries.Count; step++)
        {
            JoinScopeEntry entry = scope.Entries[step];
            IQueryable innerQuery = sourceOverrides is not null && sourceOverrides.TryGetValue(entry.Index, out IQueryable? overridden)
                ? overridden
                : entry.Source ?? throw new InvalidOperationException($"Join '{entry.Alias}' carries no executable IQueryable source.");

            Type outerType = currentQuery.ElementType;
            Type innerType = entry.TargetType;

            // EF Core translates anonymous-type composite key equality using C# null semantics
            // ((a.K == b.K) OR (a.K IS NULL AND b.K IS NULL)). Pre-excluding inner rows with NULL
            // join keys enforces true SQL ON equality (where NULL never matches NULL) for both Inner and Left joins.
            bool[] coalesced = Array.Empty<bool>();

            if (!isInMemory && entry.Conditions.Count > 1)
            {
                bool[] rightEmpty = entry.Conditions
                    .Select(cond => MayBeNull(cond.Right, innerQuery, ownerMayBeMissing: false))
                    .ToArray();

                innerQuery = ExcludeNullCompositeInnerKeys(innerQuery, innerType, entry.Conditions, rightEmpty);
                coalesced = entry.Conditions
                    .Select((cond, index) => rightEmpty[index]
                        && LeftMayBeNull(rootQuery, scope, cond.Left)
                        && Stand(cond.UnifiedKeyType) is not null)
                    .ToArray();
            }

            joinedTypesSoFar.Add(innerType);

            Type nextCarrierType = BuildCarrierType(scope.RootType, joinedTypesSoFar, useFlatCarrier);

            (LambdaExpression outerKeyLambda, LambdaExpression innerKeyLambda, Type keyType) =
                BuildKeySelectors(outerType, innerType, step, entry.Conditions, useFlatCarrier, isInMemory, coalesced);

            currentQuery = entry.Join.Type == JoinType.Left
                ? ComposeLeftJoin(
                    currentQuery,
                    innerQuery,
                    outerType,
                    innerType,
                    keyType,
                    nextCarrierType,
                    step,
                    useFlatCarrier,
                    isInMemory,
                    outerKeyLambda,
                    innerKeyLambda)
                : ComposeInnerJoin(
                    currentQuery,
                    innerQuery,
                    outerType,
                    innerType,
                    keyType,
                    nextCarrierType,
                    step,
                    useFlatCarrier,
                    isInMemory,
                    outerKeyLambda,
                    innerKeyLambda);
        }

        return currentQuery;
    }

    /// <summary>
    /// Projects the root entity <typeparamref name="TRoot"/> back out of a composed carrier query.
    /// </summary>
    internal static IQueryable<TRoot> SelectRoot<TRoot>(IQueryable carrierQuery, JoinScope scope)
        where TRoot : class
    {
        if (!scope.HasJoins)
        {
            return (IQueryable<TRoot>)carrierQuery;
        }

        Type carrierType = carrierQuery.ElementType;
        ParameterExpression param = Expression.Parameter(carrierType, "c");
        Expression rootAccess = NavigatePath(param, scope.GetCarrierPrefix(null));
        LambdaExpression selector = Expression.Lambda(rootAccess, param);

        Expression call = Expression.Call(
            null,
            QueryableSelect.MakeGenericMethod(carrierType, typeof(TRoot)),
            carrierQuery.Expression,
            Expression.Quote(selector));

        return carrierQuery.Provider.CreateQuery<TRoot>(call);
    }

    private static IQueryable ComposeInnerJoin(
        IQueryable outerQuery,
        IQueryable innerQuery,
        Type outerType,
        Type innerType,
        Type keyType,
        Type nextCarrierType,
        int step,
        bool useFlatCarrier,
        bool isInMemory,
        LambdaExpression outerKeyLambda,
        LambdaExpression innerKeyLambda)
    {
        ParameterExpression outerParam = Expression.Parameter(outerType, "o");
        ParameterExpression innerParam = Expression.Parameter(innerType, "i");

        Expression carrierInit = BuildCarrierInitializer(
            nextCarrierType,
            outerParam,
            innerParam,
            step,
            useFlatCarrier);

        LambdaExpression resultSelector = Expression.Lambda(carrierInit, outerParam, innerParam);

        Expression joinCall;

        if (isInMemory)
        {
            object comparer = SqlNullRejectingComparerFactory.For(keyType);
            Type comparerInterface = typeof(IEqualityComparer<>).MakeGenericType(keyType);

            joinCall = Expression.Call(
                null,
                QueryableJoin5Comparer.MakeGenericMethod(outerType, innerType, keyType, nextCarrierType),
                outerQuery.Expression,
                innerQuery.Expression,
                Expression.Quote(outerKeyLambda),
                Expression.Quote(innerKeyLambda),
                Expression.Quote(resultSelector),
                Expression.Constant(comparer, comparerInterface));
        }
        else
        {
            joinCall = Expression.Call(
                null,
                QueryableJoin4.MakeGenericMethod(outerType, innerType, keyType, nextCarrierType),
                outerQuery.Expression,
                innerQuery.Expression,
                Expression.Quote(outerKeyLambda),
                Expression.Quote(innerKeyLambda),
                Expression.Quote(resultSelector));
        }

        return outerQuery.Provider.CreateQuery(joinCall);
    }

    private static IQueryable ComposeLeftJoin(
        IQueryable outerQuery,
        IQueryable innerQuery,
        Type outerType,
        Type innerType,
        Type keyType,
        Type nextCarrierType,
        int step,
        bool useFlatCarrier,
        bool isInMemory,
        LambdaExpression outerKeyLambda,
        LambdaExpression innerKeyLambda)
    {
        Type innerSeqType = typeof(IEnumerable<>).MakeGenericType(innerType);
        Type wrapperType = OpenGroupWrapperType.MakeGenericType(outerType, innerSeqType);
        ConstructorInfo wrapperCtor = wrapperType.GetConstructors()[0];
        PropertyInfo wrapperOuterProp = wrapperType.GetProperty("Outer")!;
        PropertyInfo wrapperGroupProp = wrapperType.GetProperty("Group")!;

        ParameterExpression outerParam = Expression.Parameter(outerType, "o");
        ParameterExpression groupParam = Expression.Parameter(innerSeqType, "g");

        NewExpression wrapperNew = Expression.New(
            wrapperCtor,
            new Expression[] { outerParam, groupParam },
            new MemberInfo[] { wrapperOuterProp, wrapperGroupProp });

        LambdaExpression groupResultSelector = Expression.Lambda(wrapperNew, outerParam, groupParam);

        Expression groupJoinCall;

        if (isInMemory)
        {
            object comparer = SqlNullRejectingComparerFactory.For(keyType);
            Type comparerInterface = typeof(IEqualityComparer<>).MakeGenericType(keyType);

            groupJoinCall = Expression.Call(
                null,
                QueryableGroupJoin5Comparer.MakeGenericMethod(outerType, innerType, keyType, wrapperType),
                outerQuery.Expression,
                innerQuery.Expression,
                Expression.Quote(outerKeyLambda),
                Expression.Quote(innerKeyLambda),
                Expression.Quote(groupResultSelector),
                Expression.Constant(comparer, comparerInterface));
        }
        else
        {
            groupJoinCall = Expression.Call(
                null,
                QueryableGroupJoin4.MakeGenericMethod(outerType, innerType, keyType, wrapperType),
                outerQuery.Expression,
                innerQuery.Expression,
                Expression.Quote(outerKeyLambda),
                Expression.Quote(innerKeyLambda),
                Expression.Quote(groupResultSelector));
        }

        ParameterExpression wrapperParam = Expression.Parameter(wrapperType, "w");
        ParameterExpression subInnerParam = Expression.Parameter(innerType, "i");

        Expression defaultIfEmptyCall = Expression.Call(
            null,
            EnumerableDefaultIfEmpty.MakeGenericMethod(innerType),
            Expression.Property(wrapperParam, wrapperGroupProp));

        LambdaExpression collectionSelector = Expression.Lambda(defaultIfEmptyCall, wrapperParam);

        Expression outerFromWrapper = Expression.Property(wrapperParam, wrapperOuterProp);
        Expression carrierInit = BuildCarrierInitializer(
            nextCarrierType,
            outerFromWrapper,
            subInnerParam,
            step,
            useFlatCarrier);

        LambdaExpression selectManyResultSelector = Expression.Lambda(carrierInit, wrapperParam, subInnerParam);

        Expression selectManyCall = Expression.Call(
            null,
            QueryableSelectManyCollection.MakeGenericMethod(wrapperType, innerType, nextCarrierType),
            groupJoinCall,
            Expression.Quote(collectionSelector),
            Expression.Quote(selectManyResultSelector));

        return outerQuery.Provider.CreateQuery(selectManyCall);
    }

    private static Type BuildCarrierType(Type rootType, List<Type> joinedTypes, bool useFlatCarrier)
    {
        if (useFlatCarrier)
        {
            Type openCarrier = FlatCarrierTypes[joinedTypes.Count - 1];
            Type[] typeArgs = new Type[joinedTypes.Count + 1];
            typeArgs[0] = rootType;

            for (int i = 0; i < joinedTypes.Count; i++)
            {
                typeArgs[i + 1] = joinedTypes[i];
            }

            return openCarrier.MakeGenericType(typeArgs);
        }

        Type current = rootType;

        foreach (Type joined in joinedTypes)
        {
            current = typeof(DwJoinNode<,>).MakeGenericType(current, joined);
        }

        return current;
    }

    private static Expression BuildCarrierInitializer(
        Type nextCarrierType,
        Expression outerExpr,
        Expression innerExpr,
        int step,
        bool useFlatCarrier)
    {
        if (!useFlatCarrier)
        {
            PropertyInfo leftProp = nextCarrierType.GetProperty(nameof(DwJoinNode<object, object>.Left))!;
            PropertyInfo rightProp = nextCarrierType.GetProperty(nameof(DwJoinNode<object, object>.Right))!;

            return Expression.MemberInit(
                Expression.New(nextCarrierType),
                Expression.Bind(leftProp, outerExpr),
                Expression.Bind(rightProp, innerExpr));
        }

        List<MemberBinding> bindings = new(step + 2);
        PropertyInfo nextRootProp = nextCarrierType.GetProperty("Root")!;

        if (step == 0)
        {
            bindings.Add(Expression.Bind(nextRootProp, outerExpr));
        }
        else
        {
            Type prevCarrierType = outerExpr.Type;
            bindings.Add(Expression.Bind(nextRootProp, Expression.Property(outerExpr, prevCarrierType.GetProperty("Root")!)));

            for (int prev = 0; prev < step; prev++)
            {
                string slotName = $"J{prev}";
                PropertyInfo prevSlot = prevCarrierType.GetProperty(slotName)!;
                PropertyInfo nextSlot = nextCarrierType.GetProperty(slotName)!;
                bindings.Add(Expression.Bind(nextSlot, Expression.Property(outerExpr, prevSlot)));
            }
        }

        PropertyInfo currentSlot = nextCarrierType.GetProperty($"J{step}")!;
        bindings.Add(Expression.Bind(currentSlot, innerExpr));

        return Expression.MemberInit(Expression.New(nextCarrierType), bindings);
    }

    private static (LambdaExpression OuterKey, LambdaExpression InnerKey, Type KeyType) BuildKeySelectors(
        Type outerType,
        Type innerType,
        int step,
        IReadOnlyList<ResolvedJoinCondition> conditions,
        bool useFlatCarrier,
        bool isInMemory,
        bool[] coalesced)
    {
        ParameterExpression outerParam = Expression.Parameter(outerType, "o");
        ParameterExpression innerParam = Expression.Parameter(innerType, "i");

        if (conditions.Count == 1)
        {
            ResolvedJoinCondition single = conditions[0];
            Expression outerBody = BuildOuterSideKeyExpression(outerParam, step, single.Left, single.UnifiedKeyType, useFlatCarrier, isInMemory);
            Expression innerBody = BuildInnerSideKeyExpression(innerParam, single.Right, single.UnifiedKeyType, isInMemory);

            return (
                Expression.Lambda(outerBody, outerParam),
                Expression.Lambda(innerBody, innerParam),
                single.UnifiedKeyType);
        }

        Expression[] outerParts = new Expression[conditions.Count];
        Expression[] innerParts = new Expression[conditions.Count];
        Type[] partTypes = new Type[conditions.Count];

        for (int idx = 0; idx < conditions.Count; idx++)
        {
            ResolvedJoinCondition cond = conditions[idx];
            outerParts[idx] = BuildOuterSideKeyExpression(outerParam, step, cond.Left, cond.UnifiedKeyType, useFlatCarrier, isInMemory);
            innerParts[idx] = BuildInnerSideKeyExpression(innerParam, cond.Right, cond.UnifiedKeyType, isInMemory);

            if (coalesced.Length > 0 && coalesced[idx])
            {
                innerParts[idx] = NeverNull(innerParts[idx]);
            }

            partTypes[idx] = cond.UnifiedKeyType;
        }

        Expression compositeOuter = BuildCompositeKeyNew(outerParts, partTypes);
        Expression compositeInner = BuildCompositeKeyNew(innerParts, partTypes);

        return (
            Expression.Lambda(compositeOuter, outerParam),
            Expression.Lambda(compositeInner, innerParam),
            compositeOuter.Type);
    }

    private static Expression BuildCompositeKeyNew(Expression[] parts, Type[] types)
    {
        Type closed = OpenAnonKeys[parts.Length - 2].MakeGenericType(types);
        MemberInfo[] members = new MemberInfo[parts.Length];

        for (int i = 0; i < parts.Length; i++)
        {
            members[i] = closed.GetProperty($"K{i + 1}")!;
        }

        return Expression.New(closed.GetConstructors()[0], parts, members);
    }

    private static Expression BuildOuterSideKeyExpression(
        ParameterExpression outerParam,
        int step,
        JoinSide left,
        Type unifiedKeyType,
        bool useFlatCarrier,
        bool isInMemory)
    {
        Expression ownerInstance;

        if (step == 0)
        {
            // At step 0, outerParam IS TRoot directly.
            ownerInstance = outerParam;
        }
        else if (useFlatCarrier)
        {
            string slot = left.JoinIndex is int j ? $"J{j}" : "Root";
            ownerInstance = Expression.Property(outerParam, outerParam.Type.GetProperty(slot)!);
        }
        else
        {
            string prefix = JoinScope.GetCarrierPrefixForTotal(step, left.JoinIndex, useFlatCarrier);
            ownerInstance = NavigatePath(outerParam, prefix);
        }

        bool ownerCanBeNull = left.JoinIndex is not null;

        return BuildPropertyAccessWithCoercion(ownerInstance, ownerCanBeNull, left.RelativePath, unifiedKeyType, isInMemory);
    }

    private static Expression BuildInnerSideKeyExpression(
        ParameterExpression innerParam,
        JoinSide right,
        Type unifiedKeyType,
        bool isInMemory) =>
        BuildPropertyAccessWithCoercion(innerParam, ownerCanBeNull: false, right.RelativePath, unifiedKeyType, isInMemory);

    /// <summary>
    /// Navigates <paramref name="relativePath"/> off <paramref name="ownerInstance"/>, unwrapping intermediate
    /// <see cref="Nullable{T}"/> structs, applying null-propagation guards when evaluating in memory (or over nullable structs),
    /// and coercing the terminal value to <paramref name="targetKeyType"/>.
    /// </summary>
    private static Expression BuildPropertyAccessWithCoercion(
        Expression ownerInstance,
        bool ownerCanBeNull,
        string relativePath,
        Type targetKeyType,
        bool isInMemory)
    {
        string[] segments = relativePath.Split('.');
        List<Expression> nullGuards = new();

        if (isInMemory && ownerCanBeNull && !ownerInstance.Type.IsValueType)
        {
            nullGuards.Add(Expression.Equal(ownerInstance, Expression.Constant(null, ownerInstance.Type)));
        }

        Expression current = ownerInstance;

        for (int i = 0; i < segments.Length; i++)
        {
            if (Nullable.GetUnderlyingType(current.Type) is not null)
            {
                // Intermediate Nullable<TStruct>: guard HasValue in both EF Core and In-Memory, then unwrap .Value.
                PropertyInfo hasValue = current.Type.GetProperty(nameof(Nullable<int>.HasValue))!;
                PropertyInfo valueProp = current.Type.GetProperty(nameof(Nullable<int>.Value))!;
                nullGuards.Add(Expression.Not(Expression.Property(current, hasValue)));
                current = Expression.Property(current, valueProp);
            }

            PropertyInfo prop = CacheReflection.FindProperty(current.Type, segments[i])!;
            current = Expression.Property(current, prop);

            if (i < segments.Length - 1 && isInMemory && !current.Type.IsValueType)
            {
                nullGuards.Add(Expression.Equal(current, Expression.Constant(null, current.Type)));
            }
        }

        Expression coerced = CoerceExpression(current, targetKeyType);

        if (nullGuards.Count == 0)
        {
            return coerced;
        }

        Expression anyNull = nullGuards.Aggregate(Expression.OrElse);
        Expression defaultTarget = Expression.Default(targetKeyType);

        return Expression.Condition(anyNull, defaultTarget, coerced);
    }

    private static Expression CoerceExpression(Expression expr, Type targetType)
    {
        if (expr.Type == targetType)
        {
            return expr;
        }

        Type uSource = Nullable.GetUnderlyingType(expr.Type) ?? expr.Type;
        Type? targetNullableUnderlying = Nullable.GetUnderlyingType(targetType);
        Type uTarget = targetNullableUnderlying ?? targetType;

        // Explicit two-step conversion when both widening and lifting to Nullable<T> (e.g. int -> long -> long?).
        if (expr.Type == uSource && targetNullableUnderlying is not null && uSource != uTarget)
        {
            expr = Expression.Convert(expr, uTarget);
        }

        return Expression.Convert(expr, targetType);
    }

    private static Expression NavigatePath(Expression instance, string dottedPath)
    {
        Expression current = instance;

        foreach (string segment in dottedPath.Split('.'))
        {
            current = Expression.Property(current, current.Type.GetProperty(segment)!);
        }

        return current;
    }

    /// <summary>
    /// Replaces a key column that may be empty with one that never is, over rows its empty values were
    /// already filtered out of.
    /// </summary>
    /// <remarks>
    /// EF Core does not read the filter back when it compares two nullable columns, so it still writes
    /// <c>a = b OR (a IS NULL AND b IS NULL)</c>. No database can hash or merge rows on that, and it compares
    /// every row of one table with every row of the other. Against a value that cannot be null it writes
    /// <c>a = b</c>. The stand-in is never reached: the rows that would need it are gone.
    /// </remarks>
    private static Expression NeverNull(Expression key)
    {
        object stand = Stand(key.Type)!;
        Expression filled = Expression.Coalesce(key, Expression.Constant(stand, stand.GetType()));

        return filled.Type == key.Type ? filled : Expression.Convert(filled, key.Type);
    }

    /// <summary>A value every provider can write as a literal of the key's type, or null when there is none.</summary>
    private static object? Stand(Type keyType)
    {
        if (keyType == typeof(string))
        {
            return string.Empty;
        }

        Type? value = Nullable.GetUnderlyingType(keyType);

        return value is not null
               && (value.IsEnum || value == typeof(bool) || value == typeof(Guid) || CacheReflection.IsNumericType(value))
            ? Activator.CreateInstance(value)
            : null;
    }

    private static bool LeftMayBeNull(IQueryable rootQuery, JoinScope scope, JoinSide left) =>
        left.JoinIndex is int joined
            ? MayBeNull(left, scope.Entries[joined].Source, scope.Entries[joined].CanBeNull)
            : MayBeNull(left, rootQuery, ownerMayBeMissing: false);

    /// <summary>
    /// True unless the key is a value that cannot be empty, or a column the EF Core model requires. A
    /// reference type says nothing of its own: every string can be null in C#, and most key columns cannot.
    /// </summary>
    private static bool MayBeNull(JoinSide side, IQueryable? owner, bool ownerMayBeMissing)
    {
        if (!side.CanBeNull)
        {
            return false;
        }

        if (ownerMayBeMissing || owner is null || side.RelativePath.Contains('.') || QueryRoot.Reshapes(owner.Expression))
        {
            return true;
        }

        return QueryRoot.EntityType(owner.Expression, side.OwnerType)?.FindProperty(side.RelativePath) is not { IsNullable: false };
    }

    private static IQueryable ExcludeNullCompositeInnerKeys(
        IQueryable innerQuery,
        Type innerType,
        IReadOnlyList<ResolvedJoinCondition> conditions,
        bool[] rightEmpty)
    {
        ParameterExpression innerParam = Expression.Parameter(innerType, "i");
        Expression? predicateBody = null;

        for (int idx = 0; idx < conditions.Count; idx++)
        {
            ResolvedJoinCondition cond = conditions[idx];

            if (!rightEmpty[idx])
            {
                continue;
            }

            Expression keyExpr = BuildInnerSideKeyExpression(innerParam, cond.Right, cond.UnifiedKeyType, isInMemory: false);

            if (keyExpr.Type.IsValueType && Nullable.GetUnderlyingType(keyExpr.Type) is null)
            {
                continue;
            }

            Expression notNull = Expression.NotEqual(keyExpr, Expression.Constant(null, keyExpr.Type));
            predicateBody = predicateBody is null ? notNull : Expression.AndAlso(predicateBody, notNull);
        }

        if (predicateBody is null)
        {
            return innerQuery;
        }

        LambdaExpression lambda = Expression.Lambda(predicateBody, innerParam);
        Expression whereCall = Expression.Call(
            null,
            QueryableWhere.MakeGenericMethod(innerType),
            innerQuery.Expression,
            Expression.Quote(lambda));

        return innerQuery.Provider.CreateQuery(whereCall);
    }

    private static bool IsSimplePredicateWithoutIndex(Type exprParamType)
    {
        if (!exprParamType.IsGenericType || exprParamType.GetGenericTypeDefinition() != typeof(Expression<>))
        {
            return false;
        }

        Type delegateType = exprParamType.GetGenericArguments()[0];
        return delegateType.IsGenericType && delegateType.GetGenericTypeDefinition() == typeof(Func<,>);
    }

    private static Type ExtractAnonymousOpenGeneric(LambdaExpression template)
    {
        Expression body = template.Body;

        while (body is UnaryExpression { NodeType: ExpressionType.Convert } convert)
        {
            body = convert.Operand;
        }

        return ((NewExpression)body).Type.GetGenericTypeDefinition();
    }

    private static bool IsCollectionSelectorWithoutIndex(Type exprParamType) =>
        exprParamType.IsGenericType
        && exprParamType.GetGenericArguments()[0] is { IsGenericType: true } funcType
        && funcType.GetGenericTypeDefinition() == typeof(Func<,>);

    private static bool IsSimpleSelectorWithoutIndex(Type exprParamType) =>
        exprParamType.IsGenericType
        && exprParamType.GetGenericArguments()[0] is { IsGenericType: true } funcType
        && funcType.GetGenericTypeDefinition() == typeof(Func<,>);

    /// <summary>
    /// Creates <see cref="IEqualityComparer{T}"/> instances for in-memory (<see cref="EnumerableQuery"/>) joins
    /// that match SQL <c>ON</c> semantics: any <see langword="null"/> key (or any <see langword="null"/> component
    /// inside a composite anonymous key) never matches another <see langword="null"/>.
    /// </summary>
    private static class SqlNullRejectingComparerFactory
    {
        private static readonly ConcurrentDictionary<Type, object> Cache = new();

        internal static object For(Type keyType) =>
            Cache.GetOrAdd(keyType, static t =>
                Activator.CreateInstance(typeof(SqlNullRejectingComparer<>).MakeGenericType(t))!);

        private sealed class SqlNullRejectingComparer<TKey> : IEqualityComparer<TKey>
        {
            private static readonly Func<TKey, bool> HasNullPart = BuildNullDetector();

            public bool Equals(TKey? x, TKey? y)
            {
                if (x is null || y is null || HasNullPart(x) || HasNullPart(y))
                {
                    return false;
                }

                return EqualityComparer<TKey>.Default.Equals(x, y);
            }

            public int GetHashCode(TKey obj) =>
                obj is null ? 0 : EqualityComparer<TKey>.Default.GetHashCode(obj);

            private static Func<TKey, bool> BuildNullDetector()
            {
                Type t = typeof(TKey);

                if (t.IsValueType && Nullable.GetUnderlyingType(t) is null)
                {
                    return static _ => false;
                }

                // Check each column of a compiler-generated anonymous composite key.
                if (t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false)
                    && t.Name.Contains("AnonymousType", StringComparison.Ordinal))
                {
                    ParameterExpression param = Expression.Parameter(t, "k");
                    Expression? check = BuildCompositeNullCheck(param);

                    if (check is not null)
                    {
                        return Expression.Lambda<Func<TKey, bool>>(check, param).Compile();
                    }
                }

                return static _ => false;
            }

            private static Expression? BuildCompositeNullCheck(Expression instance)
            {
                Expression? combined = null;

                foreach (PropertyInfo prop in instance.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    Type propType = prop.PropertyType;
                    Expression access = Expression.Property(instance, prop);
                    Expression? term = null;

                    if (!propType.IsValueType || Nullable.GetUnderlyingType(propType) is not null)
                    {
                        term = Expression.Equal(access, Expression.Constant(null, propType));
                    }

                    if (term is not null)
                    {
                        combined = combined is null ? term : Expression.OrElse(combined, term);
                    }
                }

                return combined;
            }
        }
    }
}

// Static generic carrier types for 1..8 joins (flat 1-hop properties) and >8 fallback binary links.
// Kept free of Reflection.Emit, so the joined row itself needs no type for a caller's aliases.

internal sealed class DwJoinNode<TLeft, TRight>
{
    public TLeft Left { get; set; } = default!;
    public TRight? Right { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1, T2>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
    public T2? J2 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1, T2, T3>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
    public T2? J2 { get; set; }
    public T3? J3 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1, T2, T3, T4>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
    public T2? J2 { get; set; }
    public T3? J3 { get; set; }
    public T4? J4 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1, T2, T3, T4, T5>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
    public T2? J2 { get; set; }
    public T3? J3 { get; set; }
    public T4? J4 { get; set; }
    public T5? J5 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1, T2, T3, T4, T5, T6>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
    public T2? J2 { get; set; }
    public T3? J3 { get; set; }
    public T4? J4 { get; set; }
    public T5? J5 { get; set; }
    public T6? J6 { get; set; }
}

internal sealed class DwJoinRow<TRoot, T0, T1, T2, T3, T4, T5, T6, T7>
{
    public TRoot Root { get; set; } = default!;
    public T0? J0 { get; set; }
    public T1? J1 { get; set; }
    public T2? J2 { get; set; }
    public T3? J3 { get; set; }
    public T4? J4 { get; set; }
    public T5? J5 { get; set; }
    public T6? J6 { get; set; }
    public T7? J7 { get; set; }
}
