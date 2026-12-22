using System.Linq.Expressions;
using System.Reflection;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Optimization.Cache.Source;
using Microsoft.EntityFrameworkCore;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Represents the validated scope of a multi-source join query, mapping root paths and joined aliases
/// to their underlying CLR types, nullability characteristics, and carrier slot names (<c>Root</c>, <c>J0</c>, <c>J1</c>, …).
/// </summary>
internal sealed class JoinScope
{
    private readonly Dictionary<string, JoinScopeEntry> _byAlias = new(StringComparer.OrdinalIgnoreCase);

    private JoinScope(Type rootType, List<JoinScopeEntry> entries)
    {
        RootType = rootType;
        Entries = entries;

        foreach (JoinScopeEntry entry in entries)
        {
            _byAlias[entry.Alias] = entry;
        }
    }

    /// <summary>Maximum number of joins carried in a flat <c>DwJoinRow</c> before falling back to chained <c>DwJoinNode</c> wrappers.</summary>
    internal const int MaxFlatJoins = 8;

    /// <summary>The most columns one join's key may have.</summary>
    internal const int MaxKeyColumns = 8;

    /// <summary>The CLR type of the root query entity.</summary>
    internal Type RootType { get; }

    /// <summary>The validated join entries in ascending <see cref="JoinBy.Sort"/> order.</summary>
    internal IReadOnlyList<JoinScopeEntry> Entries { get; }

    /// <summary>True when at least one join is active in this scope.</summary>
    internal bool HasJoins => Entries.Count > 0;

    /// <summary>
    /// Returns the carrier property prefix (<c>"Root"</c>, <c>"J0"</c>, … or chained <c>"Left.Right"</c> when exceeding <see cref="MaxFlatJoins"/>)
    /// for the root entity (<paramref name="joinIndex"/> is <see langword="null"/>) or for a specific join index.
    /// </summary>
    internal string GetCarrierPrefix(int? joinIndex) =>
        GetCarrierPrefixForTotal(Entries.Count, joinIndex, useFlatCarrier: Entries.Count <= MaxFlatJoins);

    /// <summary>
    /// Computes the carrier path prefix inside a carrier holding <paramref name="stepCount"/> joins.
    /// </summary>
    internal static string GetCarrierPrefixForTotal(int stepCount, int? joinIndex, bool useFlatCarrier)
    {
        if (useFlatCarrier)
        {
            return joinIndex is int idx ? $"J{idx}" : "Root";
        }

        // Chained DwJoinNode<TLeft, TRight> fallback when total joins > MaxFlatJoins:
        // After S joins, root sits at S levels of "Left", and join k sits at (S - 1 - k) levels of "Left" followed by "Right".
        if (joinIndex is not int targetIndex)
        {
            return string.Join(".", Enumerable.Repeat("Left", stepCount));
        }

        int leftHops = stepCount - 1 - targetIndex;

        return leftHops == 0
            ? "Right"
            : string.Join(".", Enumerable.Repeat("Left", leftHops)) + ".Right";
    }

    /// <summary>Looks up a joined source entry by its alias (case-insensitive).</summary>
    internal bool TryGetAlias(string alias, out JoinScopeEntry? entry) =>
        _byAlias.TryGetValue(alias, out entry);

