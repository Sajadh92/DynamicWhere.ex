using DynamicWhere.ex.Classes.Core;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Source;

namespace DynamicWhere.ex.Policies.Source;

/// <summary>
/// Decides whether a guarded query may read the source its <c>From</c> names, for the handle that runs the
/// query and for the simulator that only answers.
/// </summary>
/// <remarks>
/// One gate for both, so a simulation cannot say yes to what enforcement refuses. Whether a type declares
/// <c>[DwEntity(RefuseFrom = true)]</c> is read from the attribute the type carries or inherits, as
/// <see cref="JoinsRefusal"/> and <see cref="SelectsRefusal"/> read their own.
/// </remarks>
internal static class FromRefusal
{
    /// <summary>What a refusal, and the decision recorded for it, names as its source.</summary>
    internal const string Origin = "DwEntityAttribute(RefuseFrom = true)";

    /// <summary>What a refusal names when <c>RequireCatalogForFrom</c> rejects an unexposed source.</summary>
    internal const string CatalogOrigin = "DwPolicyOptions.RequireCatalogForFrom";

    /// <summary>What the decision names when the host's dictionary holds no such source, or holds another type under the name.</summary>
    internal const string UnlistedOrigin = "Unlisted From source";

    /// <summary>What the decision names when the source is listed and no request can be run on it.</summary>
    internal const string RowTypeOrigin = "From source is not a typed query of a class";

    /// <summary>True when <paramref name="type"/> may not be selected as a dynamic <c>From</c> root source.</summary>
    internal static bool Declared(Type type) =>
        Attribute.GetCustomAttribute(type, typeof(DwEntityAttribute)) is DwEntityAttribute { RefuseFrom: true };

    /// <summary>
    /// Resolves the source a guarded request names and refuses the one it may not read.
    /// </summary>
    /// <typeparam name="TValue">What the dictionary holds: a query, or the type of one for a simulation.</typeparam>
    /// <param name="sources">The host's sources.</param>
    /// <param name="from">The name the request wrote, which may be null or blank.</param>
    /// <param name="typeOf">Reads the row type of a source, which a source may fail to state.</param>
    /// <param name="runnerOf">Finds the runner of a source, or null when no request can be run on it.</param>
    /// <param name="expected">The row type a typed caller asked for, or null when the request alone names the source.</param>
    /// <param name="options">The posture in force.</param>
    /// <param name="dryRun">True when the call records what it would refuse and goes on.</param>
    /// <param name="feature">The feature a refusal is reported for.</param>
    /// <param name="trace">Collects every decision, whatever the tier.</param>
    /// <param name="audit">Records a refusal against the type it concerns, or null where nothing is audited.</param>
    /// <returns>The name resolved, the source it stands for and the runner of the source's row type.</returns>
    /// <exception cref="LogicException">
    /// Thrown when no name can be resolved, and, where the tier does not hide it, when the name matches no
    /// source or the source is not a typed query of a class.
    /// </exception>
    /// <exception cref="PolicyException">Thrown with <c>FromSourceDenied</c> when the source is refused.</exception>
    /// <remarks>
    /// In order: the name, the source, the type a typed caller expects, the catalogue, <c>RefuseFrom</c>, the
    /// row type. The strict tier answers a name that matches nothing, a source of another type, a source
    /// outside the catalogue, a closed one and one no request can be run on alike, with <c>"*"</c> and no
    /// origin, so the five cannot be told apart: an answer of its own for a listed source that is unusable
    /// would say the name is listed. The audit and the trace keep the name and the reason. A dry run hides
    /// nothing, as for a join target: it records the catalogue and <c>RefuseFrom</c> decisions and reads the
    /// source, and a name that matches nothing, or a source that cannot be read, is the plain error, since
    /// there is nothing to read.
    /// </remarks>
    internal static (string Name, TValue Source, SourceRunner Runner) Gate<TValue>(
        IReadOnlyDictionary<string, TValue> sources,
        string? from,
        Func<TValue, Type?> typeOf,
        Func<TValue, SourceRunner?> runnerOf,
        Type? expected,
        DwPolicyOptions options,
        bool dryRun,
        PolicyFeature feature,
        PolicyTrace trace,
        Action<PolicyException, Type>? audit)
        where TValue : class
    {
        bool hides = options.Tier == DwTier.Strict && !dryRun;

        string name = FromQueryEngine.ResolveName(sources, from, options.RequireFrom, options.DefaultFrom);

        TValue? source = JoinScope.ResolveSource(sources, name);
        Type? type = source is null ? null : typeOf(source);

        if (source is null || (expected is not null && type != expected))
        {
            trace.Add(new PolicyDecision(name, feature, PolicyAction.Denied, UnlistedOrigin));

            if (hides)
            {
                throw Refuse(name, type ?? typeof(object), UnlistedOrigin, feature, options, hides, audit);
            }

            throw new LogicException(ErrorCode.FromSourceNotFound(name));
        }

        // A source that states no row type is exposed as none, and declares nothing.
        if (options.RequireCatalogForFrom && !Exposes(options, name, type))
        {
            trace.Add(new PolicyDecision(name, feature, PolicyAction.Denied, CatalogOrigin));

            if (!dryRun)
            {
                throw Refuse(name, type ?? typeof(object), CatalogOrigin, feature, options, hides, audit);
            }
        }

        if (type is not null && Declared(type))
        {
            trace.Add(new PolicyDecision(name, feature, PolicyAction.Denied, Origin));

            if (!dryRun)
            {
                throw Refuse(name, type, Origin, feature, options, hides, audit);
            }
        }

        if (runnerOf(source) is not { } runner)
        {
            trace.Add(new PolicyDecision(name, feature, PolicyAction.Denied, RowTypeOrigin));

            if (hides)
            {
                throw Refuse(name, type ?? typeof(object), RowTypeOrigin, feature, options, hides, audit);
            }

            throw new LogicException(ErrorCode.FromSourceMustBeClassType(name));
        }

        return (name, source, runner);
    }

