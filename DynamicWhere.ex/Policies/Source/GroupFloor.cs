using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Source;
using System.Globalization;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// The k-anonymity floor of design section 7.2: how small a group may be before it is suppressed,
/// and the column the suppression reads.
/// </summary>
/// <remarks>
/// Shared by the two halves that need it. The sanitizer decides whether to add the count, and the
/// result transformer decides which rows to drop — and both have to agree about the floor, or one
/// adds a column nobody reads or the other reads a column nobody added. One routine, called twice
/// with the same inputs.
/// </remarks>
internal static class GroupFloor
{
    /// <summary>
    /// The alias of the count the library adds for itself.
    /// </summary>
    /// <remarks>
    /// A plain identifier, because the alias is emitted verbatim into the generated projection and
    /// anything else either fails to parse or appends terms of its own. The leading underscores are
    /// what make it improbable rather than impossible for a caller to have chosen — which is why
    /// taking it is refused rather than assumed.
    /// </remarks>
    internal const string SizeAlias = "__dwGroupSize";

    /// <summary>
    /// The smallest group this summary may report.
    /// </summary>
    /// <param name="summary">The summary, after grouping has been canonicalized.</param>
    /// <param name="entityType">The type the summary is over, which says how the policy names each field.</param>
    /// <param name="policy">The type's policy, which carries each field's own floor.</param>
    /// <param name="options">The posture, which carries the global floor.</param>
    /// <returns>The effective floor, or one when nothing sets one.</returns>
    /// <remarks>
    /// The largest in play, never the last. Two fields each naming a floor both mean it, and
    /// honouring the smaller would answer for a group one of them was written to protect.
    /// <para>
    /// A field's floor is read from its transform chain, which is where the attribute that obscures
    /// the value declares how small a group it will tolerate being aggregated over. A field nothing
    /// transforms sets no floor of its own and leaves the global setting to decide.
    /// </para>
    /// </remarks>
    internal static int For(Summary summary, Type entityType, TypePolicy policy, DwPolicyOptions options)
    {
        int floor = options.Caps.MinGroupSize;

        if (summary.GroupBy?.AggregateBy is not { } aggregates)
        {
            return floor;
        }

        foreach (AggregateBy aggregate in aggregates)
        {
            if (string.IsNullOrWhiteSpace(aggregate.Field))
            {
                continue;
            }

            if (policy.Transforms.TryGetValue(
                    Resolution.AttributePolicyProvider.PolicyPath(entityType, aggregate.Field!), out ValueTransform? transform)
                && transform.MinGroupSize > floor)
            {
                floor = transform.MinGroupSize;
            }
        }

        return floor;
    }

    /// <summary>One floor a joined summary is held to, and the columns that measure a group against it.</summary>
    /// <param name="Floor">How many rows of the source a group must hold.</param>
    /// <param name="Columns">
    /// Each a count that never exceeds the number of those rows, so a group reaching the floor on any of them
    /// holds at least that many.
    /// </param>
    internal sealed record Joined(int Floor, IReadOnlyList<string> Columns);

    /// <summary>A count the library adds for itself, told apart from an aggregate the caller wrote.</summary>
    internal sealed class SizeColumn : AggregateBy
    {
        /// <summary>True when the field counted is the root's, whatever alias is spelled like it.</summary>
        internal bool OfRoot { get; init; }
    }

    /// <summary>How many columns stand in for a key no source declares.</summary>
    private const int MaxStandIns = 4;