    /// <summary>
    /// Builds and validates a <see cref="JoinScope"/> over concrete <see cref="IQueryable"/> join sources.
    /// </summary>
    internal static JoinScope Build(
        Type rootType,
        IQueryable? rootQuery,
        List<JoinBy>? joins,
        IReadOnlyDictionary<string, IQueryable>? joinSources,
        IReadOnlyCollection<string>? rootPolicyAliases = null,
        Func<JoinBy, string, Type?>? onMissingTarget = null)
    {
        if (joins is null || joins.Count == 0)
        {
            return new JoinScope(rootType, new List<JoinScopeEntry>());
        }

        if (joinSources is null && onMissingTarget is null)
        {
            throw new LogicException(ErrorCode.JoinSourcesRequired);
        }

        bool? rootIsEf = rootQuery is null
            ? null
            : rootQuery.Provider is EnumerableQuery
                ? false
                : QueryRoot.Model(rootQuery.Expression) is not null
                    ? true
                    : null;

        JoinScope scope = BuildCore(
            rootType,
            joins,
            (join, targetName) =>
            {
                IQueryable? matched = ResolveQueryableSource(joinSources, targetName);

                if (matched is null)
                {
                    if (onMissingTarget is not null && onMissingTarget(join, targetName) is { } fallbackType)
                    {
                        return (fallbackType, null);
                    }

                    throw new LogicException(ErrorCode.JoinTargetNotFound(targetName));
                }

                // A hand-written IQueryable may answer no element type at all: refused as any other source
                // that holds no rows of a class, not left to fail on the null.
                Type? elementType = matched.ElementType;

                if (elementType is null || !elementType.IsClass || elementType == typeof(string))
                {
                    throw new LogicException(ErrorCode.JoinSourceMustBeClassType(targetName));
                }

                if (rootIsEf is bool ef)
                {
                    bool targetIsInMemory = matched.Provider is EnumerableQuery;
                    bool targetIsEf = !targetIsInMemory && QueryRoot.Model(matched.Expression) is not null;

                    if ((ef && targetIsInMemory) || (!ef && targetIsEf))
                    {
                        throw new LogicException(ErrorCode.JoinProviderMismatch(targetName));
                    }
                }

                return (elementType, matched);
            },
            rootPolicyAliases);

        if (rootIsEf is true)
        {
            RefuseMixedQueryFilters(rootQuery!, scope);
        }

        return scope;
    }

    /// <summary>
    /// Refuses a request some of whose sources ignore the model's query filters and some of which do not.
    /// </summary>
    /// <remarks>
    /// EF Core reads <c>IgnoreQueryFilters</c> anywhere in a query as applying to all of it. One source that
    /// asks for it would therefore lift the tenant or soft-delete filter of every other source joined to it,
    /// the root included, and return rows the host believes are filtered.
    /// </remarks>
    private static void RefuseMixedQueryFilters(IQueryable rootQuery, JoinScope scope)
    {
        bool ignored = IgnoresQueryFilters(rootQuery);

        foreach (JoinScopeEntry entry in scope.Entries)
        {
            if (entry.Source is not null && IgnoresQueryFilters(entry.Source) != ignored)
            {
                throw new LogicException(ErrorCode.JoinQueryFiltersMismatch(entry.Target));
            }
        }
    }

    private static bool IgnoresQueryFilters(IQueryable source)
    {
        QueryFilterFinder finder = new();

        finder.Visit(source.Expression);

        return finder.Found;
    }

