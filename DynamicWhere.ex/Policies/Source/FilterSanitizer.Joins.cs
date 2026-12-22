using System.Reflection;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.Audit;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Source;

namespace DynamicWhere.ex.Policies.Source;

internal static partial class FilterSanitizer
{
    internal sealed record SanitizedJoinedEntity(
        int Index,
        string Alias,
        string Target,
        JoinType JoinType,
        Type TargetType,
        IQueryable? Source,
        TypePolicy TypePolicy,
        ConditionGroup? ForcedInnerGroup,
        IReadOnlyList<string>? ProjectedSubPaths,
        IReadOnlyDictionary<string, ValueTransform>? PastTransforms);

    internal sealed record SanitizedJoinPlan<TClause>(
        TClause Clause,
        TypePolicy RootPolicy,
        IReadOnlyList<SanitizedJoinedEntity> JoinedEntities,
        IReadOnlyList<string>? RootProjectedPaths)
    {
        /// <summary>The group-size floors a summary's result is held to, with the columns that measure each.</summary>
        internal IReadOnlyList<GroupFloor.Joined> Floors { get; init; } = Array.Empty<GroupFloor.Joined>();
    }

    private sealed class JoinedGateEntry
    {
        internal JoinedGateEntry(
            int index,
            JoinBy join,
            string alias,
            string target,
            Type targetType,
            IQueryable? source,
            Gate gate)
        {
            Index = index;
            Join = join;
            Alias = alias;
            Target = target;
            TargetType = targetType;
            Source = source;
            Gate = gate;
        }

        internal int Index { get; }
        internal JoinBy Join { get; }
        internal string Alias { get; }
        internal string Target { get; }
        internal Type TargetType { get; }
        internal IQueryable? Source { get; }
        internal Gate Gate { get; }
    }

    internal static SanitizedJoinPlan<Filter> SanitizeWithJoins<T>(
        Filter filter,
        IReadOnlyDictionary<string, IQueryable>? joinSources,
        PolicyResolver resolver,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace,
        bool isTypedRootProjection,
        bool synthesizeProjection = true,
        bool applyDefaultOrder = true,
        RowShape? rootRows = null,
        bool tiebreak = true,
        IQueryable? rootQuery = null,
        IReadOnlyDictionary<string, Type>? simulationJoinTargets = null)
        where T : class
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (trace is null) throw new ArgumentNullException(nameof(trace));

        RequestShape.Refuse(filter);

        if (filter.Joins is null || filter.Joins.Count == 0)
        {
            Filter plain = Sanitize<T>(
                filter,
                resolver,
                context,
                options,
                trace,
                synthesizeProjection,
                applyDefaultOrder,
                rootRows,
                tiebreak);

            Gate plainRootGate = new(typeof(T), resolver, context, options, trace);
            return new SanitizedJoinPlan<Filter>(plain, plainRootGate.TypePolicy, Array.Empty<SanitizedJoinedEntity>(), plain.Selects);
        }

        Filter working = filter.Clone();

        Gate rootGate = new(typeof(T), resolver, context, options, trace)
        {
            Rows = rootRows ?? RowShape.Unknown,
            RefusesSelects = SelectsRefusal.Of<T>.Declared
        };

        // 1. Structural caps first, before resolving any names or join targets.
        rootGate.CheckJoinCount(working.Joins!.Count);
        rootGate.CheckConditionCount(CountConditions(working.ConditionGroup));
        rootGate.CheckConditionDepth(Depth(working.ConditionGroup));
        rootGate.CheckConditionValues(MostValues(working.ConditionGroup));
        rootGate.CheckOrderCount(working.Orders?.Count ?? 0);
        rootGate.CheckPage(working.Page);
        rootGate.CheckJoinsTaken();

        // 2. Resolve and gate Join targets, aliases, and On conditions sequentially.
        Budget budget = new();

        (List<JoinedGateEntry> joinedEntries, Dictionary<string, JoinedGateEntry> byAlias) =
            ResolveAndCanonicalizeJoins<T>(
                working.Joins!,
                rootQuery,
                joinSources,
                simulationJoinTargets,
                rootGate,
                resolver,
                context,
                options,
                trace,
                budget);

        // 3. Canonicalize ConditionGroup, Selects, and Orders across rootGate and joinedGates.
        if (working.ConditionGroup is not null)
        {
            CanonicalizeJoinedGroup<T>(working.ConditionGroup, rootGate, byAlias, trace);
        }

        if (working.Selects is not null)
        {
            for (int i = 0; i < working.Selects.Count; i++)
            {
                working.Selects[i] = CanonicalizeJoinedSelectPath<T>(
                    working.Selects[i],
                    rootGate,
                    byAlias,
                    trace,
                    allowWholeAlias: !isTypedRootProjection);
            }
        }

        if (working.Orders is not null)
        {
            foreach (OrderBy order in working.Orders)
            {
                if (string.IsNullOrWhiteSpace(order.Field))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                order.Field = CanonicalizeJoinedFieldPath<T>(order.Field!, rootGate, byAlias, trace, computed: true);
            }
        }

        // 4. Enforce navigation depth across joins + clauses.
        EnforceJoinedFilterDepth(working, rootGate, byAlias);

        working.Page = DefaultPage(working.Page, options, context);

        // 5. Compute total query cost across all participating entities.
        SpendJoinedGroup(working.ConditionGroup, rootGate, byAlias, budget);

        if (working.Orders is not null)
        {
            foreach (OrderBy order in working.Orders)
            {
                ChargeJoinedField(order.Field, rootGate, byAlias, budget);
            }
        }

        if (working.Selects is not null)
        {
            foreach (string sel in working.Selects)
            {
                if (byAlias.TryGetValue(sel, out JoinedGateEntry? wholeEntry))
                {
                    budget.ChargeDefault(wholeEntry.Gate);
                }
                else
                {
                    ChargeJoinedField(sel, rootGate, byAlias, budget);
                }
            }
        }

        long totalCost = budget.Total;

        if (!rootGate.HidesExistence)
        {
            rootGate.CheckCost(totalCost);
        }

        // 6. Gate Join On keys for PolicyFeature.Join (throws in both tiers since dropping an ON key widens results).
        GateJoinOnKeys(joinedEntries, rootGate, byAlias);

        // Also validate structural key type compatibility when no unknown strict placeholders remain.
        ValidateKeyTypesAfterGating(typeof(T), working.Joins!, joinedEntries);

        // After the keys are gated, so a key this caller may not use is refused as one first.
        JoinCardinality cardinality = GateCardinality(rootQuery, joinedEntries, rootGate);

        // 7. Gate Conditions, Orders (+ DefaultOrder / Tiebreak on TRoot), and Selects.
        GateJoinedConditions(working.ConditionGroup, rootGate, byAlias);

        bool callerOrdered = working.Orders is { Count: > 0 };
        GateJoinedOrders(working, rootGate, byAlias);

        if (callerOrdered)
        {
            if (tiebreak && DefaultOrder.Tiebreaks(typeof(T), options))
            {
                working.Orders = Tiebreak<T>(working.Orders!, rootGate);
            }
        }
        else if (applyDefaultOrder && DefaultOrders<T>(rootGate) is { Count: > 0 } defaults)
        {
            working.Orders = defaults;
        }

        if (DefaultOrder.Tiebreaks(typeof(T), options)
            && (callerOrdered ? tiebreak : applyDefaultOrder)
            && working.Orders is { Count: > 0 } ordered)
        {
            OrderWithinRoot(ordered, joinedEntries, cardinality);
        }

        (IReadOnlyList<string>? rootProjected, Dictionary<int, IReadOnlyList<string>?> joinedProjectedMap) =
            GateJoinedSelects<T>(
                working,
                rootGate,
                rootRows ?? RowShape.Unknown,
                joinedEntries,
                byAlias,
                isTypedRootProjection,
                synthesizeProjection);

        if (rootGate.HidesExistence)
        {
            rootGate.CheckCost(totalCost);
        }

