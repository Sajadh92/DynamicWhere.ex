using System.Collections.Concurrent;
using System.Dynamic;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Classes.Result;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Source;

namespace DynamicWhere.ex.Source;

/// <summary>
/// Keeps the names a caller makes up for result columns from each taking memory for good.
/// </summary>
/// <remarks>
/// The expression parser emits a type for every set of column names it meets, and an emitted type is never
/// unloaded. The names of an entity's members are few. The alias of an aggregate or of a join is whatever the
/// caller writes, so a client that makes a new one for every request, by intent or by putting an id in it,
/// grows the process by some twenty-five kilobytes each time, and emitting gets slower as the types add up.
/// <para>
/// The first <see cref="Limit"/> sets of names a process meets are used as they are, which is every set an
/// ordinary application has. A request with a new set after that runs under stand-in names, the same ones for
/// every such request, and its rows are handed back under the names it asked for, as <see cref="NamedRow"/>.
/// </para>
/// <para>
/// Only a method that reads the rows can do this. A composable one hands back a query whose element type has
/// the columns, so there is nothing to stand in for them.
/// </para>
/// </remarks>
internal sealed class CallerNames
{
    private const string Prefix = "__dw";

    /// <summary>A set of names longer than this is not worth remembering.</summary>
    private const int LongestRemembered = 2_000;

    private static readonly ConcurrentDictionary<string, bool> Known = new(StringComparer.Ordinal);
    private static int _known;

    /// <summary>How many sets of names are used as they are. Set only by tests.</summary>
    internal static int Limit { get; set; } = 1_000;

    /// <summary>The stand-in of each join alias, and of each aggregate's.</summary>
    private readonly Dictionary<string, string> _joins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _aggregates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the caller called each stand-in.</summary>
    private readonly List<(string StandIn, string Name)> _names = new();

    private CallerNames(IEnumerable<string> joins, IEnumerable<string> aggregates)
    {
        Take(joins, _joins, 'J');
        Take(aggregates, _aggregates, 'N');

        // Closed by an underscore, so that none begins another and any can be found inside a longer name.
        void Take(IEnumerable<string> names, Dictionary<string, string> into, char kind)
        {
            foreach (string name in names)
            {
                string standIn = $"{Prefix}{kind}{into.Count}_";

                into.Add(name, standIn);
                _names.Add((standIn, name));
            }
        }
    }

    /// <summary>The names to stand in for in a summary, or null when it runs as written.</summary>
    /// <remarks>
    /// A summary whose columns could not be told apart runs as written, so that it is refused for the names the
    /// caller gave: under stand-ins they would differ.
    /// </remarks>
    /// <param name="summary">The summary.</param>
    /// <param name="policies">
    /// The policies of the types it reads, when it is guarded. An alias that is also a name they give a column,
    /// or the column they rename, is kept: those are few, and the renaming looks for them.
    /// </param>
    internal static CallerNames? For(Summary summary, params TypePolicy[] policies)
    {
        HashSet<string> kept = new(
            policies.SelectMany(policy => policy.Aliases)
                .SelectMany(renamed => renamed.Value.Append(renamed.Key))
                .Select(name => name.Replace(".", string.Empty)),
            StringComparer.OrdinalIgnoreCase);

        List<AggregateBy> aggregates = Aggregates(summary)
            .Where(aggregate => !IsOurs(aggregate) && !(aggregate.Alias is { } alias && kept.Contains(alias)))
            .ToList();

        if (aggregates.Exists(aggregate => aggregate is StandInAggregate || !Validator.IsIdentifier(aggregate.Alias)))
        {
            return null;
        }

        List<string> columns = summary.GroupBy!.Fields
            .Select(field => field?.Replace(".", string.Empty) ?? string.Empty)
            .Concat(Aggregates(summary).Select(aggregate => aggregate.Alias ?? string.Empty))
            .ToList();

        return columns.Distinct(StringComparer.OrdinalIgnoreCase).Count() < columns.Count
            ? null
            : For(summary.Joins, aggregates.Select(aggregate => aggregate.Alias!));
    }

    /// <summary>The names to stand in for in a filter, or null when it runs as written.</summary>
    internal static CallerNames? For(Filter filter) => For(filter.Joins, Enumerable.Empty<string>());

    private static CallerNames? For(List<JoinBy>? joins, IEnumerable<string> aggregates)
    {
        if (joins is not null && joins.Exists(join => join is StandInJoin || !Validator.IsIdentifier(join.Alias)))
        {
            return null;
        }

        List<string> joined = (joins ?? new List<JoinBy>()).OrderBy(join => join.Sort).Select(join => join.Alias!).ToList();
        List<string> named = aggregates.ToList();

        return joined.Count + named.Count == 0 || Remembers($"{string.Join(',', joined)};{string.Join(',', named)}")
            ? null
            : new CallerNames(joined, named);
    }

