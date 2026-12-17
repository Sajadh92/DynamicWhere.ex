using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Exceptions;

namespace DynamicWhere.ex.Source;

/// <summary>
/// The clauses of a joined query, recorded rather than applied, and the one request they make when the chain ends.
/// </summary>
/// <remarks>
/// After a join a row is an internal carrier, so no clause can be applied to an <see cref="IQueryable{T}"/> that
/// still knows the aliases. Recording them and running the request they add up to, through the code that runs a
/// <see cref="Filter"/> or a <see cref="Summary"/> carrying joins, gives a chain the meaning and the SQL of that
/// request, with or without a policy, and lets a policy judge the whole of it once.
/// <para>
/// Immutable. Every method returns a new request, everything it records is a copy taken when it is called, and
/// every request it hands out is a fresh copy. So the caller's objects are never modified, an edit made to them
/// later changes nothing, and one chain can end more than once.
/// </para>
/// </remarks>
internal sealed class JoinedRequest
{
    private readonly List<JoinBy> _joins;

    // The source of each target, as the join that named it first found it. Keyed ignoring case, as a target is
    // looked up in a request's sources dictionary.
    private readonly Dictionary<string, IQueryable> _sources;

    // The targets a join named and its dictionary did not hold. Nothing stands in for them, so the request is
    // refused for them when it runs, as one carrying such a join is.
    private readonly HashSet<string> _missing;

    private readonly ConditionGroup? _where;

    private readonly List<OrderBy>? _orders;

    private readonly PageBy? _page;

    private JoinedRequest(
        List<JoinBy> joins,
        Dictionary<string, IQueryable> sources,
        HashSet<string> missing,
        ConditionGroup? where,
        List<OrderBy>? orders,
        PageBy? page)
    {
        _joins = joins;
        _sources = sources;
        _missing = missing;
        _where = where;
        _orders = orders;
        _page = page;
    }

    /// <summary>The source of each target the joins name and their dictionaries held.</summary>
    /// <remarks>Read by the code that runs the request; never written to after it is built.</remarks>
    internal IReadOnlyDictionary<string, IQueryable> Sources => _sources;

    /// <summary>
    /// Starts a request from the joins of the first <c>Join</c> call.
    /// </summary>
    /// <param name="joins">The caller's joins, kept as written.</param>
    /// <param name="joinSources">The host's sources, read for these joins' targets alone.</param>
    /// <exception cref="LogicException">
    /// Thrown when the list holds a null entry or a join of no known type, or when two of its joins name one target
    /// and the dictionary holds a different query under each spelling.
    /// </exception>
    internal static JoinedRequest Of(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        RequestShape.Refuse(joins);

        Dictionary<string, IQueryable> sources = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> missing = new(StringComparer.OrdinalIgnoreCase);
        List<JoinBy> owned = joins.ConvertAll(join => join.Clone());

        Take(owned, joinSources, sources, missing);

        return new JoinedRequest(owned, sources, missing, where: null, orders: null, page: null);
    }

    /// <summary>
    /// Adds the joins of a later <c>Join</c> call after the ones already recorded.
    /// </summary>
    /// <param name="joins">The caller's joins.</param>
    /// <param name="joinSources">The host's sources, read for these joins' targets alone.</param>
    /// <remarks>
    /// A later call follows the earlier ones whatever its <see cref="JoinBy.Sort"/> values say, as a later clause
    /// follows an earlier one. The joins are renumbered by dense rank: the earlier ones keep their order, the new ones
    /// come after them, and two joins of one call sharing a value still share it, so the request refuses them as it
    /// always did.
    /// </remarks>
    /// <exception cref="LogicException">
    /// Thrown after a page, when the list holds a null entry or a join of no known type, or when a target names a
    /// different query than another join of the chain took for it.
    /// </exception>
    internal JoinedRequest Join(List<JoinBy> joins, IReadOnlyDictionary<string, IQueryable> joinSources)
    {
        RefusePaged();
        RequestShape.Refuse(joins);

        Dictionary<string, IQueryable> sources = new(_sources, StringComparer.OrdinalIgnoreCase);
        HashSet<string> missing = new(_missing, StringComparer.OrdinalIgnoreCase);
        List<JoinBy> added = joins.ConvertAll(join => join.Clone());

        Take(added, joinSources, sources, missing);

        List<JoinBy> all = new(_joins.Count + added.Count);
        int ranked = Rank(_joins, all, offset: 0);

        Rank(added, all, ranked);

        return new JoinedRequest(all, sources, missing, _where, _orders, _page);
    }

    /// <summary>Adds a condition group, combined with what is recorded by AND.</summary>
    /// <param name="group">The caller's group.</param>
    /// <exception cref="LogicException">Thrown after a page, or when the group holds a null entry.</exception>
    internal JoinedRequest Where(ConditionGroup group)
    {
        RefusePaged();
        RequestShape.Refuse(group);

        return new JoinedRequest(_joins, _sources, _missing, Combine(_where, group.Clone()), _orders, _page);
    }