        // 8. Inject ForcedPredicates and verify [DwRequireWhere] on TRoot and on every joined entity independently.
        working.ConditionGroup = InjectIntoRoot<T>(working.ConditionGroup, rootGate);
        VerifyRequiredForRoot(working.ConditionGroup, rootGate, byAlias);

        List<SanitizedJoinedEntity> sanitizedJoined = new(joinedEntries.Count);

        foreach (JoinedGateEntry entry in joinedEntries)
        {
            ConditionGroup? innerForced = InjectForType(entry.TargetType, null, entry.Gate);
            VerifyRequiredForJoinedEntity(entry, innerForced, working.ConditionGroup);

            IReadOnlyList<string>? subPaths = joinedProjectedMap.TryGetValue(entry.Index, out IReadOnlyList<string>? sp)
                ? sp
                : Array.Empty<string>();

            IReadOnlyDictionary<string, ValueTransform>? past = CollectPastTheWalk(
                entry.TargetType,
                entry.Gate.TypePolicy,
                subPaths,
                resolver,
                context);

            sanitizedJoined.Add(new SanitizedJoinedEntity(
                entry.Index,
                entry.Alias,
                entry.Target,
                entry.Join.Type,
                entry.TargetType,
                entry.Source,
                entry.Gate.TypePolicy,
                innerForced,
                subPaths,
                past));
        }

