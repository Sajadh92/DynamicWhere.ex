using System.Collections;
using System.Dynamic;
using System.Reflection;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Masking;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// Step five of the sandwich: what a result looks like on its way out.
/// </summary>
/// <remarks>
/// Entities and projections are walked by path, which the graph walker does. A summary is different
/// enough to need its own routine: its rows are not entities, its columns are named after grouping
/// keys with their dots stripped and after aggregate aliases, and transforming a grouping key can
/// make two rows collide in a way no entity result can.
/// </remarks>
internal static class ResultTransformer
{
    /// <summary>Transforms the rows of an entity or projection result.</summary>
    /// <param name="rows">The materialized rows.</param>
    /// <param name="entityType">The type the query was written over, whose paths the policy names.</param>
    /// <param name="policy">The type's policy.</param>
    /// <param name="projected">The projection the rows were read through, or null for whole rows.</param>
    /// <param name="context">The caller.</param>
    /// <param name="options">The enforcement posture.</param>
    /// <param name="trace">Collects what was transformed.</param>
    /// <param name="attributes">False when the resolver in force reads no attributes at all.</param>
    /// <param name="past">
    /// The transforms of members the projection names past the attribute walk's depth, which the
    /// type's own list does not hold, or null.
    /// </param>
    /// <returns>The audited members the rows hand back where no path names them, for the caller to record.</returns>
    internal static IReadOnlyList<GraphWalker.UnnamedRead> Rows(
        IEnumerable rows,
        Type entityType,
        TypePolicy policy,
        IReadOnlyCollection<string>? projected,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace,
        bool attributes,
        IReadOnlyDictionary<string, ValueTransform>? past = null) =>
        GraphWalker.Apply(rows, entityType, policy, projected, context, options, trace, attributes, past);

    /// <summary>
    /// Rewrites the column names of generated rows into the caller's own vocabulary.
    /// </summary>
    /// <param name="rows">The materialized rows. Replaced in place when anything is renamed.</param>
    /// <param name="policy">The type's policy, whose alias map is the vocabulary.</param>
    /// <param name="trace">Collects what was renamed.</param>
    /// <param name="drop">
    /// A column to omit from the rebuilt rows, or null to keep every column. The group-size count
    /// the floor adds for itself is removed this way — one re-projection does both jobs rather than
    /// two rebuilding the same rows twice.
    /// </param>
    /// <remarks>
    /// The outbound half of <c>[DwAlias]</c>. Renaming a column is not mutating a value: a generated
    /// projection bakes its property names in when the query is built, so the only way to change one
    /// is to re-project — which is why this runs after materialization and only on the surfaces
    /// whose rows are generated rather than instances of the caller's own type.
    /// <para>
    /// Nothing aliased, nothing rebuilt. When no projected column carries an alias the list is left
    /// exactly as the pipeline produced it, so every caller who does not use the feature sees the
    /// shape they saw before it existed.
    /// </para>
    /// <para>
    /// The alias is used whichever spelling the caller wrote going in. An alias is the public name
    /// of the field, not an echo of the request — two callers asking for the same data would
    /// otherwise get two different shapes from one query.
    /// </para>
    /// </remarks>
    internal static void Rename(
        List<dynamic>? rows, TypePolicy policy, PolicyTrace trace, string? drop = null)
    {
        if (rows is null || rows.Count == 0 || (policy.Aliases.Count == 0 && drop is null))
        {
            return;
        }

        // Inverted from the sanitizer's map, which answers "what could this name mean" because that
        // is the question going in. A name standing for more than one path is refused inbound and is
        // skipped here for the same reason: renaming two columns to one name would lose one of them
        // outright, where the inbound refusal at least says so.
        Dictionary<string, string> byColumn = new(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, IReadOnlyList<string>> entry in policy.Aliases)
        {
            if (entry.Value.Count != 1)
            {
                continue;
            }

            // A generated projection names a nested column by its path with the dots removed, which
            // is the spelling the validator accepts for a group-by key for the same reason.
            byColumn[entry.Value[0].Replace(".", string.Empty)] = entry.Key;
        }

        // Not "no aliases, nothing to do" any more. There is a second reason to rebuild a row —
        // removing the group-size count the floor added for itself — and returning here on an empty
        // alias map left that column in the caller's result on every type that happens not to use
        // aliases, which is most of them.
        if (byColumn.Count == 0 && drop is null)
        {
            return;
        }

        List<string> renamed = new();

        for (int i = 0; i < rows.Count; i++)
        {
            object? row = rows[i];

            if (row is null)
            {
                continue;
            }

            ExpandoObject? rebuilt = Rebuild(
                row, byColumn, renamed, drop is null ? Array.Empty<string>() : new[] { drop });

            if (rebuilt is not null)
            {
                rows[i] = rebuilt;
            }
        }

        foreach (string column in renamed)
        {
            trace.Add(new PolicyDecision(
                column, PolicyFeature.Select, PolicyAction.Allowed,
                $"emitted as '{byColumn[column]}'"));
        }
    }