    /// <summary>True when a set of names is one the process has used, or has room for.</summary>
    private static bool Remembers(string names)
    {
        if (Known.ContainsKey(names))
        {
            return true;
        }

        if (names.Length > LongestRemembered || Volatile.Read(ref _known) >= Limit)
        {
            return false;
        }

        if (Interlocked.Increment(ref _known) <= Limit && Known.TryAdd(names, true))
        {
            return true;
        }

        Interlocked.Decrement(ref _known);

        return Known.ContainsKey(names);
    }

    /// <summary>Forgets every set of names. Called only by tests.</summary>
    internal static void Forget()
    {
        Known.Clear();
        Interlocked.Exchange(ref _known, 0);
    }

    private static List<AggregateBy> Aggregates(Summary summary) =>
        summary.GroupBy?.AggregateBy ?? new List<AggregateBy>();

    /// <summary>A count the library adds for itself, under a name that never changes.</summary>
    private static bool IsOurs(AggregateBy aggregate) =>
        aggregate is GroupFloor.SizeColumn
        || string.Equals(aggregate.Alias, GroupFloor.SizeAlias, StringComparison.Ordinal);

    // ------------------------------------------------------------------ The request, under stand-ins

    /// <summary>The summary to run in place of the caller's.</summary>
    internal Summary Stand(Summary summary) => new()
    {
        Joins = Stand(summary.Joins),
        ConditionGroup = Stand(summary.ConditionGroup, Path),
        GroupBy = new GroupBy
        {
            Fields = summary.GroupBy!.Fields.ConvertAll(Path),
            AggregateBy = Aggregates(summary).ConvertAll(Stand)
        },
        Having = Stand(summary.Having, Aggregate),
        Orders = summary.Orders?.ConvertAll(order => Stand(order, field => Column(field, summary.GroupBy.Fields))),
        Page = summary.Page
    };

    /// <summary>The filter to run in place of the caller's.</summary>
    internal Filter Stand(Filter filter) => new()
    {
        Joins = Stand(filter.Joins),
        ConditionGroup = Stand(filter.ConditionGroup, Path),
        Selects = filter.Selects?.ConvertAll(Path),
        Orders = filter.Orders?.ConvertAll(order => Stand(order, Path)),
        Page = filter.Page
    };

    /// <summary>A guarded plan whose joined sources go by the stand-ins of their aliases.</summary>
    internal FilterSanitizer.SanitizedJoinPlan<TClause> Stand<TClause>(
        FilterSanitizer.SanitizedJoinPlan<TClause> plan, TClause clause) =>
        plan with
        {
            Clause = clause,
            JoinedEntities = plan.JoinedEntities.Select(joined => joined with { Alias = _joins[joined.Alias] }).ToList()
        };

    private List<JoinBy>? Stand(List<JoinBy>? joins) => joins?.ConvertAll(join => (JoinBy)new StandInJoin
    {
        Sort = join.Sort,
        Type = join.Type,
        Target = join.Target,
        Alias = _joins[join.Alias!],
        On = join.On.ConvertAll(on => new JoinCondition { LeftField = Path(on.LeftField!), RightField = on.RightField })
    });

    private AggregateBy Stand(AggregateBy aggregate) => aggregate is GroupFloor.SizeColumn size
        ? new GroupFloor.SizeColumn
        {
            Field = size.OfRoot || size.Field is null ? size.Field : Path(size.Field),
            Alias = size.Alias,
            Aggregator = size.Aggregator,
            OfRoot = size.OfRoot
        }
        : new StandInAggregate
        {
            Field = aggregate.Field is null ? null : Path(aggregate.Field),
            Alias = aggregate.Alias is null ? null : Aggregate(aggregate.Alias),
            Aggregator = aggregate.Aggregator
        };

    private static ConditionGroup? Stand(ConditionGroup? group, Func<string, string> field) => group is null
        ? null
        : new ConditionGroup
        {
            Sort = group.Sort,
            Connector = group.Connector,
            Conditions = (group.Conditions ?? new List<Condition>()).ConvertAll(condition =>
            {
                // What the policy wrote against the root begins with no alias, however it is spelled.
                if (condition is RootCondition)
                {
                    return condition;
                }

                Condition stood = condition.Clone();

                stood.Field = field(condition.Field!);

                return stood;
            }),
            SubConditionGroups = (group.SubConditionGroups ?? new List<ConditionGroup>())
                .ConvertAll(sub => Stand(sub, field)!)
        };

    private static OrderBy Stand(OrderBy order, Func<string, string> field)
    {
        OrderBy stood = order.Clone();

        stood.Field = field(order.Field!);

        return stood;
    }

    /// <summary>A path whose first segment is a join alias, or the path itself.</summary>
    private string Path(string path)
    {
        int dot = path.IndexOf('.');
        string first = (dot < 0 ? path : path[..dot]).Trim();

        return _joins.TryGetValue(first, out string? standIn) ? standIn + (dot < 0 ? string.Empty : path[dot..]) : path;
    }