    /// <summary>
    /// The sources a guarded request's joins may name, when it runs on a dictionary by <c>From</c>.
    /// </summary>
    /// <typeparam name="TValue">What the dictionary holds: a query, or the type of one for a simulation.</typeparam>
    /// <param name="sources">The host's sources.</param>
    /// <param name="joins">The request's joins, which may be null.</param>
    /// <param name="options">The posture in force.</param>
    /// <param name="dryRun">True when the call records what it would refuse and goes on.</param>
    /// <param name="trace">Collects the decisions of a dry run.</param>
    /// <param name="typeOf">Reads the row type of a source.</param>
    /// <returns>
    /// <paramref name="sources"/> itself when the catalogue is not required, the request joins nothing or the
    /// call is a dry run; otherwise only the entries the catalogue exposes under their key.
    /// </returns>
    /// <remarks>
    /// <c>RequireCatalogForFrom</c> would otherwise close a source as a root and leave it open as a join
    /// target of the same request. A source left out is one the join does not find, so it is refused exactly
    /// as a target the host never listed. A dry run keeps every source and records each target the catalogue
    /// leaves out.
    /// </remarks>
    internal static IReadOnlyDictionary<string, TValue> JoinSources<TValue>(
        IReadOnlyDictionary<string, TValue> sources,
        List<JoinBy>? joins,
        DwPolicyOptions options,
        bool dryRun,
        PolicyTrace trace,
        Func<TValue, Type?> typeOf)
        where TValue : class
    {
        if (!options.RequireCatalogForFrom || joins is not { Count: > 0 })
        {
            return sources;
        }

        if (dryRun)
        {
            foreach (JoinBy? join in joins)
            {
                string? target = join?.Target?.Trim();

                if (!string.IsNullOrEmpty(target)
                    && JoinScope.ResolveSource(sources, target) is { } named
                    && !Exposes(options, target, typeOf(named)))
                {
                    trace.Add(new PolicyDecision(
                        "*", PolicyFeature.Join, PolicyAction.Denied, $"join target '{target}': {CatalogOrigin}"));
                }
            }

            return sources;
        }

        Dictionary<string, TValue> exposed = new(sources.Count);

        foreach (KeyValuePair<string, TValue> entry in sources)
        {
            if (entry.Value is not null && Exposes(options, entry.Key, typeOf(entry.Value)))
            {
                exposed[entry.Key] = entry.Value;
            }
        }

        return exposed;
    }

    /// <summary>True when the catalogue exposes <paramref name="type"/> under <paramref name="name"/>. A source that states no row type is exposed as none.</summary>
    private static bool Exposes(DwPolicyOptions options, string name, Type? type) =>
        type is not null && options.Entities.Resolve(name) == type;

    /// <summary>Builds the refusal, and records it where the call audits.</summary>
    private static PolicyException Refuse(
        string name,
        Type type,
        string origin,
        PolicyFeature feature,
        DwPolicyOptions options,
        bool hides,
        Action<PolicyException, Type>? audit)
    {
        PolicyException refusal = new(PolicyErrorCode.FromSourceDenied, hides ? "*" : name, feature, options.Tier)
        {
            AuditPath = name,
            SourceOrigin = hides ? null : origin
        };

        audit?.Invoke(refusal, type);

        return refusal;
    }
}