    /// <summary>
    /// Adds the counts a joined summary's floors read, and the predicate that enforces them.
    /// </summary>
    /// <remarks>
    /// Without a join a group's size is its row count, because every row is one record. A join repeats
    /// records: one person joined to their twelve colleagues is twelve rows, and a floor reading the row
    /// count would answer for that one person. Each source is therefore held to its own floor, over its
    /// own distinct records: the root always, and a joined source whenever one of its fields is aggregated,
    /// since twelve shifts worked by one person are one salary.
    /// <para>
    /// Records are counted by the source's key. A composite key is counted column by column, and a source
    /// that declares no key by a few of its columns: the distinct values of any column are never more than
    /// the records holding them, so the count can hide a group large enough to report and can never report
    /// one that is not. The plain row count is kept where no join repeats the root.
    /// </para>
    /// </remarks>
    /// <param name="summary">The sanitized summary, modified in place.</param>
    /// <param name="rootType">The root entity type.</param>
    /// <param name="root">The root query, or null in a simulation.</param>
    /// <param name="plan">The plan the summary belongs to, which carries each joined source and its policy.</param>
    /// <param name="cardinality">What the joins can repeat.</param>
    /// <param name="options">The posture, which carries the global floor.</param>
    /// <param name="dryRun">True to add the counts without the predicate.</param>
    /// <param name="trace">Collects the record that the floor was applied.</param>
    /// <returns>The floors in force, empty when none applies.</returns>
    /// <exception cref="ArgumentException">Thrown when the caller has already used a reserved alias.</exception>
    internal static IReadOnlyList<Joined> InjectJoined(
        Summary summary,
        Type rootType,
        IQueryable? root,
        FilterSanitizer.SanitizedJoinPlan<Summary> plan,
        JoinCardinality cardinality,
        DwPolicyOptions options,
        bool dryRun,
        PolicyTrace trace)
    {
        if (summary.GroupBy is null)
        {
            return Array.Empty<Joined>();
        }

        summary.GroupBy.AggregateBy ??= new List<AggregateBy>();

        List<string> rootFields = new();
        Dictionary<int, List<string>> joinedFields = new();

        foreach (AggregateBy aggregate in summary.GroupBy.AggregateBy)
        {
            if (string.IsNullOrWhiteSpace(aggregate.Field))
            {
                continue;
            }

            int dot = aggregate.Field!.IndexOf('.');
            FilterSanitizer.SanitizedJoinedEntity? owner = dot > 0
                ? plan.JoinedEntities.FirstOrDefault(joined => string.Equals(
                    joined.Alias, aggregate.Field[..dot], StringComparison.OrdinalIgnoreCase))
                : null;

            if (owner is null)
            {
                rootFields.Add(aggregate.Field);
            }
            else if (joinedFields.TryGetValue(owner.Index, out List<string>? fields))
            {
                fields.Add(aggregate.Field[(dot + 1)..]);
            }
            else
            {
                joinedFields[owner.Index] = new List<string> { aggregate.Field[(dot + 1)..] };
            }
        }

        List<(int Floor, List<string?> Counted, bool OfRoot)> measured = new();
        int rootFloor = Floor(rootType, plan.RootPolicy, rootFields, options);

        if (rootFloor > 1)
        {
            measured.Add((
                rootFloor,
                cardinality.RootOnce
                    ? new List<string?> { null }
                    : Counted(root, rootType, rootFields, prefix: string.Empty),
                true));
        }

        foreach (FilterSanitizer.SanitizedJoinedEntity joined in plan.JoinedEntities)
        {
            if (joinedFields.TryGetValue(joined.Index, out List<string>? fields)
                && Floor(joined.TargetType, joined.TypePolicy, fields, options) is > 1 and int floor)
            {
                measured.Add((floor, Counted(joined.Source, joined.TargetType, fields, joined.Alias + "."), false));
            }
        }

        if (measured.Count == 0)
        {
            return Array.Empty<Joined>();
        }

        // Every alias beginning with the library's, since more than one column may be needed.
        Reserve(summary.Having);

        if (summary.Orders?.FirstOrDefault(order => IsReserved(order.Field)) is { } ordered)
        {
            throw new ArgumentException(ordered.Field);
        }

        if (summary.GroupBy.AggregateBy.FirstOrDefault(aggregate => IsReserved(aggregate.Alias)) is { } taken)
        {
            throw new ArgumentException(taken.Alias);
        }

        List<Joined> floors = new(measured.Count);
        int added = 0;

        foreach ((int floor, List<string?> counted, bool ofRoot) in measured)
        {
            List<string> columns = new(counted.Count);

            foreach (string? field in counted)
            {
                string alias = added == 0 ? SizeAlias : SizeAlias + added.ToString(CultureInfo.InvariantCulture);

                added++;
                columns.Add(alias);

                summary.GroupBy.AggregateBy.Add(new SizeColumn
                {
                    Field = field,
                    Aggregator = field is null ? Aggregator.Count : Aggregator.CountDistinct,
                    Alias = alias,
                    OfRoot = ofRoot
                });
            }

            floors.Add(new Joined(floor, columns));
        }

        if (dryRun)
        {
            return floors;
        }

        // Filtered by the database, for the reasons Inject gives: the totals then describe the groups
        // returned, and a page is not thinned after it was cut.
        ConditionGroup reached = new() { Sort = 1, Connector = Connector.And };

        if (summary.Having is not null)
        {
            summary.Having.Sort = 0;
            reached.SubConditionGroups.Add(summary.Having);
        }

        foreach (Joined floor in floors)
        {
            ConditionGroup any = new() { Sort = reached.SubConditionGroups.Count + 1, Connector = Connector.Or };

            foreach (string column in floor.Columns)
            {
                any.Conditions.Add(new Condition
                {
                    Sort = any.Conditions.Count + 1,
                    Field = column,
                    DataType = DataType.Number,
                    Operator = Operator.GreaterThanOrEqual,
                    Values = { floor.Floor.ToString(CultureInfo.InvariantCulture) }
                });
            }

            reached.SubConditionGroups.Add(any);

            trace.Add(new PolicyDecision(
                SizeAlias,
                PolicyFeature.Aggregate,
                PolicyAction.Dropped,
                $"groups below the group floor of {floor.Floor} are excluded by the query"));
        }

        summary.Having = reached;

        return floors;
    }