    /// <summary>Replaces the recorded orders, as a later <c>Order</c> does on a plain query.</summary>
    /// <param name="orders">The caller's orders. An empty list changes nothing.</param>
    /// <exception cref="LogicException">Thrown after a page, or when the list holds a null entry.</exception>
    internal JoinedRequest Order(List<OrderBy> orders)
    {
        RefusePaged();
        RequestShape.Refuse(orders);

        if (orders.Count == 0)
        {
            return this;
        }

        return new JoinedRequest(_joins, _sources, _missing, _where, orders.ConvertAll(order => order.Clone()), _page);
    }

    /// <summary>Records the page, after which the chain takes no other clause.</summary>
    /// <param name="page">The caller's page.</param>
    /// <exception cref="LogicException">Thrown after a page.</exception>
    internal JoinedRequest Page(PageBy page)
    {
        RefusePaged();

        return new JoinedRequest(_joins, _sources, _missing, _where, _orders, page.Clone());
    }

    /// <summary>A fresh copy of the recorded joins, for a scope to validate and write back into.</summary>
    internal List<JoinBy> CopyJoins() => _joins.ConvertAll(join => join.Clone());

    /// <summary>
    /// The request a chain ending with <paramref name="filter"/> makes.
    /// </summary>
    /// <param name="filter">The filter that ends the chain. Never modified.</param>
    /// <returns>
    /// A new filter: the recorded joins; the recorded conditions AND the filter's; the filter's orders when it has
    /// any and the recorded ones otherwise; the filter's page, else the recorded one; the filter's projection.
    /// </returns>
    /// <exception cref="LogicException">
    /// Thrown when the filter carries joins, holds a null entry, or brings a condition, an order or a page to a chain
    /// that took its page already.
    /// </exception>
    internal Filter ToFilter(Filter filter)
    {
        RefuseJoins(filter.Joins);
        RequestShape.Refuse(filter);

        // A projection reads the page, as one composed after Page on a plain query does. Anything else would
        // run before it.
        if (_page is not null
            && (HoldsCondition(filter.ConditionGroup) || filter.Orders is { Count: > 0 } || filter.Page is not null))
        {
            throw new LogicException(ErrorCode.JoinedQueryAlreadyPaged);
        }

        return new Filter
        {
            Joins = CopyJoins(),
            ConditionGroup = Combine(_where?.Clone(), filter.ConditionGroup?.Clone()),
            Selects = filter.Selects is null ? null : new List<string>(filter.Selects),
            Orders = filter.Orders is { Count: > 0 }
                ? filter.Orders.ConvertAll(order => order.Clone())
                : _orders?.ConvertAll(order => order.Clone()),
            Page = (filter.Page ?? _page)?.Clone()
        };
    }

    /// <summary>
    /// The request a chain ending with <paramref name="summary"/> makes.
    /// </summary>
    /// <param name="summary">The summary that ends the chain. Never modified.</param>
    /// <returns>
    /// A new summary: the recorded joins, the recorded conditions AND the summary's, and the rest of the summary as
    /// given.
    /// </returns>
    /// <remarks>
    /// The recorded orders are left out. They order rows and say nothing about groups, and SQL drops an order
    /// written before a grouping in the same way.
    /// </remarks>
    /// <exception cref="LogicException">
    /// Thrown after a page, or when the summary carries joins, names no grouping or holds a null entry.
    /// </exception>
    internal Summary ToSummary(Summary summary)
    {
        RefusePaged();
        RefuseJoins(summary.Joins);
        RequestShape.Refuse(summary);

        return new Summary
        {
            Joins = CopyJoins(),
            ConditionGroup = Combine(_where?.Clone(), summary.ConditionGroup?.Clone()),
            GroupBy = summary.GroupBy?.Clone(),
            Having = summary.Having?.Clone(),
            Orders = summary.Orders?.ConvertAll(order => order.Clone()),
            Page = summary.Page?.Clone()
        };
    }

    // ------------------------------------------------------------------ helpers

    private void RefusePaged()
    {
        if (_page is not null)
        {
            throw new LogicException(ErrorCode.JoinedQueryAlreadyPaged);
        }
    }

    private static void RefuseJoins(List<JoinBy>? joins)
    {
        if (joins is { Count: > 0 })
        {
            throw new LogicException(ErrorCode.JoinsBelongInJoin);
        }
    }

    /// <summary>
    /// Resolves each join's own target in the host's dictionary, and keeps the query it finds.
    /// </summary>
    /// <remarks>
    /// Only the target is looked up, as a request carrying the join looks it up, so a dictionary holding many sources
    /// is neither copied nor enumerated when the exact name is there. A target that is blank is left to the request,
    /// which refuses it.
    /// </remarks>
    private static void Take(
        List<JoinBy> joins,
        IReadOnlyDictionary<string, IQueryable> joinSources,
        Dictionary<string, IQueryable> sources,
        HashSet<string> missing)
    {
        foreach (JoinBy join in joins)
        {
            string target = join.Target?.Trim() ?? string.Empty;

            if (target.Length == 0)
            {
                continue;
            }

            IQueryable? source = JoinScope.ResolveQueryableSource(joinSources, target);

            if (source is null)
            {
                // Once a join of the chain found it, it reads what that one found.
                if (!sources.ContainsKey(target))
                {
                    missing.Add(target);
                }

                continue;
            }

            // A target the chain could not find stays unfound, so the join that named it first is refused when
            // the request runs, whatever a later call hands over.
            if (missing.Contains(target))
            {
                continue;
            }

            if (sources.TryGetValue(target, out IQueryable? taken))
            {
                if (!ReferenceEquals(taken, source))
                {
                    throw new LogicException(ErrorCode.JoinSourceMustBeOneQuery(target));
                }

                continue;
            }

            sources[target] = source;
        }
    }