    private sealed class QueryFilterFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        public override Expression? Visit(Expression? node) => Found ? node : base.Visit(node);

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            Found |= node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions)
                     && node.Method.Name == nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters);

            return Found ? node : base.VisitMethodCall(node);
        }

        // A query root is EF Core's own node and holds nothing this looks for.
        protected override Expression VisitExtension(Expression node) => node;
    }

    /// <summary>
    /// Builds and validates a <see cref="JoinScope"/> over CLR types only (used by <c>PolicySimulator</c> when no database query exists).
    /// </summary>
    internal static JoinScope BuildForTypes(
        Type rootType,
        List<JoinBy>? joins,
        Func<JoinBy, string, Type> resolveTargetType,
        IReadOnlyCollection<string>? rootPolicyAliases = null)
    {
        if (joins is null || joins.Count == 0)
        {
            return new JoinScope(rootType, new List<JoinScopeEntry>());
        }

        return BuildCore(
            rootType,
            joins,
            (join, targetName) =>
            {
                Type targetType = resolveTargetType(join, targetName);

                if (!targetType.IsClass || targetType == typeof(string))
                {
                    throw new LogicException(ErrorCode.JoinSourceMustBeClassType(targetName));
                }

                return (targetType, null);
            },
            rootPolicyAliases);
    }

    private static JoinScope BuildCore(
        Type rootType,
        List<JoinBy> joins,
        Func<JoinBy, string, (Type TargetType, IQueryable? Source)> resolveTarget,
        IReadOnlyCollection<string>? rootPolicyAliases)
    {
        // Check for duplicate Sort values across joins.
        if (joins.GroupBy(j => j.Sort).Any(g => g.Count() > 1))
        {
            throw new LogicException(ErrorCode.JoinsUniqueSort);
        }

        HashSet<string>? policyAliases = rootPolicyAliases is { Count: > 0 }
            ? new HashSet<string>(rootPolicyAliases, StringComparer.OrdinalIgnoreCase)
            : null;

        List<JoinBy> ordered = joins.OrderBy(j => j.Sort).ToList();
        List<JoinScopeEntry> entries = new(ordered.Count);
        Dictionary<string, JoinScopeEntry> activeAliases = new(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < ordered.Count; index++)
        {
            JoinBy join = ordered[index];

            // 1. Validate Alias.
            string alias = join.Alias?.Trim() ?? string.Empty;

            if (!Validator.IsIdentifier(alias) || ReservedNames.Starts(alias) || ReservedNames.HoldsOperator(alias))
            {
                throw new LogicException(ErrorCode.InvalidJoinAlias);
            }

            if (join is not ShadowingJoin
                && (CacheReflection.FindProperty(rootType, alias) is not null
                    || (policyAliases is not null && policyAliases.Contains(alias))))
            {
                throw new LogicException(ErrorCode.JoinAliasCollidesWithRootMember(alias));
            }

            if (activeAliases.ContainsKey(alias))
            {
                throw new LogicException(ErrorCode.DuplicateJoinAlias(alias));
            }

            join.Alias = alias;

            // 2. Validate Target.
            string target = join.Target?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(target))
            {
                throw new LogicException(ErrorCode.InvalidJoinTarget);
            }

            join.Target = target;

            (Type targetType, IQueryable? source) = resolveTarget(join, target);

            // 3. Validate On conditions against sequentially visible scope (Root + 0..index-1).
            if (join.On is null || join.On.Count == 0)
            {
                throw new LogicException(ErrorCode.JoinMustHaveConditions);
            }

            if (join.On.Count > MaxKeyColumns)
            {
                throw new LogicException(ErrorCode.JoinHasTooManyConditions(MaxKeyColumns));
            }

            List<ResolvedJoinCondition> conditions = new(join.On.Count);

            foreach (JoinCondition condition in join.On)
            {
                if (string.IsNullOrWhiteSpace(condition.LeftField)
                    || string.IsNullOrWhiteSpace(condition.RightField))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                // Resolve LeftField (may reference Root or an already-defined alias).
                JoinSide left = ResolveLeftKeySide(rootType, condition.LeftField!, activeAliases);
                condition.LeftField = left.CallerPath;

                // Resolve RightField (strictly against targetType).
                JoinSide right = ResolveRightKeySide(targetType, condition.RightField!);
                condition.RightField = right.RelativePath;

                Type unifiedKeyType = UnifyKeyTypes(
                    left.CallerPath,
                    left.FieldType,
                    left.CanBeNull,
                    right.RelativePath,
                    right.FieldType,
                    right.CanBeNull);

                conditions.Add(new ResolvedJoinCondition(left, right, unifiedKeyType));
            }

            // A Left join can yield null for its slot in the carrier.
            bool canBeNull = join.Type == JoinType.Left;

            JoinScopeEntry entry = new(
                index,
                join,
                alias,
                target,
                targetType,
                source,
                canBeNull,
                conditions);

            entries.Add(entry);
            activeAliases[alias] = entry;
        }

        return new JoinScope(rootType, entries);
    }

    /// <summary>
    /// Resolves and normalizes a field path from <c>ConditionGroup</c>, <c>Selects</c>, <c>GroupBy</c>,
    /// <c>AggregateBy</c>, or <c>Orders</c> against this join scope.
    /// </summary>
    /// <param name="rawPath">The field path written by the caller.</param>
    /// <param name="allowWholeAlias">
    /// True when the path may name a joined alias as a whole object (e.g., <c>"upload"</c> inside <c>Selects</c>).
    /// </param>
    /// <param name="ofRoot">
    /// True when the policy wrote the path against the root, so that an alias spelled like its first segment is
    /// not what it names. See <see cref="ShadowingJoin"/>.
    /// </param>
    internal ResolvedJoinPath ResolvePath(string rawPath, bool allowWholeAlias = false, bool ofRoot = false)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            throw new LogicException(ErrorCode.InvalidField);
        }

        string trimmed = rawPath.Trim();
        int dot = trimmed.IndexOf('.');

        // Every clause that resolves a path here is one the parser reads.
        ReservedNames.RefuseOperator(trimmed);

        if (dot == -1)
        {
            if (!ofRoot && _byAlias.TryGetValue(trimmed, out JoinScopeEntry? wholeEntry))
            {
                if (!allowWholeAlias)
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                string prefix = GetCarrierPrefix(wholeEntry.Index);

                return new ResolvedJoinPath(
                    wholeEntry,
                    wholeEntry.TargetType,
                    wholeEntry.Alias,
                    string.Empty,
                    prefix,
                    prefix,
                    wholeEntry.TargetType,
                    IsWholeAlias: true,
                    wholeEntry.CanBeNull);
            }

            string normalizedRoot = CacheReflection.ValidatePropertyPath(RootType, trimmed);
            Type rootFieldType = CacheReflection.GetFieldType(RootType, normalizedRoot);
            string rootPrefix = GetCarrierPrefix(null);

            return new ResolvedJoinPath(
                Join: null,
                RootType,
                normalizedRoot,
                normalizedRoot,
                $"{rootPrefix}.{normalizedRoot}",
                rootPrefix,
                rootFieldType,
                IsWholeAlias: false,
                SourceCanBeNull: false);
        }

        string firstSegment = trimmed[..dot].Trim();
        string rest = trimmed[(dot + 1)..].Trim();

        if (!ofRoot && _byAlias.TryGetValue(firstSegment, out JoinScopeEntry? entry))
        {
            if (string.IsNullOrWhiteSpace(rest))
            {
                throw new LogicException(ErrorCode.InvalidField);
            }

            string normalizedInner = CacheReflection.ValidatePropertyPath(entry.TargetType, rest);
            Type innerFieldType = CacheReflection.GetFieldType(entry.TargetType, normalizedInner);
            string joinPrefix = GetCarrierPrefix(entry.Index);

            return new ResolvedJoinPath(
                entry,
                entry.TargetType,
                $"{entry.Alias}.{normalizedInner}",
                normalizedInner,
                $"{joinPrefix}.{normalizedInner}",
                joinPrefix,
                innerFieldType,
                IsWholeAlias: false,
                entry.CanBeNull);
        }

        string validatedRootPath = CacheReflection.ValidatePropertyPath(RootType, trimmed);
        Type validatedRootFieldType = CacheReflection.GetFieldType(RootType, validatedRootPath);
        string validatedRootPrefix = GetCarrierPrefix(null);

        return new ResolvedJoinPath(
            Join: null,
            RootType,
            validatedRootPath,
            validatedRootPath,
            $"{validatedRootPrefix}.{validatedRootPath}",
            validatedRootPrefix,
            validatedRootFieldType,
            IsWholeAlias: false,
            SourceCanBeNull: false);
    }

    /// <summary>
    /// Finds the source a target names: the exact key first, then the one key equal to it ignoring case and
    /// surrounding spaces.
    /// </summary>
    /// <param name="joinSources">The host's sources, which may be null.</param>
    /// <param name="targetName">The target, trimmed.</param>
    /// <returns>The source, or null when no key or more than one key matches.</returns>
    /// <remarks>
    /// The dictionary is enumerated only when the exact key is missing. A joined query resolves each of its targets
    /// through here when the target is joined, and reads nothing else of the host's dictionary.
    /// </remarks>
    internal static IQueryable? ResolveQueryableSource(
        IReadOnlyDictionary<string, IQueryable>? joinSources,
        string targetName) =>
        ResolveSource(joinSources, targetName);

    /// <summary>
    /// Finds what a name stands for in a host's dictionary, by the one rule a join target and a <c>From</c> share.
    /// </summary>
    /// <typeparam name="TValue">What the dictionary holds: a query, or the type of one for a simulation.</typeparam>
    /// <param name="sources">The host's sources, which may be null.</param>
    /// <param name="name">The name, trimmed.</param>
    /// <returns>The value, or null when no key or more than one key matches.</returns>
    /// <remarks>
    /// A key written exactly as the name ends the lookup, a null beneath it included: the host listed the name and
    /// left it empty, and another spelling of it is another entry. Otherwise the name stands for the one key equal
    /// to it ignoring case and surrounding spaces, and for nothing when two keys are, so the order the host filled
    /// its dictionary in never decides which source is read.
    /// </remarks>
    internal static TValue? ResolveSource<TValue>(
        IReadOnlyDictionary<string, TValue>? sources,
        string name)
        where TValue : class
    {
        if (sources is null)
        {
            return null;
        }

        if (sources.TryGetValue(name, out TValue? exact))
        {
            return exact;
        }

        TValue? caseInsensitive = null;
        int matches = 0;

        foreach (KeyValuePair<string, TValue> kvp in sources)
        {
            if (string.Equals(kvp.Key?.Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                caseInsensitive = kvp.Value;
                matches++;
            }
        }

        return matches == 1 ? caseInsensitive : null;
    }

    private static JoinSide ResolveLeftKeySide(
        Type rootType,
        string rawLeft,
        Dictionary<string, JoinScopeEntry> activeAliases)
    {
        string trimmed = rawLeft.Trim();
        int dot = trimmed.IndexOf('.');

        if (dot == -1 && activeAliases.ContainsKey(trimmed))
        {
            throw new LogicException(ErrorCode.JoinFieldMustBeComparable);
        }

        if (dot > 0)
        {
            string prefix = trimmed[..dot].Trim();
            string rest = trimmed[(dot + 1)..].Trim();

            if (activeAliases.TryGetValue(prefix, out JoinScopeEntry? prev))
            {
                if (string.IsNullOrWhiteSpace(rest))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                string normalizedInner = CacheReflection.ValidatePropertyPath(prev.TargetType, rest);
                (Type fieldType, bool pathCanBeNull) = InspectKeyPath(prev.TargetType, normalizedInner, prev.CanBeNull);

                return new JoinSide(
                    prev.Index,
                    prev.TargetType,
                    $"{prev.Alias}.{normalizedInner}",
                    normalizedInner,
                    fieldType,
                    pathCanBeNull);
            }
        }

        string normalizedRoot = CacheReflection.ValidatePropertyPath(rootType, trimmed);
        (Type rootKeyType, bool rootPathCanBeNull) = InspectKeyPath(rootType, normalizedRoot, sourceCanBeNull: false);

        return new JoinSide(
            JoinIndex: null,
            rootType,
            normalizedRoot,
            normalizedRoot,
            rootKeyType,
            rootPathCanBeNull);
    }

    private static JoinSide ResolveRightKeySide(Type targetType, string rawRight)
    {
        string normalized = CacheReflection.ValidatePropertyPath(targetType, rawRight.Trim());
        (Type fieldType, bool pathCanBeNull) = InspectKeyPath(targetType, normalized, sourceCanBeNull: false);

        return new JoinSide(
            JoinIndex: null,
            targetType,
            normalized,
            normalized,
            fieldType,
            pathCanBeNull);
    }

    /// <summary>
    /// Ensures a join key path crosses no collections, ends on a comparable scalar or value type,
    /// and determines whether evaluating the path can yield <see langword="null"/>.
    /// </summary>
    private static (Type FieldType, bool CanBeNull) InspectKeyPath(
        Type ownerType,
        string normalizedPath,
        bool sourceCanBeNull)
    {
        string[] segments = normalizedPath.Split('.');
        Type current = ownerType;
        bool canBeNull = sourceCanBeNull;

        for (int i = 0; i < segments.Length; i++)
        {
            PropertyInfo prop = CacheReflection.FindProperty(current, segments[i])
                ?? throw new LogicException(ErrorCode.InvalidField);

            Type propType = prop.PropertyType;

            if (CacheReflection.IsCollectionType(propType))
            {
                throw new LogicException(ErrorCode.JoinFieldCannotBeCollection);
            }

            if (!propType.IsValueType || Nullable.GetUnderlyingType(propType) is not null)
            {
                canBeNull = true;
            }

            current = Nullable.GetUnderlyingType(propType) is { } unwrapped && i < segments.Length - 1
                ? unwrapped
                : propType;
        }

        Type terminalUnderlying = Nullable.GetUnderlyingType(current) ?? current;

        if (!CacheReflection.IsSimpleType(current) && !terminalUnderlying.IsValueType)
        {
            throw new LogicException(ErrorCode.JoinFieldMustBeComparable);
        }

        return (current, canBeNull);
    }

    /// <summary>
    /// Computes a single unified CLR key type for <c>Queryable.Join</c> / <c>Queryable.GroupJoin</c>,
    /// supporting nullable promotion (<c>T</c> vs <c>T?</c>), strongly-typed value-object struct IDs,
    /// and lossless numeric widening (e.g., <c>int</c> with <c>long?</c>).
    /// </summary>
    internal static Type UnifyKeyTypes(
        string leftField,
        Type leftType,
        bool leftCanBeNull,
        string rightField,
        Type rightType,
        bool rightCanBeNull)
    {
        Type uLeft = Nullable.GetUnderlyingType(leftType) ?? leftType;
        Type uRight = Nullable.GetUnderlyingType(rightType) ?? rightType;
        bool nullable = leftCanBeNull || rightCanBeNull;

        if (uLeft == uRight)
        {
            return nullable && uLeft.IsValueType
                ? typeof(Nullable<>).MakeGenericType(uLeft)
                : uLeft;
        }

        if (CacheReflection.IsNumericType(uLeft) && CacheReflection.IsNumericType(uRight)
            && TryWidenNumericType(uLeft, uRight) is { } widened)
        {
            return nullable
                ? typeof(Nullable<>).MakeGenericType(widened)
                : widened;
        }

        throw new LogicException(ErrorCode.IncompatibleJoinKeyTypes(
            leftField,
            FormatTypeName(leftType),
            rightField,
            FormatTypeName(rightType)));
    }

    private static Type? TryWidenNumericType(Type a, Type b)
    {
        if (a == typeof(decimal) || b == typeof(decimal))
        {
            // Decimal cannot losslessly unify with float/double without potential runtime overflow/precision mismatch in SQL.
            return a == typeof(float) || a == typeof(double) || b == typeof(float) || b == typeof(double)
                ? null
                : typeof(decimal);
        }

        if (a == typeof(double) || b == typeof(double))
        {
            return typeof(double);
        }

        if (a == typeof(float) || b == typeof(float))
        {
            return a is var _ && (IsWithin32Or64Int(a) || IsWithin32Or64Int(b))
                ? typeof(double)
                : typeof(float);
        }

        // Both are integral types.
        if (a == typeof(ulong) || b == typeof(ulong))
        {
            // ulong + signed integer requires decimal to avoid sign overflow; ulong + unsigned fits in ulong.
            bool otherIsSigned = a == typeof(sbyte) || a == typeof(short) || a == typeof(int) || a == typeof(long)
                              || b == typeof(sbyte) || b == typeof(short) || b == typeof(int) || b == typeof(long);

            return otherIsSigned ? typeof(decimal) : typeof(ulong);
        }

        if (a == typeof(long) || b == typeof(long) || a == typeof(uint) || b == typeof(uint))
        {
            return typeof(long);
        }

        if (a == typeof(int) || b == typeof(int) || a == typeof(ushort) || b == typeof(ushort))
        {
            return typeof(int);
        }

        return typeof(short);

        static bool IsWithin32Or64Int(Type t) =>
            t == typeof(int) || t == typeof(uint) || t == typeof(long) || t == typeof(ulong);
    }

    private static string FormatTypeName(Type type) =>
        Nullable.GetUnderlyingType(type) is { } underlying ? $"{underlying.Name}?" : type.Name;
}

