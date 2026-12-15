using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Enums;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// How often each source of a joined request can appear in its rows.
/// </summary>
/// <remarks>
/// A join is safe to run over any two tables when its key tells the rows of one side apart: the result then
/// holds no more rows than the larger side. When the key repeats on both sides the rows multiply, and a
/// column with two values joins a table to half of itself. Which side counts as told apart is read over the
/// rows joined so far, not over the table: staff joined to their department and then back to the staff of that
/// department names a primary key and still pairs everyone with everyone.
/// </remarks>
internal sealed class JoinCardinality
{
    private readonly HashSet<string> _once;
    private readonly HashSet<int> _fansOut;

    private JoinCardinality(bool rootOnce, HashSet<string> once, HashSet<int> fansOut, int? manyToMany)
    {
        RootOnce = rootOnce;
        _once = once;
        _fansOut = fansOut;
        ManyToMany = manyToMany;
    }

    /// <summary>True when no root row appears in more than one joined row.</summary>
    internal bool RootOnce { get; }

    /// <summary>The position of the first join whose key repeats on both sides, or null when none does.</summary>
    internal int? ManyToMany { get; }

    /// <summary>True when the join at this position can match several of its source's rows to one joined row.</summary>
    internal bool FansOut(int index) => _fansOut.Contains(index);

    /// <summary>True when no row of the source joined under this alias appears in more than one joined row.</summary>
    internal bool Once(string alias) => _once.Contains(alias);

    /// <summary>
    /// Reads the joins in the order they run.
    /// </summary>
    /// <param name="root">The root query, or null when there is none, as in a simulation.</param>
    /// <param name="joins">The joins in order, each with the source it runs against, or null when there is none.</param>
    /// <returns>
    /// What each source can do. Without sources nothing is known: no join is reported as multiplying rows,
    /// and no source as appearing once.
    /// </returns>
    internal static JoinCardinality Read(IQueryable? root, IReadOnlyList<(JoinBy Join, IQueryable? Source)> joins)
    {
        HashSet<string> once = new(StringComparer.OrdinalIgnoreCase);
        HashSet<int> fansOut = new();

        if (root is null || joins.Any(join => join.Source is null))
        {
            fansOut.UnionWith(Enumerable.Range(0, joins.Count));

            return new JoinCardinality(rootOnce: false, once, fansOut, manyToMany: null);
        }

        Dictionary<string, IQueryable> sources = new(StringComparer.OrdinalIgnoreCase);
        bool rootOnce = true;
        int? manyToMany = null;

        for (int i = 0; i < joins.Count; i++)
        {
            (JoinBy join, IQueryable? source) = joins[i];

            bool right = RowKey.IsUnique(source!, join.On.Select(condition => condition.RightField!).ToList());
            bool left = LeftOnce(root, rootOnce, sources, once, join);

            if (!right)
            {
                fansOut.Add(i);

                // One joined row now becomes several, so nothing joined so far is told apart any more.
                rootOnce = false;
                once.Clear();

                if (!left)
                {
                    manyToMany ??= i;
                }
            }

            sources[join.Alias!] = source!;

            if (left)
            {
                once.Add(join.Alias!);
            }
        }

        return new JoinCardinality(rootOnce, once, fansOut, manyToMany);
    }

    /// <summary>True when the join's left fields tell the rows joined so far apart.</summary>
    private static bool LeftOnce(
        IQueryable root,
        bool rootOnce,
        Dictionary<string, IQueryable> sources,
        HashSet<string> once,
        JoinBy join)
    {
        Dictionary<string, List<string>> byOwner = new(StringComparer.OrdinalIgnoreCase);

        foreach (JoinCondition condition in join.On)
        {
            string field = condition.LeftField!;
            int dot = field.IndexOf('.');
            string owner = dot > 0 && sources.ContainsKey(field[..dot]) ? field[..dot] : string.Empty;

            if (!byOwner.TryGetValue(owner, out List<string>? members))
            {
                byOwner[owner] = members = new List<string>();
            }

            members.Add(owner.Length == 0 ? field : field[(dot + 1)..]);
        }

        return byOwner.Any(owned => owned.Key.Length == 0
            ? rootOnce && RowKey.IsUnique(root, owned.Value)
            : once.Contains(owned.Key) && RowKey.IsUnique(sources[owned.Key], owned.Value));
    }
}