    /// <summary>
    /// Copies <paramref name="joins"/> into <paramref name="into"/> with each <see cref="JoinBy.Sort"/> replaced by its
    /// dense rank after <paramref name="offset"/>.
    /// </summary>
    /// <returns>The last rank given, which the next call starts after.</returns>
    /// <remarks>
    /// Ranks rather than the values themselves, so no sort a caller writes, <see cref="int.MaxValue"/> included, can
    /// overflow what follows it.
    /// </remarks>
    private static int Rank(List<JoinBy> joins, List<JoinBy> into, int offset)
    {
        Dictionary<int, int> ranks = DenseRanks(joins.Select(join => join.Sort), offset);

        foreach (JoinBy join in joins)
        {
            JoinBy copy = join.Clone();

            copy.Sort = ranks[join.Sort];
            into.Add(copy);
        }

        return offset + ranks.Count;
    }

    private static Dictionary<int, int> DenseRanks(IEnumerable<int> sorts, int offset)
    {
        Dictionary<int, int> ranks = new();

        foreach (int sort in sorts.Distinct().OrderBy(sort => sort))
        {
            ranks[sort] = offset + ranks.Count + 1;
        }

        return ranks;
    }

    /// <summary>
    /// Combines two condition groups by AND, either of which may be absent.
    /// </summary>
    /// <remarks>
    /// One group, or one beside a group holding nothing, stays exactly as written. Two are combined into one AND group
    /// rather than nested under one, because <c>DwCaps.MaxConditionDepth</c> counts nesting, and a chain of plain
    /// conditions must not grow deeper with every <c>Where</c>.
    /// </remarks>
    private static ConditionGroup? Combine(ConditionGroup? first, ConditionGroup? second)
    {
        if (first is null || IsEmpty(first))
        {
            return second ?? first;
        }

        if (second is null || IsEmpty(second))
        {
            return first;
        }

        ConditionGroup both = new() { Connector = Connector.And };

        Add(both, first);
        Add(both, second);

        return both;
    }

    /// <summary>
    /// Adds a group to an AND group: its conditions and sub-groups where that means the same, the group whole
    /// otherwise.
    /// </summary>
    /// <remarks>
    /// An AND group means the same spread into another AND group, and so does an OR group holding one item. Each
    /// moved list is renumbered by dense rank after what the target holds, so two entries sharing a sort still share
    /// one, and the request refuses them as it would have refused the group.
    /// </remarks>
    private static void Add(ConditionGroup into, ConditionGroup group)
    {
        List<Condition> conditions = group.Conditions ?? new List<Condition>();
        List<ConditionGroup> subGroups = group.SubConditionGroups ?? new List<ConditionGroup>();

        bool spreads = group.Connector == Connector.And
            || (group.Connector == Connector.Or && conditions.Count + subGroups.Count == 1);

        if (!spreads)
        {
            ConditionGroup whole = group.Clone();

            whole.Sort = LastSort(into.SubConditionGroups.Select(sub => sub.Sort)) + 1;
            into.SubConditionGroups.Add(whole);

            return;
        }

        Dictionary<int, int> conditionRanks = DenseRanks(
            conditions.Select(condition => condition.Sort), LastSort(into.Conditions.Select(condition => condition.Sort)));

        foreach (Condition condition in conditions)
        {
            Condition copy = condition.Clone();

            copy.Sort = conditionRanks[condition.Sort];
            into.Conditions.Add(copy);
        }

        Dictionary<int, int> subGroupRanks = DenseRanks(
            subGroups.Select(sub => sub.Sort), LastSort(into.SubConditionGroups.Select(sub => sub.Sort)));

        foreach (ConditionGroup sub in subGroups)
        {
            ConditionGroup copy = sub.Clone();

            copy.Sort = subGroupRanks[sub.Sort];
            into.SubConditionGroups.Add(copy);
        }
    }

    // Every sort in a combined group is a rank this class gave, so the largest is the count of ranks given.
    private static int LastSort(IEnumerable<int> sorts) => sorts.DefaultIfEmpty(0).Max();

    private static bool IsEmpty(ConditionGroup group) =>
        (group.Conditions?.Count ?? 0) == 0 && (group.SubConditionGroups?.Count ?? 0) == 0;

    private static bool HoldsCondition(ConditionGroup? group) =>
        group is not null
        && ((group.Conditions?.Count ?? 0) > 0
            || (group.SubConditionGroups?.Exists(HoldsCondition) ?? false));
}