        return new SanitizedJoinPlan<Filter>(working, rootGate.TypePolicy, sanitizedJoined, rootProjected);
    }

    internal static SanitizedJoinPlan<Summary> SanitizeWithJoins<T>(
        Summary summary,
        IReadOnlyDictionary<string, IQueryable>? joinSources,
        PolicyResolver resolver,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace,
        RowShape? rootRows = null,
        IQueryable? rootQuery = null,
        IReadOnlyDictionary<string, Type>? simulationJoinTargets = null)
        where T : class
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (trace is null) throw new ArgumentNullException(nameof(trace));

        RequestShape.Refuse(summary);

        if (summary.Joins is null || summary.Joins.Count == 0)
        {
            Summary plain = Sanitize<T>(summary, resolver, context, options, trace, rootRows);
            Gate plainRootGate = new(typeof(T), resolver, context, options, trace);
            return new SanitizedJoinPlan<Summary>(plain, plainRootGate.TypePolicy, Array.Empty<SanitizedJoinedEntity>(), null);
        }

        Summary working = summary.Clone();
        Gate rootGate = new(typeof(T), resolver, context, options, trace) { Rows = rootRows ?? RowShape.Unknown };

        // 1. Structural caps first.
        rootGate.CheckJoinCount(working.Joins!.Count);
        rootGate.CheckConditionCount(CountConditions(working.ConditionGroup) + CountConditions(working.Having));
        rootGate.CheckConditionDepth(Math.Max(Depth(working.ConditionGroup), Depth(working.Having)));
        rootGate.CheckConditionValues(Math.Max(MostValues(working.ConditionGroup), MostValues(working.Having)));
        rootGate.CheckAggregateCount(working.GroupBy?.AggregateBy?.Count ?? 0);
        rootGate.CheckOrderCount(working.Orders?.Count ?? 0);
        rootGate.CheckPage(working.Page);
        rootGate.CheckJoinsTaken();

        // 2. Resolve joins.
        Budget budget = new();

        (List<JoinedGateEntry> joinedEntries, Dictionary<string, JoinedGateEntry> byAlias) =
            ResolveAndCanonicalizeJoins<T>(
                working.Joins!,
                rootQuery,
                joinSources,
                simulationJoinTargets,
                rootGate,
                resolver,
                context,
                options,
                trace,
                budget);

        // 3. Canonicalize ConditionGroup and GroupBy.
        if (working.ConditionGroup is not null)
        {
            CanonicalizeJoinedGroup<T>(working.ConditionGroup, rootGate, byAlias, trace);
        }

        CanonicalizeJoinedGrouping<T>(working.GroupBy, rootGate, byAlias, trace);

        // 4. Enforce navigation depth and default page.
        EnforceJoinedSummaryDepth(working, rootGate, byAlias);
        working.Page = DefaultPage(working.Page, options, context);

        // 5. Cost calculation.
        SpendJoinedGroup(working.ConditionGroup, rootGate, byAlias, budget);

        if (working.GroupBy?.Fields is not null)
        {
            foreach (string field in working.GroupBy.Fields)
            {
                ChargeJoinedField(field, rootGate, byAlias, budget);
            }
        }

        if (working.GroupBy?.AggregateBy is not null)
        {
            foreach (AggregateBy agg in working.GroupBy.AggregateBy)
            {
                if (string.IsNullOrWhiteSpace(agg.Field))
                {
                    budget.ChargeDefault(rootGate);
                }
                else
                {
                    ChargeJoinedField(agg.Field, rootGate, byAlias, budget);
                }
            }
        }

        long totalCost = budget.Total;

        if (!rootGate.HidesExistence)
        {
            rootGate.CheckCost(totalCost);
        }

        // 6. Gate On keys, Conditions, Grouping, Having, and Summary Orders.
        GateJoinOnKeys(joinedEntries, rootGate, byAlias);
        ValidateKeyTypesAfterGating(typeof(T), working.Joins!, joinedEntries);
        JoinCardinality cardinality = GateCardinality(rootQuery, joinedEntries, rootGate);

        GateJoinedConditions(working.ConditionGroup, rootGate, byAlias);
        GateJoinedGrouping(working.GroupBy, rootGate, byAlias);

        Dictionary<string, List<(Gate OwnerGate, string RelativePath)>> references =
            BuildJoinedSummaryReferences(working.GroupBy, rootGate, byAlias);

        GateJoinedHaving(working.Having, references);
        GateJoinedSummaryOrders(working, references);

        if (rootGate.HidesExistence)
        {
            rootGate.CheckCost(totalCost);
        }

        // 7. Inject ForcedPredicates and verify [DwRequireWhere].
        working.ConditionGroup = InjectIntoRoot<T>(working.ConditionGroup, rootGate);
        VerifyRequiredForRoot(working.ConditionGroup, rootGate, byAlias);

        List<SanitizedJoinedEntity> sanitizedJoined = new(joinedEntries.Count);

        foreach (JoinedGateEntry entry in joinedEntries)
        {
            ConditionGroup? innerForced = InjectForType(entry.TargetType, null, entry.Gate);
            VerifyRequiredForJoinedEntity(entry, innerForced, working.ConditionGroup);

            sanitizedJoined.Add(new SanitizedJoinedEntity(
                entry.Index,
                entry.Alias,
                entry.Target,
                entry.Join.Type,
                entry.TargetType,
                entry.Source,
                entry.Gate.TypePolicy,
                innerForced,
                ProjectedSubPaths: null,
                PastTransforms: null));
        }

        // 8. Inject GroupFloor (k-anonymity floor across TRoot and all joined entities).
        SanitizedJoinPlan<Summary> planBeforeFloor = new(working, rootGate.TypePolicy, sanitizedJoined, null);
        IReadOnlyList<GroupFloor.Joined> floors;

        try
        {
            floors = GroupFloor.InjectJoined(
                working, typeof(T), rootQuery, planBeforeFloor, cardinality, options, rootGate.IsDryRun, trace);
        }
        catch (ArgumentException taken)
        {
            throw new PolicyException(
                PolicyErrorCode.GroupTooSmall, WholeClause, PolicyFeature.Aggregate, options.Tier)
            {
                SourceOrigin =
                    $"the alias '{taken.Message}' is reserved for the group-size floor this summary "
                    + "needs, and the summary already uses it"
            };
        }

        return planBeforeFloor with { Floors = floors };
    }

    // ------------------------------------------------------------------ Helpers

    private static (List<JoinedGateEntry> Entries, Dictionary<string, JoinedGateEntry> ByAlias)
        ResolveAndCanonicalizeJoins<T>(
            List<JoinBy> joins,
            IQueryable? rootQuery,
            IReadOnlyDictionary<string, IQueryable>? joinSources,
            IReadOnlyDictionary<string, Type>? simulationJoinTargets,
            Gate rootGate,
            PolicyResolver resolver,
            DwPolicyContext context,
            DwPolicyOptions options,
            PolicyTrace trace,
            Budget budget)
        where T : class
    {
        if (joins.GroupBy(j => j.Sort).Any(g => g.Count() > 1))
        {
            throw new LogicException(ErrorCode.JoinsUniqueSort);
        }

        bool? rootIsEf = rootQuery is null
            ? null
            : rootQuery.Provider is EnumerableQuery
                ? false
                : QueryRoot.Model(rootQuery.Expression) is not null
                    ? true
                    : null;

        List<JoinBy> ordered = joins.OrderBy(j => j.Sort).ToList();
        List<JoinedGateEntry> entries = new(ordered.Count);
        Dictionary<string, JoinedGateEntry> activeAliases = new(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < ordered.Count; index++)
        {
            JoinBy join = ordered[index];

            string alias = join.Alias?.Trim() ?? string.Empty;

            if (!Validator.IsIdentifier(alias) || ReservedNames.Starts(alias) || ReservedNames.HoldsOperator(alias))
            {
                throw new LogicException(ErrorCode.InvalidJoinAlias);
            }

            bool collides = CacheReflection.FindProperty(typeof(T), alias) is not null
                || rootGate.TypePolicy.Aliases.ContainsKey(alias);

            if (collides && !NamesOnlyHiddenValues(typeof(T), alias, rootGate))
            {
                throw new LogicException(ErrorCode.JoinAliasCollidesWithRootMember(alias));
            }

            if (activeAliases.ContainsKey(alias))
            {
                throw new LogicException(ErrorCode.DuplicateJoinAlias(alias));
            }

            join.Alias = alias;

            if (collides)
            {
                joins[joins.IndexOf(join)] = join = new ShadowingJoin(join);
            }

            string target = join.Target?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(target))
            {
                throw new LogicException(ErrorCode.InvalidJoinTarget);
            }

            join.Target = target;

            (Type targetType, IQueryable? targetSource) = ResolveGuardedJoinTarget(
                target,
                rootIsEf,
                joinSources,
                simulationJoinTargets,
                options,
                rootGate,
                trace);

            RowShape targetRows = targetSource is null ? RowShape.Unknown : RowShape.OfUntyped(targetSource);

            Gate joinGate = new(targetType, resolver, context, options, trace)
            {
                Rows = targetRows,
                RefusesSelects = SelectsRefusal.Declared(targetType)
            };

            if (join.On is null || join.On.Count == 0)
            {
                throw new LogicException(ErrorCode.JoinMustHaveConditions);
            }

            foreach (JoinCondition condition in join.On)
            {
                if (string.IsNullOrWhiteSpace(condition.LeftField)
                    || string.IsNullOrWhiteSpace(condition.RightField))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                // Canonicalize LeftField against sequentially active aliases (0..index-1) or TRoot.
                string rawLeft = condition.LeftField!.Trim();
                int dot = rawLeft.IndexOf('.');

                if (dot > 0
                    && activeAliases.TryGetValue(rawLeft[..dot].Trim(), out JoinedGateEntry? prevEntry))
                {
                    string rest = rawLeft[(dot + 1)..].Trim();

                    if (string.IsNullOrWhiteSpace(rest))
                    {
                        throw new LogicException(ErrorCode.InvalidField);
                    }

                    string canonicalRest = ResolveNameForType(prevEntry.TargetType, rest, prevEntry.Gate, computed: true);
                    string fullLeft = $"{prevEntry.Alias}.{canonicalRest}";
                    RecordJoinedSpelling(prevEntry, canonicalRest, rawLeft, trace);

                    condition.LeftField = fullLeft;
                    CheckJoinedDepth(prevEntry.Gate, prevEntry.Alias, canonicalRest, PolicyFeature.Join);
                    budget.Charge(canonicalRest, prevEntry.Gate);
                }
                else if (dot == -1 && activeAliases.ContainsKey(rawLeft))
                {
                    throw new LogicException(ErrorCode.JoinFieldMustBeComparable);
                }
                else
                {
                    string canonicalRoot = ResolveName<T>(rawLeft, rootGate, computed: true);
                    condition.LeftField = canonicalRoot;
                    rootGate.CheckDepth(canonicalRoot, PolicyFeature.Join);
                    budget.Charge(canonicalRoot, rootGate);
                }

                // Canonicalize RightField strictly against targetType.
                string rawRight = condition.RightField!.Trim();
                string canonicalRight = ResolveNameForType(targetType, rawRight, joinGate, computed: true);
                condition.RightField = canonicalRight;
                CheckJoinedDepth(joinGate, alias, canonicalRight, PolicyFeature.Join);
                budget.Charge(canonicalRight, joinGate);
            }

            JoinedGateEntry entry = new(index, join, alias, target, targetType, targetSource, joinGate);
            entries.Add(entry);
            activeAliases[alias] = entry;
        }

        return (entries, activeAliases);
    }

    private static (Type TargetType, IQueryable? Source) ResolveGuardedJoinTarget(
        string target,
        bool? rootIsEf,
        IReadOnlyDictionary<string, IQueryable>? joinSources,
        IReadOnlyDictionary<string, Type>? simulationJoinTargets,
        DwPolicyOptions options,
        Gate rootGate,
        PolicyTrace trace)
    {
        if (joinSources is not null)
        {
            IQueryable? matched = MatchDictionaryCaseInsensitive(joinSources, target);

            if (matched is not null)
            {
                // A hand-written IQueryable may state no element type at all.
                Type? elementType = matched.ElementType;

                if (elementType is not null)
                {
                    RefuseClosedTarget(elementType, target, options, rootGate, trace);
                }

                if (elementType is null || !elementType.IsClass || elementType == typeof(string))
                {
                    trace.Add(new PolicyDecision(
                        WholeClause, PolicyFeature.Join, PolicyAction.Denied, $"join target '{RefusalAudit.Escaped(RefusalAudit.Cut(target, FromQueryEngine.MaxNameLength))}' holds no rows of a class"));

                    // The strict tier answers as for a target the host never listed, so a caller cannot tell a
                    // listed source it cannot use from a name that matches nothing.
                    if (rootGate.HidesExistence)
                    {
                        throw new PolicyException(PolicyErrorCode.JoinTargetDenied, WholeClause, PolicyFeature.Join, options.Tier)
                        {
                            AuditPath = target
                        };
                    }

                    throw new LogicException(ErrorCode.JoinSourceMustBeClassType(target));
                }

                RefuseUntypedTarget(matched, elementType, target, options, rootGate, trace);

                if (rootIsEf is bool ef)
                {
                    bool targetIsInMemory = matched.Provider is EnumerableQuery;
                    bool targetIsEf = !targetIsInMemory && QueryRoot.Model(matched.Expression) is not null;

                    if ((ef && targetIsInMemory) || (!ef && targetIsEf))
                    {
                        throw new LogicException(ErrorCode.JoinProviderMismatch(target));
                    }
                }

                return (elementType, matched);
            }
        }
        else
        {
            // Simulation path: resolve from explicit type map or DwEntityCatalog.
            Type? simType = simulationJoinTargets is not null
                ? MatchDictionaryCaseInsensitive(simulationJoinTargets, target)
                : options.Entities.Resolve(target);

            if (simType is not null)
            {
                RefuseClosedTarget(simType, target, options, rootGate, trace);

                if (!simType.IsClass || simType == typeof(string))
                {
                    throw new LogicException(ErrorCode.JoinSourceMustBeClassType(target));
                }

                return (simType, null);
            }
        }

        // A target that matches nothing is text the caller wrote, of whatever length, and the reason and the
        // error answer with it. The audit cuts its own path.
        string named = RefusalAudit.Cut(target, FromQueryEngine.MaxNameLength);
        // Escaped as well as cut: a trace is written to logs too, and a line break in the name would forge a line.
        string origin = $"join target '{RefusalAudit.Escaped(named)}' is not exposed to this query";
        trace.Add(new PolicyDecision(WholeClause, PolicyFeature.Join, PolicyAction.Denied, origin));

        if (rootGate.HidesExistence)
        {
            throw new PolicyException(PolicyErrorCode.JoinTargetDenied, WholeClause, PolicyFeature.Join, options.Tier)
            {
                AuditPath = target
            };
        }

        throw new LogicException(ErrorCode.JoinTargetNotFound(named));
    }

    /// <summary>
    /// Refuses a target that is no <see cref="IQueryable{T}"/> of its own row type, as a non-generic wrapper is not.
    /// </summary>
    /// <remarks>
    /// A joined source is detached from tracking and scoped by typed calls made for its row type, and such a
    /// source fails them with an error that names CLR types. The strict tier refuses it exactly as a target the
    /// host never listed; any other answers as for a source whose rows are not objects of a class.
    /// </remarks>
    private static void RefuseUntypedTarget(
        IQueryable matched, Type elementType, string target, DwPolicyOptions options, Gate rootGate, PolicyTrace trace)
    {
        if (typeof(IQueryable<>).MakeGenericType(elementType).IsInstanceOfType(matched))
        {
            return;
        }

        trace.Add(new PolicyDecision(
            WholeClause, PolicyFeature.Join, PolicyAction.Denied, $"join target '{target}' is not a typed query of its row type"));

        if (rootGate.HidesExistence)
        {
            throw new PolicyException(PolicyErrorCode.JoinTargetDenied, WholeClause, PolicyFeature.Join, options.Tier)
            {
                AuditPath = target
            };
        }

        throw new LogicException(ErrorCode.JoinSourceMustBeClassType(target));
    }

    /// <summary>
    /// Refuses a target whose type declares it takes part in no join.
    /// </summary>
    /// <remarks>
    /// The strict tier refuses it exactly as a target the host never listed, so the two cannot be told apart.
    /// A dry run records the decision and joins it.
    /// </remarks>
    private static void RefuseClosedTarget(
        Type targetType, string target, DwPolicyOptions options, Gate rootGate, PolicyTrace trace)
    {
        if (!JoinsRefusal.Declared(targetType))
        {
            return;
        }

        trace.Add(new PolicyDecision(
            WholeClause, PolicyFeature.Join, PolicyAction.Denied, $"join target '{target}': {JoinsRefusal.Origin}"));

        if (rootGate.IsDryRun)
        {
            return;
        }

        throw new PolicyException(PolicyErrorCode.JoinTargetDenied, WholeClause, PolicyFeature.Join, options.Tier)
        {
            AuditPath = target,
            SourceOrigin = rootGate.HidesExistence ? null : JoinsRefusal.Origin
        };
    }

    private static TValue? MatchDictionaryCaseInsensitive<TValue>(
        IReadOnlyDictionary<string, TValue> dict,
        string key)
        where TValue : class
    {
        if (dict.TryGetValue(key, out TValue? exact))
        {
            return exact;
        }

        TValue? matched = null;
        int count = 0;

        foreach (KeyValuePair<string, TValue> kvp in dict)
        {
            if (string.Equals(kvp.Key?.Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                matched = kvp.Value;
                count++;
            }
        }

        return count == 1 ? matched : null;
    }

    private static string ResolveNameForType(Type entityType, string name, Gate gate, bool computed = true)
    {
        if (gate.TypePolicy.Aliases.Count == 0)
        {
            return gate.HidesExistence
                ? Expressible(TryValidateForType(entityType, name), name, gate, computed) ?? gate.Unknown(name)
                : CacheReflection.ValidatePropertyPath(entityType, name);
        }

        string spoken = name.Trim();
        List<string> candidates = new();

        if (gate.TypePolicy.Aliases.TryGetValue(spoken, out IReadOnlyList<string>? aliased))
        {
            foreach (string path in aliased)
            {
                Add(candidates, CacheReflection.ValidatePropertyPath(entityType, path));
            }
        }

        string? asPath = TryValidateForType(entityType, spoken);

        if (asPath is not null)
        {
            Add(candidates, asPath);
        }

        if (candidates.Count > 1 && OneMemberReachedManyWays(candidates) is { } declared)
        {
            candidates = new List<string> { declared };
        }

        if (candidates.Count > 1)
        {
            if (gate.HidesExistence)
            {
                gate.RecordAmbiguous(spoken, candidates);
                return gate.Unknown(spoken);
            }

            throw gate.Exception(spoken, PolicyFeature.None, PolicyErrorCode.AmbiguousFieldName, null);
        }

        if (candidates.Count == 0)
        {
            return gate.HidesExistence ? gate.Unknown(name) : CacheReflection.ValidatePropertyPath(entityType, name);
        }

        string canonical = candidates[0];

        if (gate.HidesExistence && Expressible(canonical, spoken, gate, computed) is null)
        {
            return gate.Unknown(spoken);
        }

        gate.RecordSpelling(canonical, spoken);
        return canonical;
    }

    private static string? TryValidateForType(Type entityType, string name)
    {
        try
        {
            return CacheReflection.ValidatePropertyPath(entityType, name);
        }
        catch (LogicException)
        {
            return null;
        }
    }

    private static string CanonicalizeJoinedFieldPath<T>(
        string rawField,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias,
        PolicyTrace trace,
        bool computed)
        where T : class
    {
        string trimmed = rawField.Trim();
        int dot = trimmed.IndexOf('.');

        if (dot == -1)
        {
            if (byAlias.ContainsKey(trimmed))
            {
                // A whole alias cannot be used where a comparable/value field path is required (Where, Order, Group, Aggregate).
                return rootGate.HidesExistence
                    ? rootGate.Unknown(trimmed)
                    : throw new LogicException(ErrorCode.InvalidField);
            }

            return ResolveName<T>(trimmed, rootGate, computed);
        }

        string prefix = trimmed[..dot].Trim();
        string rest = trimmed[(dot + 1)..].Trim();

        if (byAlias.TryGetValue(prefix, out JoinedGateEntry? entry))
        {
            if (string.IsNullOrWhiteSpace(rest))
            {
                throw new LogicException(ErrorCode.InvalidField);
            }

            string canonicalRest = ResolveNameForType(entry.TargetType, rest, entry.Gate, computed);
            RecordJoinedSpelling(entry, canonicalRest, trimmed, trace);
            return $"{entry.Alias}.{canonicalRest}";
        }

        return ResolveName<T>(trimmed, rootGate, computed);
    }

    private static string CanonicalizeJoinedSelectPath<T>(
        string rawField,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias,
        PolicyTrace trace,
        bool allowWholeAlias)
        where T : class
    {
        string trimmed = rawField.Trim();
        int dot = trimmed.IndexOf('.');

        if (dot == -1 && byAlias.TryGetValue(trimmed, out JoinedGateEntry? wholeEntry))
        {
            if (!allowWholeAlias)
            {
                throw new LogicException(ErrorCode.TypedSelectCannotProjectJoinedField(trimmed), trimmed);
            }

            return wholeEntry.Alias;
        }

        if (dot > 0 && byAlias.TryGetValue(trimmed[..dot].Trim(), out JoinedGateEntry? joinedEntry))
        {
            string rest = trimmed[(dot + 1)..].Trim();

            if (string.IsNullOrWhiteSpace(rest))
            {
                throw new LogicException(ErrorCode.InvalidField);
            }

            string canonicalRest = ResolveNameForType(joinedEntry.TargetType, rest, joinedEntry.Gate, computed: false);
            RecordJoinedSpelling(joinedEntry, canonicalRest, trimmed, trace);

            if (!allowWholeAlias && !joinedEntry.Gate.HidesExistence)
            {
                throw new LogicException(ErrorCode.TypedSelectCannotProjectJoinedField(trimmed), trimmed);
            }

            return $"{joinedEntry.Alias}.{canonicalRest}";
        }

        return ResolveName<T>(trimmed, rootGate, computed: false);
    }

    private static void RecordJoinedSpelling(JoinedGateEntry entry, string canonicalRest, string spokenFull, PolicyTrace trace)
    {
        string canonicalFull = $"{entry.Alias}.{canonicalRest}";

        if (!string.Equals(canonicalFull, spokenFull, StringComparison.Ordinal))
        {
            trace.RecordSpelling(canonicalFull, spokenFull);
        }
    }

    private static void CanonicalizeJoinedGroup<T>(
        ConditionGroup group,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias,
        PolicyTrace trace)
        where T : class
    {
        if (group.Conditions is not null)
        {
            foreach (Condition condition in group.Conditions)
            {
                if (string.IsNullOrWhiteSpace(condition.Field))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                condition.Field = CanonicalizeJoinedFieldPath<T>(condition.Field!, rootGate, byAlias, trace, computed: true);
            }
        }

        if (group.SubConditionGroups is not null)
        {
            foreach (ConditionGroup sub in group.SubConditionGroups)
            {
                CanonicalizeJoinedGroup<T>(sub, rootGate, byAlias, trace);
            }
        }
    }

    private static void CanonicalizeJoinedGrouping<T>(
        GroupBy? groupBy,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias,
        PolicyTrace trace)
        where T : class
    {
        if (groupBy is null)
        {
            return;
        }

        if (groupBy.Fields is not null)
        {
            for (int i = 0; i < groupBy.Fields.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(groupBy.Fields[i]))
                {
                    throw new LogicException(ErrorCode.InvalidField);
                }

                groupBy.Fields[i] = CanonicalizeJoinedFieldPath<T>(groupBy.Fields[i], rootGate, byAlias, trace, computed: true);
            }
        }

        if (groupBy.AggregateBy is not null)
        {
            foreach (AggregateBy aggregate in groupBy.AggregateBy)
            {
                if (!string.IsNullOrWhiteSpace(aggregate.Field))
                {
                    aggregate.Field = CanonicalizeJoinedFieldPath<T>(aggregate.Field!, rootGate, byAlias, trace, computed: true);
                }
            }
        }
    }

    private static (Gate OwnerGate, JoinedGateEntry? Joined, string RelativePath) RouteField(
        string canonicalField,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        int dot = canonicalField.IndexOf('.');

        if (dot > 0 && byAlias.TryGetValue(canonicalField[..dot], out JoinedGateEntry? entry))
        {
            return (entry.Gate, entry, canonicalField[(dot + 1)..]);
        }

        return (rootGate, null, canonicalField);
    }

    private static void CheckJoinedDepth(Gate joinGate, string alias, string? relativePath, PolicyFeature feature)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return;
        }

        // Prefixing with alias. adds one segment for the join hop itself, so MaxNavigationDepth bounds
        // the total chain length (join hop + inner navigations) uniformly.
        joinGate.CheckDepth($"{alias}.{relativePath}", feature);
    }

    private static void EnforceJoinedFilterDepth(
        Filter filter,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        CheckJoinedGroupDepth(filter.ConditionGroup, rootGate, byAlias);

        if (filter.Selects is not null)
        {
            foreach (string field in filter.Selects)
            {
                if (byAlias.ContainsKey(field))
                {
                    continue;
                }

                (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(field, rootGate, byAlias);

                if (joined is not null)
                {
                    CheckJoinedDepth(ownerGate, joined.Alias, rel, PolicyFeature.Select);
                }
                else
                {
                    rootGate.CheckDepth(rel, PolicyFeature.Select);
                }
            }
        }

        if (filter.Orders is not null)
        {
            foreach (OrderBy order in filter.Orders)
            {
                if (string.IsNullOrEmpty(order.Field))
                {
                    continue;
                }

                (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(order.Field!, rootGate, byAlias);

                if (joined is not null)
                {
                    CheckJoinedDepth(ownerGate, joined.Alias, rel, PolicyFeature.Order);
                }
                else
                {
                    rootGate.CheckDepth(rel, PolicyFeature.Order);
                }
            }
        }
    }

    private static void EnforceJoinedSummaryDepth(
        Summary summary,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        CheckJoinedGroupDepth(summary.ConditionGroup, rootGate, byAlias);

        if (summary.GroupBy?.Fields is not null)
        {
            foreach (string field in summary.GroupBy.Fields)
            {
                (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(field, rootGate, byAlias);

                if (joined is not null)
                {
                    CheckJoinedDepth(ownerGate, joined.Alias, rel, PolicyFeature.Group);
                }
                else
                {
                    rootGate.CheckDepth(rel, PolicyFeature.Group);
                }
            }
        }

        if (summary.GroupBy?.AggregateBy is not null)
        {
            foreach (AggregateBy agg in summary.GroupBy.AggregateBy)
            {
                if (string.IsNullOrEmpty(agg.Field))
                {
                    continue;
                }

                (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(agg.Field!, rootGate, byAlias);

                if (joined is not null)
                {
                    CheckJoinedDepth(ownerGate, joined.Alias, rel, PolicyFeature.Aggregate);
                }
                else
                {
                    rootGate.CheckDepth(rel, PolicyFeature.Aggregate);
                }
            }
        }
    }

    private static void CheckJoinedGroupDepth(
        ConditionGroup? group,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        if (group is null)
        {
            return;
        }

        if (group.Conditions is not null)
        {
            foreach (Condition condition in group.Conditions)
            {
                if (string.IsNullOrEmpty(condition.Field))
                {
                    continue;
                }

                (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(condition.Field!, rootGate, byAlias);

                if (joined is not null)
                {
                    CheckJoinedDepth(ownerGate, joined.Alias, rel, PolicyFeature.Where);
                }
                else
                {
                    rootGate.CheckDepth(rel, PolicyFeature.Where);
                }
            }
        }

        if (group.SubConditionGroups is not null)
        {
            foreach (ConditionGroup sub in group.SubConditionGroups)
            {
                CheckJoinedGroupDepth(sub, rootGate, byAlias);
            }
        }
    }

    private static void ChargeJoinedField(
        string? canonicalField,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias,
        Budget budget)
    {
        if (string.IsNullOrWhiteSpace(canonicalField))
        {
            return;
        }

        (Gate ownerGate, _, string rel) = RouteField(canonicalField!, rootGate, byAlias);
        budget.Charge(rel, ownerGate);
    }

    private static void SpendJoinedGroup(
        ConditionGroup? group,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias,
        Budget budget)
    {
        if (group is null)
        {
            return;
        }

        if (group.Conditions is not null)
        {
            foreach (Condition condition in group.Conditions)
            {
                ChargeJoinedField(condition.Field, rootGate, byAlias, budget);
            }
        }

        if (group.SubConditionGroups is not null)
        {
            foreach (ConditionGroup sub in group.SubConditionGroups)
            {
                SpendJoinedGroup(sub, rootGate, byAlias, budget);
            }
        }
    }

    private static void GateJoinOnKeys(
        List<JoinedGateEntry> joinedEntries,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        foreach (JoinedGateEntry entry in joinedEntries)
        {
            foreach (JoinCondition cond in entry.Join.On)
            {
                (Gate leftGate, _, string leftRel) = RouteField(cond.LeftField!, rootGate, byAlias);

                leftGate.RequireJoinKey(leftRel);
                entry.Gate.RequireJoinKey(cond.RightField!);
            }
        }
    }

    /// <summary>Reads how often each source can appear, and refuses a join that multiplies rows without bound.</summary>
    private static JoinCardinality GateCardinality(
        IQueryable? rootQuery,
        List<JoinedGateEntry> joinedEntries,
        Gate rootGate)
    {
        JoinCardinality cardinality = JoinCardinality.Read(
            rootQuery,
            joinedEntries.Select(entry => (entry.Join, entry.Source)).ToList());

        if (cardinality.ManyToMany is int position)
        {
            rootGate.CheckManyToMany(joinedEntries[position].Alias);
        }

        return cardinality;
    }

    /// <summary>
    /// Ends an order that tells root rows apart with the key of every source that repeats them.
    /// </summary>
    /// <remarks>
    /// The default order a type declares as its tiebreak makes a page total over that type's rows. A join
    /// matching several rows to one repeats the root row, and the copies then tie on every field of it, so a
    /// page could show one of them twice and another never. The default order's own rules apply: a key this
    /// caller may not order by is left out and recorded.
    /// </remarks>
    private static void OrderWithinRoot(
        List<OrderBy> orders,
        List<JoinedGateEntry> joinedEntries,
        JoinCardinality cardinality)
    {
        foreach (JoinedGateEntry entry in joinedEntries)
        {
            if (entry.Source is null || !cardinality.FansOut(entry.Index))
            {
                continue;
            }

            foreach (string member in RowKey.Of(entry.Source))
            {
                string field = $"{entry.Alias}.{member}";

                if (orders.Exists(order => string.Equals(order.Field, field, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                FieldPolicy policy = entry.Gate.PolicyFor(member, PolicyFeature.None);

                if (!policy.Allows(PolicyFeature.Order))
                {
                    entry.Gate.SkipDefaultOrder(member, policy);

                    if (!entry.Gate.IsDryRun)
                    {
                        continue;
                    }
                }

                entry.Gate.PolicyFor(member, PolicyFeature.Order);
                orders.Add(new OrderBy { Sort = orders.Max(order => order.Sort) + 1, Field = field });
            }
        }
    }

    private static void ValidateKeyTypesAfterGating(
        Type rootType,
        List<JoinBy> joins,
        List<JoinedGateEntry> joinedEntries)
    {
        // In dry-run an unknown field may remain unrefused; normal execution validates exact key compatibility through JoinScope.
        if (joinedEntries.Exists(e => e.Gate.IsDryRun))
        {
            return;
        }

        Dictionary<string, Type> targetTypeMap = new(StringComparer.OrdinalIgnoreCase);

        foreach (JoinedGateEntry entry in joinedEntries)
        {
            targetTypeMap[entry.Target] = entry.TargetType;
        }

        JoinScope.BuildForTypes(
            rootType,
            joins,
            (_, targetName) => targetTypeMap[targetName]);
    }

    private static void GateJoinedConditions(
        ConditionGroup? group,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        if (group is null)
        {
            return;
        }

        if (group.Conditions is not null)
        {
            foreach (Condition condition in group.Conditions)
            {
                (Gate ownerGate, _, string rel) = RouteField(condition.Field!, rootGate, byAlias);
                FieldPolicy policy = ownerGate.PolicyFor(rel, PolicyFeature.Where);

                if (!policy.Allows(PolicyFeature.Where))
                {
                    ownerGate.Deny(rel, PolicyFeature.Where, PolicyErrorCode.FieldDeniedForWhere, policy);
                }

                if (!policy.AllowsOperator(condition.Operator))
                {
                    ownerGate.Deny(rel, PolicyFeature.Where, PolicyErrorCode.OperatorNotAllowed, policy);
                }
            }
        }

        if (group.SubConditionGroups is not null)
        {
            foreach (ConditionGroup sub in group.SubConditionGroups)
            {
                GateJoinedConditions(sub, rootGate, byAlias);
            }
        }
    }

    private static void GateJoinedOrders(
        Filter filter,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        if (filter.Orders is null || filter.Orders.Count == 0)
        {
            return;
        }

        List<OrderBy> kept = new(filter.Orders.Count);

        foreach (OrderBy order in filter.Orders)
        {
            (Gate ownerGate, _, string rel) = RouteField(order.Field!, rootGate, byAlias);
            FieldPolicy policy = ownerGate.PolicyFor(rel, PolicyFeature.Order);

            if (policy.Allows(PolicyFeature.Order)
                || !ownerGate.Refuse(rel, PolicyFeature.Order, PolicyErrorCode.FieldDeniedForOrder, policy))
            {
                kept.Add(order);
            }
        }

        filter.Orders = kept;
    }

    private static (IReadOnlyList<string>? RootProjected, Dictionary<int, IReadOnlyList<string>?> JoinedProjected)
        GateJoinedSelects<T>(
            Filter filter,
            Gate rootGate,
            RowShape rootRows,
            List<JoinedGateEntry> joinedEntries,
            Dictionary<string, JoinedGateEntry> byAlias,
            bool isTypedRootProjection,
            bool synthesizeProjection)
        where T : class
    {
        Dictionary<int, IReadOnlyList<string>?> joinedProjected = new();

        if (isTypedRootProjection)
        {
            if (filter.Selects is not null && filter.Selects.Count > 0)
            {
                // Under Strict, gate any joined field for Select first so denied/unknown joined fields throw FieldDeniedForSelect
                // rather than disclosing TypedSelectCannotProjectJoinedField.
                foreach (string field in filter.Selects)
                {
                    (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(field, rootGate, byAlias);

                    if (joined is not null)
                    {
                        FieldPolicy jPolicy = ownerGate.PolicyFor(rel, PolicyFeature.Select);

                        if (!jPolicy.Allows(PolicyFeature.Select))
                        {
                            ownerGate.Refuse(rel, PolicyFeature.Select, PolicyErrorCode.FieldDeniedForSelect, jPolicy);
                        }

                        throw new LogicException(ErrorCode.TypedSelectCannotProjectJoinedField(field), field);
                    }
                }
            }

            GateSelects(filter, rootGate, synthesizeProjection, rootRows);
            return (filter.Selects, joinedProjected);
        }

        // Dynamic Filter projection across TRoot + Joined entities.
        if (filter.Selects is null || filter.Selects.Count == 0)
        {
            if (!synthesizeProjection)
            {
                return (null, joinedProjected);
            }

            List<string>? rootSynth = SynthesizedProjection(rootGate, rootRows);
            bool anySynth = rootSynth is not null;
            Dictionary<int, List<string>?> joinSynths = new();

            foreach (JoinedGateEntry entry in joinedEntries)
            {
                RowShape jRows = entry.Source is null ? RowShape.Unknown : RowShape.OfUntyped(entry.Source);
                List<string>? jSynth = TrySynthesizeForJoined(entry.Gate, jRows);
                joinSynths[entry.Index] = jSynth;

                if (jSynth is not null)
                {
                    anySynth = true;
                }
            }

            if (!anySynth)
            {
                // Nothing denied on TRoot or on any joined entity: keep null so default dynamic projection runs.
                foreach (JoinedGateEntry entry in joinedEntries)
                {
                    joinedProjected[entry.Index] = null;
                }

                return (null, joinedProjected);
            }

            List<string> combined = new();
            List<string> effectiveRoot;

            if (rootSynth is not null)
            {
                effectiveRoot = rootSynth;
            }
            else
            {
                // Nothing on the root is withheld, so the root hands back what it would with nothing withheld anywhere.
                effectiveRoot = rootRows.DefaultMembers(typeof(T));
            }

            combined.AddRange(effectiveRoot);

            foreach (JoinedGateEntry entry in joinedEntries)
            {
                List<string>? jSynth = joinSynths[entry.Index];

                if (jSynth is null)
                {
                    combined.Add(entry.Alias);
                    joinedProjected[entry.Index] = null;
                }
                else if (jSynth.Count > 0)
                {
                    foreach (string sub in jSynth)
                    {
                        combined.Add($"{entry.Alias}.{sub}");
                    }

                    joinedProjected[entry.Index] = jSynth;
                }
                else
                {
                    // Every field on this joined entity is denied for Select: omit it from the synthesized projection.
                    joinedProjected[entry.Index] = Array.Empty<string>();
                }
            }

            if (combined.Count == 0)
            {
                throw rootGate.Exception(WholeClause, PolicyFeature.Select, PolicyErrorCode.AllSelectsDenied, null);
            }

            filter.Selects = combined;
            return (effectiveRoot, joinedProjected);
        }

        // Caller provided explicit Selects list on dynamic joined query.
        List<string> keptCombined = new();
        List<string> rootRequested = new();
        Dictionary<int, (bool Whole, List<string> SubFields)> joinedRequested = new();
        List<JoinedGateEntry> joinedOrder = new();

        foreach (string sel in filter.Selects)
        {
            if (byAlias.TryGetValue(sel, out JoinedGateEntry? wholeEntry))
            {
                if (!joinedRequested.TryGetValue(wholeEntry.Index, out var bucket))
                {
                    bucket = (false, new List<string>());
                    joinedRequested[wholeEntry.Index] = bucket;
                    joinedOrder.Add(wholeEntry);
                }

                joinedRequested[wholeEntry.Index] = (true, bucket.SubFields);
                continue;
            }

            (_, JoinedGateEntry? joined, string rel) = RouteField(sel, rootGate, byAlias);

            if (joined is not null)
            {
                if (!joinedRequested.TryGetValue(joined.Index, out var bucket))
                {
                    bucket = (false, new List<string>());
                    joinedRequested[joined.Index] = bucket;
                    joinedOrder.Add(joined);
                }

                bucket.SubFields.Add(rel);
            }
            else
            {
                rootRequested.Add(rel);
            }
        }

        List<string> keptRoot = new();

        if (rootRequested.Count > 0)
        {
            keptRoot = GateProjection(rootRequested, rootGate, rootRows);

            if (keptRoot.Count > 0)
            {
                rootGate.CheckSelectsTaken();
                keptCombined.AddRange(keptRoot);
            }
        }

        foreach (JoinedGateEntry entry in joinedOrder)
        {
            (bool whole, List<string> subFields) = joinedRequested[entry.Index];
            RowShape jRows = entry.Source is null ? RowShape.Unknown : RowShape.OfUntyped(entry.Source);

            if (subFields.Count > 0)
            {
                List<string> keptSub = GateProjection(subFields, entry.Gate, jRows);

                if (keptSub.Count > 0)
                {
                    entry.Gate.CheckSelectsTaken();

                    foreach (string s in keptSub)
                    {
                        keptCombined.Add($"{entry.Alias}.{s}");
                    }

                    joinedProjected[entry.Index] = keptSub;
                }
                else
                {
                    joinedProjected[entry.Index] = Array.Empty<string>();
                }
            }
            else if (whole)
            {
                List<string>? narrowedWhole = TrySynthesizeForJoined(entry.Gate, jRows);

                if (narrowedWhole is null)
                {
                    keptCombined.Add(entry.Alias);
                    joinedProjected[entry.Index] = null;
                }
                else if (narrowedWhole.Count > 0)
                {
                    foreach (string s in narrowedWhole)
                    {
                        keptCombined.Add($"{entry.Alias}.{s}");
                    }

                    joinedProjected[entry.Index] = narrowedWhole;
                }
                else
                {
                    if (entry.Gate.IsStrict && !entry.Gate.IsDryRun)
                    {
                        throw entry.Gate.Exception(WholeClause, PolicyFeature.Select, PolicyErrorCode.FieldDeniedForSelect, null);
                    }

                    joinedProjected[entry.Index] = Array.Empty<string>();
                }
            }
        }

        if (keptCombined.Count == 0)
        {
            throw rootGate.Exception(WholeClause, PolicyFeature.Select, PolicyErrorCode.AllSelectsDenied, null);
        }

        filter.Selects = keptCombined;
        return (keptRoot, joinedProjected);
    }

    private static List<string>? TrySynthesizeForJoined(Gate joinGate, RowShape joinRows)
    {
        try
        {
            return SynthesizedProjection(joinGate, joinRows);
        }
        catch (PolicyException ex) when (ex.ErrorCode == PolicyErrorCode.AllSelectsDenied)
        {
            return new List<string>();
        }
    }

    private static void GateJoinedGrouping(
        GroupBy? groupBy,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        if (groupBy is null)
        {
            return;
        }

        if (groupBy.Fields is not null)
        {
            foreach (string field in groupBy.Fields)
            {
                (Gate ownerGate, _, string rel) = RouteField(field, rootGate, byAlias);
                FieldPolicy policy = ownerGate.PolicyFor(rel, PolicyFeature.Group);

                if (!policy.Allows(PolicyFeature.Group))
                {
                    ownerGate.Deny(rel, PolicyFeature.Group, PolicyErrorCode.FieldDeniedForGroup, policy);
                }
            }
        }

        if (groupBy.AggregateBy is not null)
        {
            foreach (AggregateBy agg in groupBy.AggregateBy)
            {
                if (string.IsNullOrWhiteSpace(agg.Field))
                {
                    continue;
                }

                (Gate ownerGate, _, string rel) = RouteField(agg.Field!, rootGate, byAlias);
                FieldPolicy policy = ownerGate.PolicyFor(rel, PolicyFeature.Aggregate);

                if (!policy.Allows(PolicyFeature.Aggregate))
                {
                    ownerGate.Deny(rel, PolicyFeature.Aggregate, PolicyErrorCode.FieldDeniedForAggregate, policy);
                }
            }
        }
    }

    private static Dictionary<string, List<(Gate OwnerGate, string RelativePath)>> BuildJoinedSummaryReferences(
        GroupBy? groupBy,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        Dictionary<string, List<(Gate OwnerGate, string RelativePath)>> references = new(StringComparer.OrdinalIgnoreCase);

        if (groupBy is null)
        {
            return references;
        }

        void AddRef(string name, Gate gate, string relPath)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            if (!references.TryGetValue(name, out var list))
            {
                list = new List<(Gate, string)>();
                references[name] = list;
            }

            if (!list.Exists(item => ReferenceEquals(item.OwnerGate, gate) && string.Equals(item.RelativePath, relPath, StringComparison.Ordinal)))
            {
                list.Add((gate, relPath));
            }
        }

        if (groupBy.Fields is not null)
        {
            foreach (string field in groupBy.Fields)
            {
                (Gate ownerGate, JoinedGateEntry? joined, string rel) = RouteField(field, rootGate, byAlias);

                AddRef(field, ownerGate, rel);
                AddRef(field.Replace(".", string.Empty), ownerGate, rel);

                foreach (KeyValuePair<string, IReadOnlyList<string>> aliasEntry in ownerGate.TypePolicy.Aliases)
                {
                    if (aliasEntry.Value.Contains(rel, StringComparer.OrdinalIgnoreCase))
                    {
                        if (joined is not null)
                        {
                            AddRef($"{joined.Alias}.{aliasEntry.Key}", ownerGate, rel);
                            AddRef($"{joined.Alias}{aliasEntry.Key}", ownerGate, rel);
                        }
                        else
                        {
                            AddRef(aliasEntry.Key, ownerGate, rel);
                        }
                    }
                }
            }
        }

        if (groupBy.AggregateBy is not null)
        {
            foreach (AggregateBy agg in groupBy.AggregateBy)
            {
                if (!string.IsNullOrWhiteSpace(agg.Alias) && !string.IsNullOrWhiteSpace(agg.Field))
                {
                    (Gate ownerGate, _, string rel) = RouteField(agg.Field!, rootGate, byAlias);
                    AddRef(agg.Alias!, ownerGate, rel);
                }
            }
        }

        return references;
    }

    private static void GateJoinedHaving(
        ConditionGroup? having,
        Dictionary<string, List<(Gate OwnerGate, string RelativePath)>> references)
    {
        if (having is null)
        {
            return;
        }

        if (having.Conditions is not null)
        {
            foreach (Condition condition in having.Conditions)
            {
                if (condition.Field is null
                    || !references.TryGetValue(condition.Field, out var targets))
                {
                    continue;
                }

                foreach ((Gate ownerGate, string rel) in targets)
                {
                    FieldPolicy policy = ownerGate.PolicyFor(rel, PolicyFeature.Where);

                    if (!policy.Allows(PolicyFeature.Where))
                    {
                        ownerGate.Deny(rel, PolicyFeature.Where, PolicyErrorCode.FieldDeniedForWhere, policy, condition.Field);
                    }

                    if (!policy.AllowsOperator(condition.Operator))
                    {
                        ownerGate.Deny(rel, PolicyFeature.Where, PolicyErrorCode.OperatorNotAllowed, policy, condition.Field);
                    }
                }
            }
        }

        if (having.SubConditionGroups is not null)
        {
            foreach (ConditionGroup sub in having.SubConditionGroups)
            {
                GateJoinedHaving(sub, references);
            }
        }
    }

    private static void GateJoinedSummaryOrders(
        Summary summary,
        Dictionary<string, List<(Gate OwnerGate, string RelativePath)>> references)
    {
        if (summary.Orders is null || summary.Orders.Count == 0)
        {
            return;
        }

        List<OrderBy> kept = new(summary.Orders.Count);

        foreach (OrderBy order in summary.Orders)
        {
            if (order.Field is null || !references.TryGetValue(order.Field, out var targets))
            {
                kept.Add(order);
                continue;
            }

            bool allowed = true;

            foreach ((Gate ownerGate, string rel) in targets)
            {
                FieldPolicy policy = ownerGate.PolicyFor(rel, PolicyFeature.Order);

                if (policy.Allows(PolicyFeature.Order))
                {
                    continue;
                }

                allowed &= !ownerGate.Refuse(rel, PolicyFeature.Order, PolicyErrorCode.FieldDeniedForOrder, policy, order.Field);
            }

            if (allowed)
            {
                kept.Add(order);
            }
        }

        summary.Orders = kept;
    }

    /// <summary>
    /// True when a name stands for nothing on the root but values this caller may use in no clause, and the tier
    /// hides that they are there.
    /// </summary>
    /// <remarks>
    /// A navigation is never one: a denial placed on it leaves what is beneath it to its own policy, so its name
    /// is one the caller may write.
    /// </remarks>
    private static bool NamesOnlyHiddenValues(Type rootType, string name, Gate rootGate)
    {
        if (!rootGate.HidesExistence)
        {
            return false;
        }

        List<string> paths = new();

        if (CacheReflection.FindProperty(rootType, name) is { } member)
        {
            paths.Add(member.Name);
        }

        if (rootGate.TypePolicy.Aliases.TryGetValue(name, out IReadOnlyList<string>? aliased))
        {
            paths.AddRange(aliased);
        }

        return paths.TrueForAll(path =>
            CacheReflection.GetFieldType(rootType, path) is { } type
            && (type.IsValueType || CacheReflection.IsSimpleType(type))
            && rootGate.DeniesEverything(path));
    }

    /// <summary>
    /// Adds the root's forced predicates above the caller's group, marked as the root's own.
    /// </summary>
    private static ConditionGroup? InjectIntoRoot<T>(ConditionGroup? callers, Gate rootGate)
        where T : class
    {
        ConditionGroup? whole = Inject<T>(callers, rootGate);

        if (whole is not null && !ReferenceEquals(whole, callers))
        {
            Mark(whole);
        }

        return whole;

        void Mark(ConditionGroup group)
        {
            group.Conditions = group.Conditions.ConvertAll(condition => (Condition)new RootCondition(condition));

            foreach (ConditionGroup sub in group.SubConditionGroups)
            {
                if (!ReferenceEquals(sub, callers))
                {
                    Mark(sub);
                }
            }
        }
    }

    private static ConditionGroup? InjectForType(Type entityType, ConditionGroup? callers, Gate gate)
    {
        if (gate.TypePolicy.Forced.Count == 0)
        {
            return callers;
        }

        List<Condition> injected = new(gate.TypePolicy.Forced.Count);
        List<ConditionGroup> widened = new();

        foreach (ForcedPredicate predicate in gate.TypePolicy.Forced)
        {
            Condition? condition = gate.MaterializeForType(entityType, predicate, injected.Count);

            if (condition is null)
            {
                continue;
            }

            if (WidensForType(entityType, predicate, condition.Field!))
            {
                condition.Sort = 0;

                widened.Add(new ConditionGroup
                {
                    Sort = widened.Count + 1,
                    Connector = Connector.Or,
                    Conditions = new List<Condition>
                    {
                        condition,
                        new()
                        {
                            Sort = 1,
                            Field = condition.Field,
                            DataType = condition.DataType,
                            Operator = Operator.IsNull
                        }
                    },
                    SubConditionGroups = new List<ConditionGroup>()
                });

                continue;
            }

            injected.Add(condition);
        }

        if (injected.Count == 0 && widened.Count == 0)
        {
            return callers;
        }

        ConditionGroup root = new()
        {
            Sort = 0,
            Connector = Connector.And,
            Conditions = injected,
            SubConditionGroups = new List<ConditionGroup>()
        };

        if (callers is not null)
        {
            callers.Sort = 0;
            root.SubConditionGroups.Add(callers);
        }

        root.SubConditionGroups.AddRange(widened);

        return root;
    }

    private static void VerifyRequiredForRoot(
        ConditionGroup? mainGroup,
        Gate rootGate,
        Dictionary<string, JoinedGateEntry> byAlias)
    {
        if (rootGate.TypePolicy.Required.Count == 0)
        {
            return;
        }

        Dictionary<string, List<Operator>> allBinding = new(StringComparer.OrdinalIgnoreCase);
        CollectBinding(mainGroup, ancestorsBind: true, allBinding);

        foreach (KeyValuePair<string, IReadOnlyList<Operator>> req in rootGate.TypePolicy.Required)
        {
            // Exclude any binding entry that actually belongs to a joined alias prefix.
            int dot = req.Key.IndexOf('.');
            bool isAliasPrefixed = dot > 0 && byAlias.ContainsKey(req.Key[..dot]);

            if (!isAliasPrefixed
                && allBinding.TryGetValue(req.Key, out List<Operator>? used)
                && used.Exists(op => req.Value.Contains(op)))
            {
                continue;
            }

            rootGate.RequireMissing(req.Key);
        }
    }

    private static void VerifyRequiredForJoinedEntity(
        JoinedGateEntry entry,
        ConditionGroup? innerForced,
        ConditionGroup? mainGroup)
    {
        if (entry.Gate.TypePolicy.Required.Count == 0)
        {
            return;
        }

        Dictionary<string, List<Operator>> binding = new(StringComparer.OrdinalIgnoreCase);
        CollectBinding(innerForced, ancestorsBind: true, binding);

        // Conjunctive conditions on <alias>.<Field> in the outer WHERE clause also narrow the joined rows.
        Dictionary<string, List<Operator>> outerBinding = new(StringComparer.OrdinalIgnoreCase);
        CollectBinding(mainGroup, ancestorsBind: true, outerBinding, skipRoots: true);
        string prefix = entry.Alias + ".";

        foreach (KeyValuePair<string, List<Operator>> kvp in outerBinding)
        {
            if (kvp.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string rel = kvp.Key[prefix.Length..];

                if (!binding.TryGetValue(rel, out List<Operator>? list))
                {
                    list = new List<Operator>();
                    binding[rel] = list;
                }

                foreach (Operator op in kvp.Value)
                {
                    // On a Left Join, Operator.IsNull matches unmatched NULL rows rather than narrowing the joined table.
                    if (entry.Join.Type == JoinType.Inner || op != Operator.IsNull)
                    {
                        list.Add(op);
                    }
                }
            }
        }

        foreach (KeyValuePair<string, IReadOnlyList<Operator>> req in entry.Gate.TypePolicy.Required)
        {
            if (binding.TryGetValue(req.Key, out List<Operator>? used)
                && used.Exists(op => req.Value.Contains(op)))
            {
                continue;
            }

            entry.Gate.RequireMissing(req.Key);
        }
    }

    private static IReadOnlyDictionary<string, ValueTransform>? CollectPastTheWalk(
        Type entityType,
        TypePolicy typePolicy,
        IReadOnlyList<string>? projectedSubPaths,
        PolicyResolver resolver,
        DwPolicyContext context)
    {
        if (projectedSubPaths is null)
        {
            return null;
        }

        Dictionary<string, ValueTransform>? found = null;

        foreach (string spelled in projectedSubPaths)
        {
            string path = AttributePolicyProvider.PolicyPath(entityType, spelled);

            if (path.Count(c => c == '.') < AttributePolicyProvider.MaxDepth
                || typePolicy.Transforms.ContainsKey(path))
            {
                continue;
            }

            if (resolver.Resolve(entityType, path, context).Transform is { IsEmpty: false } chain)
            {
                (found ??= new Dictionary<string, ValueTransform>(StringComparer.OrdinalIgnoreCase))[path] = chain;
            }
        }

        return found;
    }
}