/// <summary>
/// A join whose alias is also the name of a root value its caller may use nowhere.
/// </summary>
/// <remarks>
/// An alias spelled like a root member is refused, because a path could then mean either. Under the strict tier
/// that refusal would confirm a name the policy hides: a caller trying aliases would learn which of them are
/// columns. So the policy layer takes such an alias, as it takes one that matches nothing. The caller's paths
/// mean the joined source, since the root value is refused to them anyway, and the paths the policy writes for
/// itself are marked as the root's: <see cref="RootCondition"/> and <c>GroupFloor.SizeColumn.OfRoot</c>.
/// </remarks>
internal sealed class ShadowingJoin : JoinBy
{
    internal ShadowingJoin(JoinBy join)
    {
        Sort = join.Sort;
        Type = join.Type;
        Target = join.Target;
        Alias = join.Alias;
        On = join.On;
    }
}

/// <summary>
/// A condition the policy wrote against the root, told apart from a caller's, whose path may begin with an alias.
/// </summary>
internal sealed class RootCondition : Condition
{
    internal RootCondition(Condition condition)
    {
        Sort = condition.Sort;
        Field = condition.Field;
        DataType = condition.DataType;
        Operator = condition.Operator;
        Values = condition.Values;
    }
}

/// <summary>One validated join step in a <see cref="JoinScope"/>.</summary>
internal sealed record JoinScopeEntry(
    int Index,
    JoinBy Join,
    string Alias,
    string Target,
    Type TargetType,
    IQueryable? Source,
    bool CanBeNull,
    IReadOnlyList<ResolvedJoinCondition> Conditions);

/// <summary>One validated <c>LeftField = RightField</c> condition with its unified CLR key type.</summary>
internal sealed record ResolvedJoinCondition(
    JoinSide Left,
    JoinSide Right,
    Type UnifiedKeyType);

/// <summary>One side of a <see cref="ResolvedJoinCondition"/>.</summary>
internal sealed record JoinSide(
    int? JoinIndex,
    Type OwnerType,
    string CallerPath,
    string RelativePath,
    Type FieldType,
    bool CanBeNull);

/// <summary>A field path resolved against a <see cref="JoinScope"/>.</summary>
internal sealed record ResolvedJoinPath(
    JoinScopeEntry? Join,
    Type OwnerType,
    string NormalizedCallerPath,
    string RelativePath,
    string CarrierPath,
    string CarrierPrefix,
    Type FieldType,
    bool IsWholeAlias,
    bool SourceCanBeNull);