    /// <summary>The largest floor in play for one source, as <see cref="For"/> reads it for a whole summary.</summary>
    private static int Floor(Type type, TypePolicy policy, IEnumerable<string> fields, DwPolicyOptions options)
    {
        int floor = options.Caps.MinGroupSize;

        foreach (string field in fields)
        {
            if (policy.Transforms.TryGetValue(
                    Resolution.AttributePolicyProvider.PolicyPath(type, field), out ValueTransform? transform)
                && transform.MinGroupSize > floor)
            {
                floor = transform.MinGroupSize;
            }
        }

        return floor;
    }

    /// <summary>The fields whose distinct values count a source's records.</summary>
    private static List<string?> Counted(IQueryable? source, Type type, List<string> fields, string prefix)
    {
        IReadOnlyList<string> key = source is null ? Array.Empty<string>() : RowKey.Of(source);

        if (key.Count > 0)
        {
            return key.Select(member => (string?)(prefix + member)).ToList();
        }

        RowShape rows = source is null ? RowShape.Unknown : RowShape.OfUntyped(source);

        return fields
            .Concat(CacheReflection.GetTypeProperties(type).Values
                .Where(member => member.CanRead
                                 && member.GetIndexParameters().Length == 0
                                 && !ReservedNames.Starts(member.Name)
                                 && !ReservedNames.HoldsOperator(member.Name)
                                 && CacheReflection.IsSimpleType(member.PropertyType)
                                 && rows.CarriesValue(member.Name))
                .Select(member => member.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxStandIns)
            .Select(member => (string?)(prefix + member))
            .ToList();
    }

    private static bool IsReserved(string? name) =>
        name is not null && name.StartsWith(SizeAlias, StringComparison.OrdinalIgnoreCase);

    private static void Reserve(ConditionGroup? group)
    {
        if (group?.Conditions?.FirstOrDefault(condition => IsReserved(condition?.Field)) is { } taken)
        {
            throw new ArgumentException(taken.Field);
        }

        foreach (ConditionGroup nested in group?.SubConditionGroups ?? Enumerable.Empty<ConditionGroup>())
        {
            Reserve(nested);
        }
    }

    /// <summary>
    /// Adds the count the floor reads, or returns the summary untouched when no floor applies.
    /// </summary>
    /// <param name="summary">The sanitized summary, modified in place.</param>
    /// <param name="floor">The effective floor.</param>
    /// <param name="dryRun">
    /// True to add the count without the predicate that enforces it, so the transformer can record
    /// what would have been dropped.
    /// </param>
    /// <param name="trace">Collects the record that the floor was applied.</param>
    /// <returns>True when a count was added and must be removed from the result again.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when the caller has already used the reserved alias.
    /// </exception>
    /// <remarks>
    /// Added after gating, never before. This is the library counting on its own behalf, the way a
    /// forced predicate is the library filtering on the caller's — running it through the gate would
    /// check the caller's policy against a column the caller did not write, and charging it to the
    /// query budget would bill them for the library's own control.
    /// <para>
    /// <c>Count</c> takes no field, so nothing has to be chosen and nothing can be refused: the
    /// pipeline emits <c>Count()</c> over the group whatever the field says.
    /// </para>
    /// </remarks>
    internal static bool Inject(Summary summary, int floor, bool dryRun, PolicyTrace trace)
    {
        if (floor <= 1 || summary.GroupBy is null)
        {
            return false;
        }

        // The alias is the library's, everywhere it can appear. Reserving it in the aggregate list
        // alone left it usable in Having and in Orders, where the gate leaves an unrecognized name
        // untouched and the validator — which runs after this injection — then sees a legitimate
        // aggregate alias. A caller could bind to the count this control keeps for itself.
        Refuse(summary.Having);

        if (summary.Orders is not null)
        {
            foreach (OrderBy order in summary.Orders)
            {
                if (string.Equals(order.Field, SizeAlias, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(SizeAlias);
                }
            }
        }

        // A grouped summary with no aggregates is legal, and the list can genuinely be null despite
        // its property initializer: JSON carrying "aggregateBy": null overwrites the initializer,
        // which is why GroupBy.Clone already handles it and why all six readers in FilterSanitizer
        // null-check it. This routine has to as well, and then needs somewhere to put the size
        // column. Assigning here is safe because Inject only ever sees the sanitizer's deep clone.
        summary.GroupBy.AggregateBy ??= new List<AggregateBy>();

        foreach (AggregateBy existing in summary.GroupBy.AggregateBy)
        {
            if (string.Equals(existing.Alias, SizeAlias, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(SizeAlias);
            }
        }

        summary.GroupBy.AggregateBy.Add(new AggregateBy
        {
            Aggregator = Aggregator.Count,
            Alias = SizeAlias
        });

        // Filtered by the database rather than by the transformer, so the floor governs the whole
        // answer and not only the rows on the page. Suppressing after the query left TotalCount
        // and PageCount describing a result that was never returned — a count of the groups the
        // floor exists to hide — and, because suppression ran after Skip and Take, thinned each
        // page without backfilling it, so no sequence of requests ever returned the surviving
        // groups in full.
        //
        // Not in a dry run. That posture records what it would have done and does nothing, and a
        // predicate the database applied cannot be un-applied; ResultTransformer.Suppress records
        // the drops there instead.
        if (!dryRun)
        {
            ConditionGroup reached = new()
            {
                Sort = 1,
                Connector = Connector.And,
                Conditions =
                {
                    new Condition
                    {
                        Sort = 1,
                        Field = SizeAlias,
                        DataType = DataType.Number,
                        Operator = Operator.GreaterThanOrEqual,
                        Values = { floor.ToString(CultureInfo.InvariantCulture) }
                    }
                }
            };

            if (summary.Having is not null)
            {
                reached.SubConditionGroups.Add(summary.Having);
            }

            summary.Having = reached;

            // One record for the control, not one per group. An operator asking why a department
            // is missing still gets an answer that is not "look at the data", and the answer no
            // longer names the sizes of the groups the floor exists to hide — which the per-group
            // records handed back to the caller in the trace they can read.
            trace.Add(new PolicyDecision(
                SizeAlias,
                PolicyFeature.Aggregate,
                PolicyAction.Dropped,
                $"groups below the group floor of {floor} are excluded by the query"));
        }

        return true;
    }

    /// <summary>Refuses a having clause that has taken the alias this control reserves.</summary>
    private static void Refuse(ConditionGroup? group)
    {
        if (group is null)
        {
            return;
        }

        // Either list can be null despite its initializer, as AggregateBy can above: a request body
        // carrying "conditions": null or "subConditionGroups": null overwrites it. The pipeline takes
        // such a group, and every other reader in the gate checks; this one did not, so with the floor
        // on, which is the default, a summary that runs unguarded failed guarded with a null reference.
        if (group.Conditions is not null)
        {
            foreach (Condition condition in group.Conditions)
            {
                if (string.Equals(condition?.Field, SizeAlias, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(SizeAlias);
                }
            }
        }

        if (group.SubConditionGroups is not null)
        {
            foreach (ConditionGroup sub in group.SubConditionGroups)
            {
                Refuse(sub);
            }
        }
    }
}