    /// <summary>
    /// Rebuilds one row under the caller's names, or returns null when none of its columns is
    /// aliased.
    /// </summary>
    /// <remarks>
    /// An <see cref="ExpandoObject"/> because it is both a dynamic object and a string-keyed
    /// dictionary: existing dynamic member access keeps working, serializers emit it as a plain
    /// object, and a test can read a column by name without reflection.
    /// </remarks>
    private static ExpandoObject? Rebuild(
        object row, Dictionary<string, string> byColumn, List<string> renamed, IReadOnlyCollection<string> drop)
    {
        Dictionary<string, PropertyInfo> properties = CacheReflection.GetTypeProperties(row.GetType());

        bool any = false;

        foreach (KeyValuePair<string, PropertyInfo> property in properties)
        {
            if (byColumn.ContainsKey(property.Key)
                || drop.Contains(property.Key, StringComparer.OrdinalIgnoreCase))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return null;
        }

        ExpandoObject rebuilt = new();
        IDictionary<string, object?> columns = rebuilt!;

        foreach (KeyValuePair<string, PropertyInfo> property in properties)
        {
            if (property.Value.GetIndexParameters().Length != 0
                || drop.Contains(property.Key, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            // Not onto a name the row already carries: writing there would emit one column under
            // another's name and drop that other's value outright. The startup scan reports such an
            // alias as an error; a deployment that runs without scanning keeps both columns.
            string name = byColumn.TryGetValue(property.Key, out string? alias)
                           && (string.Equals(alias, property.Key, StringComparison.OrdinalIgnoreCase)
                               || !properties.ContainsKey(alias))
                ? alias
                : property.Key;

            if (!ReferenceEquals(name, property.Key) && !renamed.Contains(property.Key))
            {
                renamed.Add(property.Key);
            }

            columns[name] = MutatorCache.Read(property.Value, row);
        }

        return rebuilt;
    }

    /// <summary>
    /// Drops every group smaller than the floor, recording each one.
    /// </summary>
    /// <param name="result">The materialized summary, modified in place.</param>
    /// <param name="floor">The effective floor. One or less suppresses nothing.</param>
    /// <param name="dryRun">True to record what would have been dropped and drop nothing.</param>
    /// <param name="trace">Collects what was suppressed.</param>
    /// <returns>How many groups were dropped.</returns>
    /// <remarks>
    /// Design section 7.2's k-anonymity floor. Aggregation over a group of one returns that row's
    /// exact value under any function, so permitting a transformed field to be aggregated without a
    /// floor hands back precisely what the transform was there to hide.
    /// <para>
    /// Every drop is recorded. A group that is simply absent cannot be told from a group that never
    /// existed, and an operator asking why a department is missing from a report needs an answer
    /// that is not "look at the data".
    /// </para>
    /// <para>
    /// A row whose size column cannot be read is dropped rather than kept. The column is one this
    /// library added for itself, so failing to find it means the floor has no idea how large the
    /// group is — and answering anyway is exactly the disclosure the floor exists to prevent.
    /// </para>
    /// </remarks>
    internal static int Suppress(
        SummaryResult result, int floor, bool dryRun, PolicyTrace trace)
    {
        if (floor <= 1 || result.Data.Count == 0)
        {
            return 0;
        }

        List<dynamic> kept = new(result.Data.Count);
        int dropped = 0;

        foreach (object row in result.Data)
        {
            int? size = SizeOf(row);

            if (size is not null && size >= floor)
            {
                kept.Add(row);

                continue;
            }

            dropped++;

            trace.Add(new PolicyDecision(
                GroupFloor.SizeAlias,
                PolicyFeature.Aggregate,
                PolicyAction.Dropped,
                size is null
                    ? $"a group whose size could not be read, below the group floor of {floor}"
                    : $"a group of {size}, below the group floor of {floor}"));
        }

        // A dry run records what it would have done and does not do it, as every other decision
        // under that posture does. The evidence is the point of the posture.
        if (!dryRun)
        {
            result.Data = kept;
        }

        return dropped;
    }

    /// <summary>
    /// Drops every group of a joined summary that holds too few records of some source, recording each one.
    /// </summary>
    /// <remarks>
    /// As <see cref="Suppress"/>, once per floor. A group has to reach every floor, on any of the columns
    /// that measure it; a column that cannot be read reaches nothing.
    /// </remarks>
    internal static void SuppressJoined(
        SummaryResult result, IReadOnlyList<GroupFloor.Joined> floors, bool dryRun, PolicyTrace trace)
    {
        if (floors.Count == 0 || result.Data.Count == 0)
        {
            return;
        }

        List<dynamic> kept = new(result.Data.Count);

        foreach (object row in result.Data)
        {
            bool small = false;

            foreach (GroupFloor.Joined floor in floors)
            {
                int? size = floor.Columns.Max(column => SizeOf(row, column));

                if (size is not null && size >= floor.Floor)
                {
                    continue;
                }

                small = true;

                trace.Add(new PolicyDecision(
                    GroupFloor.SizeAlias,
                    PolicyFeature.Aggregate,
                    PolicyAction.Dropped,
                    size is null
                        ? $"a group whose size could not be read, below the group floor of {floor.Floor}"
                        : $"a group of {size}, below the group floor of {floor.Floor}"));
            }

            if (!small)
            {
                kept.Add(row);
            }
        }

        if (!dryRun)
        {
            result.Data = kept;
        }
    }

    /// <summary>Reads a size column this library added, or null when it cannot be read.</summary>
    private static int? SizeOf(object row, string alias = GroupFloor.SizeAlias)
    {
        PropertyInfo? column = CacheReflection.FindProperty(row.GetType(), alias);

        if (column is null)
        {
            return null;
        }

        object? value = MutatorCache.Read(column, row);

        try
        {
            return value is null ? null : Convert.ToInt32(value);
        }
        catch (Exception conversion)
            when (conversion is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>
    /// Transforms the keys and aggregates of a summary, then refuses a result whose keys collide.
    /// </summary>
    /// <remarks>
    /// Grouping runs in SQL against real values, so the groups and their counts are correct before
    /// anything here happens. Only then are the keys transformed, which is what keeps a masked field
    /// groupable at all — masking first would merge distinct values in the database and produce
    /// counts that answer a different question.
    /// <para>
    /// The risk that creates is collision: two real keys can transform to the same output, leaving a
    /// table with duplicate keys whose counts do not add up. That is refused rather than merged.
    /// Merging would invent a number nobody computed, and returning it would hand back a result that
    /// reads as wrong.
    /// </para>
    /// </remarks>
    /// <exception cref="PolicyException">Thrown when two groups collide after transformation.</exception>
    internal static void Summary(
        SummaryResult result,
        Summary summary,
        Type entityType,
        TypePolicy policy,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace)
    {
        if (policy.Transforms.Count == 0 || result.Data.Count == 0)
        {
            return;
        }

        List<Column> keys = KeyColumns(summary, entityType, policy);
        List<Column> aggregates = AggregateColumns(summary, entityType, policy);

        if (keys.Count == 0 && aggregates.Count == 0)
        {
            return;
        }

        foreach (Column column in keys.Concat(aggregates))
        {
            Apply(result.Data, column, context, options, trace);
        }

        if (keys.Count > 0)
        {
            RefuseCollisions(result.Data, keys, context, options);
        }
    }

    /// <summary>
    /// The grouping keys that carry a transform, paired with the column each one becomes.
    /// </summary>
    /// <remarks>
    /// The projection emits a grouping key with its dots stripped — <c>Contact.Phone</c> becomes
    /// <c>ContactPhone</c> — which is the third spelling of a field this library accepts and the one
    /// a previous phase missed. The column is found by that name and the policy by the path.
    /// </remarks>
    private static List<Column> KeyColumns(Summary summary, Type entityType, TypePolicy policy)
    {
        List<Column> columns = new();

        if (summary.GroupBy?.Fields is null)
        {
            return columns;
        }

        foreach (string field in summary.GroupBy.Fields)
        {
            if (policy.Transforms.TryGetValue(Resolution.AttributePolicyProvider.PolicyPath(entityType, field), out ValueTransform? chain))
            {
                columns.Add(new Column(field.Replace(".", string.Empty), field, chain));
            }
        }

        return columns;
    }

    /// <summary>
    /// The aggregates whose source field carries a transform, paired with their alias column.
    /// </summary>
    /// <remarks>
    /// An aggregate of a transformed field is transformed too. A salary rounded to the nearest band
    /// stays useful when summed; a masked one becomes a mask, which is the honest rendering of a
    /// number the caller may not see. A count carries no field and so inherits nothing.
    /// </remarks>
    private static List<Column> AggregateColumns(Summary summary, Type entityType, TypePolicy policy)
    {
        List<Column> columns = new();

        if (summary.GroupBy?.AggregateBy is null)
        {
            return columns;
        }

        foreach (AggregateBy aggregate in summary.GroupBy.AggregateBy)
        {
            if (!string.IsNullOrWhiteSpace(aggregate.Field)
                && !string.IsNullOrWhiteSpace(aggregate.Alias)
                && policy.Transforms.TryGetValue(Resolution.AttributePolicyProvider.PolicyPath(entityType, aggregate.Field!), out ValueTransform? chain))
            {
                columns.Add(new Column(aggregate.Alias!, aggregate.Field!, chain));
            }
        }

        return columns;
    }

    /// <summary>Transforms one column across every row.</summary>
    private static void Apply(
        List<dynamic> rows,
        Column column,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace)
    {
        bool applied = false;

        foreach (object row in rows)
        {
            PropertyInfo property = CacheReflection.FindProperty(row.GetType(), column.Name)
                ?? throw new InvalidOperationException(
                    $"'{column.Path}' is transformed by policy, but the summary has no column " +
                    $"'{column.Name}'. The value would otherwise be emitted exactly as stored.");

            object? value = MutatorCache.Read(property, row);

            object? replacement = TransformPipeline.Apply(
                column.Chain, value, property.PropertyType,
                new DwTransformContext(row, column.Path, context), options);

            if (!MutatorCache.Write(property, row, replacement))
            {
                throw new InvalidOperationException(
                    $"The summary column '{column.Name}' has no setter, so the transformed value " +
                    "cannot replace the real one.");
            }

            applied = true;
        }

        if (applied)
        {
            trace.Add(new PolicyDecision(
                column.Path, PolicyFeature.Aggregate, column.Chain.Action,
                $"summary column '{column.Name}'"));
        }
    }

    /// <summary>
    /// Refuses a result in which two groups now share a key.
    /// </summary>
    /// <remarks>
    /// Rounding two salaries into one band, or masking two identifiers into one run of stars, leaves
    /// rows that look like duplicates and whose aggregates cannot be added together without
    /// inventing a figure the database never computed.
    /// </remarks>
    private static void RefuseCollisions(
        List<dynamic> rows, List<Column> keys, DwPolicyContext context, DwPolicyOptions options)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (object row in rows)
        {
            List<string> parts = new(keys.Count);

            foreach (Column key in keys)
            {
                PropertyInfo property = CacheReflection.FindProperty(row.GetType(), key.Name)!;

                parts.Add(MutatorCache.Read(property, row)?.ToString() ?? "\0");
            }

            string composite = string.Join('\u001f', parts);

            if (!seen.Add(composite))
            {
                bool hides = options.Tier == DwTier.Strict && !options.DryRun && !context.DryRun;

                // Under the strict tier the refusal names the clause rather than the grouping key:
                // the key's canonical path is the column behind whatever alias the caller wrote, and
                // the origin would say that its values are transformed. Both are answers about a
                // field the caller never named.
                throw new PolicyException(
                    PolicyErrorCode.AmbiguousGroupKey,
                    hides ? "*" : string.Join(", ", keys.Select(k => k.Path)),
                    PolicyFeature.Group,
                    options.Tier)
                {
                    AuditPath = string.Join(", ", keys.Select(k => k.Path)),
                    SourceOrigin = hides
                        ? null
                        : "two groups share a key once transformed, so their aggregates can no longer " +
                          "be told apart"
                };
            }
        }
    }

    /// <summary>One column of a summary row, and the chain that transforms it.</summary>
    private sealed record Column(string Name, string Path, ValueTransform Chain);

    /// <summary>An unnamed audited member read during outbound walking, paired with its owning entity type.</summary>
    internal readonly record struct JoinedUnnamedRead(Type EntityType, GraphWalker.UnnamedRead Read);

    /// <summary>
    /// Transforms the materialized dynamic rows of a joined filter query across the root entity
    /// and every joined entity whose fields were projected.
    /// </summary>
    internal static IReadOnlyList<JoinedUnnamedRead> RowsJoinedDynamic(
        List<dynamic>? rows,
        Type rootType,
        FilterSanitizer.SanitizedJoinPlan<Filter> plan,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace,
        bool attributes,
        IReadOnlyDictionary<string, ValueTransform>? rootPast = null)
    {
        if (rows is null || rows.Count == 0)
        {
            return Array.Empty<JoinedUnnamedRead>();
        }

        HashSet<string> skipAliases = new(
            plan.JoinedEntities.Select(j => j.Alias),
            StringComparer.OrdinalIgnoreCase);

        List<JoinedUnnamedRead>? allUnnamed = null;

        if (plan.RootProjectedPaths is null || plan.RootProjectedPaths.Count > 0)
        {
            IReadOnlyList<GraphWalker.UnnamedRead> rootReads = GraphWalker.Apply(
                rows,
                rootType,
                plan.RootPolicy,
                plan.RootProjectedPaths,
                context,
                options,
                trace,
                attributes,
                rootPast,
                skipAliases);

            if (rootReads.Count > 0)
            {
                allUnnamed ??= new List<JoinedUnnamedRead>(rootReads.Count);

                foreach (GraphWalker.UnnamedRead r in rootReads)
                {
                    allUnnamed.Add(new JoinedUnnamedRead(rootType, r));
                }
            }
        }

        foreach (FilterSanitizer.SanitizedJoinedEntity joined in plan.JoinedEntities)
        {
            if (joined.ProjectedSubPaths is { Count: 0 })
            {
                continue;
            }

            List<object>? children = null;
            Type? cachedRowType = null;
            PropertyInfo? cachedAliasProp = null;

            foreach (object? row in rows)
            {
                if (row is null)
                {
                    continue;
                }

                Type rowType = row.GetType();

                if (!ReferenceEquals(rowType, cachedRowType))
                {
                    cachedRowType = rowType;
                    cachedAliasProp = CacheReflection.FindProperty(rowType, joined.Alias);
                }

                if (cachedAliasProp is null)
                {
                    continue;
                }

                object? child = MutatorCache.Read(cachedAliasProp, row);

                if (child is not null)
                {
                    (children ??= new List<object>(rows.Count)).Add(child);
                }
            }

            if (children is null || children.Count == 0)
            {
                continue;
            }

            IReadOnlyList<GraphWalker.UnnamedRead> joinedReads = GraphWalker.Apply(
                children,
                joined.TargetType,
                joined.TypePolicy,
                joined.ProjectedSubPaths,
                context,
                options,
                trace,
                attributes,
                joined.PastTransforms);

            if (joinedReads.Count > 0)
            {
                allUnnamed ??= new List<JoinedUnnamedRead>(joinedReads.Count);

                foreach (GraphWalker.UnnamedRead r in joinedReads)
                {
                    allUnnamed.Add(new JoinedUnnamedRead(joined.TargetType, r));
                }
            }
        }

        return allUnnamed ?? (IReadOnlyList<JoinedUnnamedRead>)Array.Empty<JoinedUnnamedRead>();
    }

    /// <summary>
    /// Rewrites aliased root and nested joined columns on materialized dynamic rows into <see cref="ExpandoObject"/>s.
    /// </summary>
    internal static void RenameJoinedDynamic(
        List<dynamic>? rows,
        FilterSanitizer.SanitizedJoinPlan<Filter> plan,
        PolicyTrace trace)
    {
        if (rows is null || rows.Count == 0)
        {
            return;
        }

        Dictionary<string, string> rootByColumn = BuildAliasMap(plan.RootPolicy);
        Dictionary<string, (FilterSanitizer.SanitizedJoinedEntity Entity, Dictionary<string, string> ByColumn, List<string> Renamed)>? joinedMaps = null;

        foreach (FilterSanitizer.SanitizedJoinedEntity joined in plan.JoinedEntities)
        {
            if (joined.ProjectedSubPaths is { Count: 0 } || joined.TypePolicy.Aliases.Count == 0)
            {
                continue;
            }

            Dictionary<string, string> map = BuildAliasMap(joined.TypePolicy);

            if (map.Count > 0)
            {
                joinedMaps ??= new(StringComparer.OrdinalIgnoreCase);
                joinedMaps[joined.Alias] = (joined, map, new List<string>());
            }
        }

        if (rootByColumn.Count == 0 && joinedMaps is null)
        {
            return;
        }

        HashSet<string> joinAliases = new(
            plan.JoinedEntities.Select(j => j.Alias),
            StringComparer.OrdinalIgnoreCase);

        List<string> rootRenamed = new();

        for (int i = 0; i < rows.Count; i++)
        {
            object? row = rows[i];

            if (row is null)
            {
                continue;
            }

            Dictionary<string, PropertyInfo> properties = CacheReflection.GetTypeProperties(row.GetType());
            Dictionary<string, ExpandoObject>? rebuiltChildren = null;
            bool rebuildOuter = false;

            foreach (KeyValuePair<string, PropertyInfo> prop in properties)
            {
                if (prop.Value.GetIndexParameters().Length != 0)
                {
                    continue;
                }

                if (joinAliases.Contains(prop.Key))
                {
                    if (joinedMaps is not null
                        && joinedMaps.TryGetValue(prop.Key, out var jEntry))
                    {
                        object? childObj = MutatorCache.Read(prop.Value, row);

                        if (childObj is not null)
                        {
                            ExpandoObject? childRebuilt = Rebuild(childObj, jEntry.ByColumn, jEntry.Renamed, Array.Empty<string>());

                            if (childRebuilt is not null)
                            {
                                (rebuiltChildren ??= new(StringComparer.OrdinalIgnoreCase))[prop.Key] = childRebuilt;
                                rebuildOuter = true;
                            }
                        }
                    }
                }
                else if (rootByColumn.ContainsKey(prop.Key))
                {
                    rebuildOuter = true;
                }
            }

            if (!rebuildOuter)
            {
                continue;
            }

            ExpandoObject outerRebuilt = new();
            IDictionary<string, object?> outerColumns = outerRebuilt!;

            foreach (KeyValuePair<string, PropertyInfo> prop in properties)
            {
                if (prop.Value.GetIndexParameters().Length != 0)
                {
                    continue;
                }

                if (joinAliases.Contains(prop.Key))
                {
                    outerColumns[prop.Key] = rebuiltChildren is not null
                        && rebuiltChildren.TryGetValue(prop.Key, out ExpandoObject? rc)
                            ? rc
                            : MutatorCache.Read(prop.Value, row);
                    continue;
                }

                string name = rootByColumn.TryGetValue(prop.Key, out string? alias)
                              && (string.Equals(alias, prop.Key, StringComparison.OrdinalIgnoreCase)
                                  || !properties.ContainsKey(alias))
                    ? alias
                    : prop.Key;

                if (!ReferenceEquals(name, prop.Key) && !rootRenamed.Contains(prop.Key))
                {
                    rootRenamed.Add(prop.Key);
                }

                outerColumns[name] = MutatorCache.Read(prop.Value, row);
            }

            rows[i] = outerRebuilt;
        }

        foreach (string column in rootRenamed)
        {
            trace.Add(new PolicyDecision(
                column, PolicyFeature.Select, PolicyAction.Allowed,
                $"emitted as '{rootByColumn[column]}'"));
        }

        if (joinedMaps is not null)
        {
            foreach (var (_, jVal) in joinedMaps)
            {
                foreach (string column in jVal.Renamed)
                {
                    trace.Add(new PolicyDecision(
                        $"{jVal.Entity.Alias}.{column}",
                        PolicyFeature.Select,
                        PolicyAction.Allowed,
                        $"emitted as '{jVal.Entity.Alias}.{jVal.ByColumn[column]}'"));
                }
            }
        }
    }

    /// <summary>
    /// Transforms grouping keys and aggregates across the root entity and all joined entities of a summary,
    /// then refuses any result whose full composite grouping keys collide after transformation.
    /// </summary>
    internal static void SummaryJoined(
        SummaryResult result,
        Summary summary,
        Type rootType,
        FilterSanitizer.SanitizedJoinPlan<Summary> plan,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyTrace trace)
    {
        if (result.Data.Count == 0)
        {
            return;
        }

        bool anyTransforms = plan.RootPolicy.Transforms.Count > 0;

        if (!anyTransforms)
        {
            for (int i = 0; i < plan.JoinedEntities.Count; i++)
            {
                if (plan.JoinedEntities[i].TypePolicy.Transforms.Count > 0)
                {
                    anyTransforms = true;
                    break;
                }
            }
        }

        if (!anyTransforms)
        {
            return;
        }

        List<Column> transformedKeys = new();
        List<string> allKeyColumns = new();

        if (summary.GroupBy?.Fields is not null)
        {
            foreach (string field in summary.GroupBy.Fields)
            {
                string colName = field.Replace(".", string.Empty);
                allKeyColumns.Add(colName);

                (Type ownerType, TypePolicy ownerPolicy, string relPath, string displayPath) =
                    ResolveJoinedSummaryOwner(field, rootType, plan);

                if (ownerPolicy.Transforms.TryGetValue(
                        Resolution.AttributePolicyProvider.PolicyPath(ownerType, relPath),
                        out ValueTransform? chain))
                {
                    transformedKeys.Add(new Column(colName, displayPath, chain));
                }
            }
        }

        List<Column> transformedAggregates = new();

        if (summary.GroupBy?.AggregateBy is not null)
        {
            foreach (AggregateBy aggregate in summary.GroupBy.AggregateBy)
            {
                if (string.IsNullOrWhiteSpace(aggregate.Field) || string.IsNullOrWhiteSpace(aggregate.Alias))
                {
                    continue;
                }

                (Type ownerType, TypePolicy ownerPolicy, string relPath, string displayPath) =
                    ResolveJoinedSummaryOwner(aggregate.Field!, rootType, plan);

                if (ownerPolicy.Transforms.TryGetValue(
                        Resolution.AttributePolicyProvider.PolicyPath(ownerType, relPath),
                        out ValueTransform? chain))
                {
                    transformedAggregates.Add(new Column(aggregate.Alias!, displayPath, chain));
                }
            }
        }

        if (transformedKeys.Count == 0 && transformedAggregates.Count == 0)
        {
            return;
        }

        foreach (Column column in transformedKeys.Concat(transformedAggregates))
        {
            Apply(result.Data, column, context, options, trace);
        }

        if (transformedKeys.Count > 0)
        {
            RefuseJoinedCollisions(result.Data, allKeyColumns, transformedKeys, context, options);
        }
    }

    /// <summary>
    /// Rewrites aliased grouping-key columns across root and joined entities in a summary result,
    /// and drops the columns the group floor added.
    /// </summary>
    internal static void RenameJoinedSummary(
        List<dynamic>? rows,
        FilterSanitizer.SanitizedJoinPlan<Summary> plan,
        PolicyTrace trace,
        IReadOnlyCollection<string> drop)
    {
        if (rows is null || rows.Count == 0)
        {
            return;
        }

        Dictionary<string, string> byColumn = BuildAliasMap(plan.RootPolicy);

        foreach (FilterSanitizer.SanitizedJoinedEntity joined in plan.JoinedEntities)
        {
            foreach (KeyValuePair<string, IReadOnlyList<string>> entry in joined.TypePolicy.Aliases)
            {
                if (entry.Value.Count != 1)
                {
                    continue;
                }

                string emittedCol = joined.Alias + entry.Value[0].Replace(".", string.Empty);
                string publicCol = joined.Alias + entry.Key.Replace(".", string.Empty);
                byColumn[emittedCol] = publicCol;
            }
        }

        if (byColumn.Count == 0 && drop.Count == 0)
        {
            return;
        }

        List<string> renamed = new();

        for (int i = 0; i < rows.Count; i++)
        {
            object? row = rows[i];

            if (row is null)
            {
                continue;
            }

            ExpandoObject? rebuilt = Rebuild(row, byColumn, renamed, drop);

            if (rebuilt is not null)
            {
                rows[i] = rebuilt;
            }
        }

        foreach (string column in renamed)
        {
            trace.Add(new PolicyDecision(
                column, PolicyFeature.Select, PolicyAction.Allowed,
                $"emitted as '{byColumn[column]}'"));
        }
    }

    private static Dictionary<string, string> BuildAliasMap(TypePolicy policy)
    {
        Dictionary<string, string> byColumn = new(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, IReadOnlyList<string>> entry in policy.Aliases)
        {
            if (entry.Value.Count != 1)
            {
                continue;
            }

            byColumn[entry.Value[0].Replace(".", string.Empty)] = entry.Key;
        }

        return byColumn;
    }

    private static (Type OwnerType, TypePolicy OwnerPolicy, string RelativePath, string DisplayPath)
        ResolveJoinedSummaryOwner(
            string field,
            Type rootType,
            FilterSanitizer.SanitizedJoinPlan<Summary> plan)
    {
        int dot = field.IndexOf('.');

        if (dot > 0)
        {
            string prefix = field[..dot];

            for (int i = 0; i < plan.JoinedEntities.Count; i++)
            {
                FilterSanitizer.SanitizedJoinedEntity joined = plan.JoinedEntities[i];

                if (string.Equals(joined.Alias, prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string rel = field[(dot + 1)..];
                    return (joined.TargetType, joined.TypePolicy, rel, $"{joined.Alias}.{rel}");
                }
            }
        }

        return (rootType, plan.RootPolicy, field, field);
    }

    private static void RefuseJoinedCollisions(
        List<dynamic> rows,
        List<string> allKeyColumnNames,
        List<Column> transformedKeys,
        DwPolicyContext context,
        DwPolicyOptions options)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (object row in rows)
        {
            List<string> parts = new(allKeyColumnNames.Count);

            foreach (string colName in allKeyColumnNames)
            {
                PropertyInfo property = CacheReflection.FindProperty(row.GetType(), colName)!;
                parts.Add(MutatorCache.Read(property, row)?.ToString() ?? "\0");
            }

            string composite = string.Join('\u001f', parts);

            if (!seen.Add(composite))
            {
                bool hides = options.Tier == DwTier.Strict && !options.DryRun && !context.DryRun;
                string reportedPaths = string.Join(", ", transformedKeys.Select(k => k.Path));

                throw new PolicyException(
                    PolicyErrorCode.AmbiguousGroupKey,
                    hides ? "*" : reportedPaths,
                    PolicyFeature.Group,
                    options.Tier)
                {
                    AuditPath = reportedPaths,
                    SourceOrigin = hides
                        ? null
                        : "two groups share a key once transformed, so their aggregates can no longer " +
                          "be told apart"
                };
            }
        }
    }
}