    private string Aggregate(string alias) =>
        _aggregates.TryGetValue(alias.Trim(), out string? standIn) ? standIn : alias;

    /// <summary>A column of the result: an aggregate, or a grouping field with or without its dots.</summary>
    private string Column(string column, List<string> fields)
    {
        if (_aggregates.TryGetValue(column, out string? standIn))
        {
            return standIn;
        }

        string? emitted = fields.Find(field =>
            !string.Equals(field, column, StringComparison.OrdinalIgnoreCase)
            && string.Equals(field.Replace(".", string.Empty), column, StringComparison.OrdinalIgnoreCase));

        return emitted is null ? Path(column) : Path(emitted).Replace(".", string.Empty);
    }

    // ------------------------------------------------------------------ The answer, under the caller's names

    /// <summary>A text with every stand-in in it replaced by what the caller called it.</summary>
    private string Original(string text)
    {
        if (!text.Contains(Prefix, StringComparison.Ordinal))
        {
            return text;
        }

        foreach ((string standIn, string name) in _names)
        {
            text = text.Replace(standIn, name, StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>Puts the caller's names on the rows, in place.</summary>
    internal void Restore(List<dynamic>? rows)
    {
        for (int i = 0; i < (rows?.Count ?? 0); i++)
        {
            switch ((object?)rows![i])
            {
                case null:
                    break;

                // The policy layer already rebuilt this row under its public names.
                case ExpandoObject expando:
                    ExpandoObject renamed = new();

                    foreach ((string column, object? held) in expando)
                    {
                        ((IDictionary<string, object?>)renamed)[Original(column)] = held;
                    }

                    rows[i] = renamed;
                    break;

                case { } emitted:
                    rows[i] = new NamedRow(CacheReflection.GetTypeProperties(emitted.GetType()).Values
                        .Where(column => column.GetIndexParameters().Length == 0)
                        .Select(column => new NamedRow.Column(
                            Original(column.Name), column.PropertyType, column.GetValue(emitted)))
                        .ToList());
                    break;
            }
        }
    }

    /// <summary>Runs a request that reads rows, under stand-ins when its names are one set too many.</summary>
    /// <param name="names">The names to stand in for, or null to run the request as written.</param>
    /// <param name="trace">The trace the run records decisions on, or null without a policy.</param>
    /// <param name="run">Runs the request, under stand-ins when there are any.</param>
    /// <param name="rows">The rows of what it returned.</param>
    internal static TResult Run<TResult>(
        CallerNames? names, PolicyTrace? trace, Func<TResult> run, Func<TResult, List<dynamic>?> rows)
    {
        if (names is null)
        {
            return run();
        }

        int recorded = trace?.Count ?? 0;

        trace?.Respell(names.Path);

        try
        {
            TResult result = run();

            names.Restore(rows(result));

            return result;
        }
        catch (LogicException raised) when (names.Appear(raised))
        {
            throw names.Restore(raised);
        }
        finally
        {
            trace?.Rename(recorded, names.Original);
        }
    }

    /// <inheritdoc cref="Run{TResult}" />
    internal static async Task<TResult> RunAsync<TResult>(
        CallerNames? names, PolicyTrace? trace, Func<Task<TResult>> run, Func<TResult, List<dynamic>?> rows)
    {
        if (names is null)
        {
            return await run();
        }

        int recorded = trace?.Count ?? 0;

        trace?.Respell(names.Path);

        try
        {
            TResult result = await run();

            names.Restore(rows(result));

            return result;
        }
        catch (LogicException raised) when (names.Appear(raised))
        {
            throw names.Restore(raised);
        }
        finally
        {
            trace?.Rename(recorded, names.Original);
        }
    }

    private bool Appear(LogicException raised) =>
        raised.Message.Contains(Prefix, StringComparison.Ordinal)
        || raised.Subject?.Contains(Prefix, StringComparison.Ordinal) == true
        || (raised as PolicyException)?.SourceOrigin?.Contains(Prefix, StringComparison.Ordinal) == true;

    /// <summary>The refusal as it would have read under the caller's names.</summary>
    private LogicException Restore(LogicException raised) => raised is PolicyException refused
        ? new PolicyException(refused.ErrorCode, Original(refused.FieldPath), refused.Feature, refused.Tier)
        {
            RuleId = refused.RuleId,
            SourceOrigin = refused.SourceOrigin is null ? null : Original(refused.SourceOrigin),
            AuditPath = refused.AuditPath is null ? null : Original(refused.AuditPath)
        }
        : new LogicException(Original(raised.Message), raised.Subject is null ? null : Original(raised.Subject));

    /// <summary>A join already standing in for the caller's.</summary>
    private sealed class StandInJoin : JoinBy
    {
    }

    /// <summary>An aggregate already standing in for the caller's.</summary>
    private sealed class StandInAggregate : AggregateBy
    {
    }
}
