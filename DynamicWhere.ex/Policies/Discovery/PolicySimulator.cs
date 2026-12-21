using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DynamicWhere.ex.Classes.Complex;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using DynamicWhere.ex.Policies.Source;
using DynamicWhere.ex.Source;

namespace DynamicWhere.ex.Policies.Discovery;

/// <summary>
/// Runs a clause through the policy without running it against any data.
/// </summary>
/// <remarks>
/// Design section 5.7's <c>/simulate</c>: filter in, sanitized filter and trace out, no execution.
/// It exists in the core package for the same reason the schema does — the sanitizer that decides
/// what a filter becomes is an implementation detail of <c>ApplyPolicy</c>, and publishing it to let
/// another assembly call it would commit it as API permanently.
/// <para>
/// Nothing here touches a database. The sanitizer produces a sanitized copy and stops; the query it
/// would have been handed to is never built.
/// </para>
/// </remarks>
public static class PolicySimulator
{
    private static readonly ConcurrentDictionary<(Type Entity, Type Clause), MethodInfo> Dispatch = new();

    /// <summary>
    /// Simulates a filter.
    /// </summary>
    /// <typeparam name="T">The entity type the filter is written against.</typeparam>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="context">The caller. Never has audit events recorded against it.</param>
    /// <param name="options">The posture to simulate under.</param>
    /// <param name="resolver">Resolves the policy for one field.</param>
    /// <returns>What would happen, refusal included.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public static PolicySimulation<Filter> Simulate<T>(
        Filter filter, DwPolicyContext context, DwPolicyOptions options, PolicyResolver resolver)
        where T : class =>
        Run<Filter>(
            context, options,
            (probe, trace) => filter is { Joins.Count: > 0 }
                ? FilterSanitizer.SanitizeWithJoins<T>(
                    filter, joinSources: null, resolver, probe, options, trace, isTypedRootProjection: false).Clause
                : FilterSanitizer.Sanitize<T>(filter, resolver, probe, options, trace));

    /// <summary>
    /// Simulates a filter carrying dynamic joins against an explicit map of allowed join target types.
    /// </summary>
    /// <typeparam name="T">The root entity type the filter is written against.</typeparam>
    /// <param name="filter">The caller's filter. Never modified.</param>
    /// <param name="joinTargets">Allowed join target names mapped to their CLR entity types.</param>
    /// <param name="context">The caller. Never has audit events recorded against it.</param>
    /// <param name="options">The posture to simulate under.</param>
    /// <param name="resolver">Resolves the policy for one field.</param>
    /// <returns>What would happen, refusal included.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public static PolicySimulation<Filter> Simulate<T>(
        Filter filter,
        IReadOnlyDictionary<string, Type> joinTargets,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyResolver resolver)
        where T : class
    {
        if (joinTargets is null)
        {
            throw new ArgumentNullException(nameof(joinTargets));
        }

        return Run<Filter>(
            context, options,
            (probe, trace) => FilterSanitizer.SanitizeWithJoins<T>(
                filter,
                joinSources: null,
                resolver,
                probe,
                options,
                trace,
                isTypedRootProjection: false,
                simulationJoinTargets: joinTargets).Clause);
    }

    /// <summary>
    /// Simulates a summary.
    /// </summary>
    /// <typeparam name="T">The entity type the summary is written against.</typeparam>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="context">The caller. Never has audit events recorded against it.</param>
    /// <param name="options">The posture to simulate under.</param>
    /// <param name="resolver">Resolves the policy for one field.</param>
    /// <returns>What would happen, refusal included.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public static PolicySimulation<Summary> Simulate<T>(
        Summary summary, DwPolicyContext context, DwPolicyOptions options, PolicyResolver resolver)
        where T : class =>
        Run<Summary>(
            context, options,
            (probe, trace) => summary is { Joins.Count: > 0 }
                ? FilterSanitizer.SanitizeWithJoins<T>(
                    summary, joinSources: null, resolver, probe, options, trace).Clause
                : FilterSanitizer.Sanitize<T>(summary, resolver, probe, options, trace));

    /// <summary>
    /// Simulates a summary carrying dynamic joins against an explicit map of allowed join target types.
    /// </summary>
    /// <typeparam name="T">The root entity type the summary is written against.</typeparam>
    /// <param name="summary">The caller's summary. Never modified.</param>
    /// <param name="joinTargets">Allowed join target names mapped to their CLR entity types.</param>
    /// <param name="context">The caller. Never has audit events recorded against it.</param>
    /// <param name="options">The posture to simulate under.</param>
    /// <param name="resolver">Resolves the policy for one field.</param>
    /// <returns>What would happen, refusal included.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public static PolicySimulation<Summary> Simulate<T>(
        Summary summary,
        IReadOnlyDictionary<string, Type> joinTargets,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyResolver resolver)
        where T : class
    {
        if (joinTargets is null)
        {
            throw new ArgumentNullException(nameof(joinTargets));
        }

        return Run<Summary>(
            context, options,
            (probe, trace) => FilterSanitizer.SanitizeWithJoins<T>(
                summary,
                joinSources: null,
                resolver,
                probe,
                options,
                trace,
                simulationJoinTargets: joinTargets).Clause);
    }

    /// <summary>
    /// Simulates a set operation.
    /// </summary>
    /// <typeparam name="T">The entity type the segment is written against.</typeparam>
    /// <param name="segment">The caller's segment. Never modified.</param>
    /// <param name="context">The caller. Never has audit events recorded against it.</param>
    /// <param name="options">The posture to simulate under.</param>
    /// <param name="resolver">Resolves the policy for one field.</param>
    /// <returns>What would happen, refusal included.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public static PolicySimulation<Segment> Simulate<T>(
        Segment segment, DwPolicyContext context, DwPolicyOptions options, PolicyResolver resolver)
        where T : class =>
        Run<Segment>(
            context, options,
            (probe, trace) => FilterSanitizer.Sanitize<T>(segment, resolver, probe, options, trace));

    /// <summary>
    /// Simulates a clause against an entity type known only at runtime.
    /// </summary>
    /// <typeparam name="TClause">A <c>Filter</c>, <c>Summary</c> or <c>Segment</c>.</typeparam>
    /// <param name="entityType">The entity type the clause is written against.</param>
    /// <param name="clause">The caller's clause. Never modified.</param>
    /// <param name="context">The caller. Never has audit events recorded against it.</param>
    /// <param name="options">The posture to simulate under.</param>
    /// <param name="resolver">Resolves the policy for one field.</param>
    /// <returns>What would happen, refusal included.</returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="entityType"/> is not a reference type, or
    /// <typeparamref name="TClause"/> is not a clause this library simulates.
    /// </exception>
    /// <remarks>
    /// An administrative surface holds a <c>Type</c> resolved from a name, not a type parameter, so
    /// the generic overloads above are unreachable from it. The dispatch is cached per pair — this
    /// runs once per request on a screen an operator is reading, not on the query path.
    /// </remarks>
    public static PolicySimulation<TClause> Simulate<TClause>(
        Type entityType,
        TClause clause,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyResolver resolver)
        where TClause : class
    {
        if (entityType is null)
        {
            throw new ArgumentNullException(nameof(entityType));
        }

        if (entityType.IsValueType)
        {
            throw new ArgumentException(
                $"'{entityType.FullName}' is a value type. The guarded surface is defined over "
                + "reference types, so there is no query shape to simulate.",
                nameof(entityType));
        }

        MethodInfo bound = Dispatch.GetOrAdd(
            (entityType, typeof(TClause)),
            static key => Bind(key.Entity, key.Clause));

        try
        {
            return (PolicySimulation<TClause>)bound.Invoke(
                null, new object?[] { clause, context, options, resolver })!;
        }
        catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
        {
            // Rethrown as itself, with its stack. Invoke wraps whatever the target threw, and a
            // caller catching a specific type — a host turning a malformed clause into a bad request
            // rather than a five-hundred — would never match against the wrapper. A dispatch
            // mechanism must not change the exception a caller sees.
            ExceptionDispatchInfo.Capture(wrapped.InnerException).Throw();

            throw;
        }
    }

    /// <summary>Finds the generic overload for one clause type and closes it over the entity.</summary>
    private static MethodInfo Bind(Type entityType, Type clauseType)
    {
        foreach (MethodInfo candidate in typeof(PolicySimulator).GetMethods(
            BindingFlags.Public | BindingFlags.Static))
        {
            if (candidate.Name != nameof(Simulate)
                || candidate.GetGenericArguments().Length != 1)
            {
                continue;
            }

            ParameterInfo[] parameters = candidate.GetParameters();

            if (parameters.Length == 4 && parameters[0].ParameterType == clauseType)
            {
                return candidate.MakeGenericMethod(entityType);
            }
        }

        throw new ArgumentException(
            $"'{clauseType.Name}' is not a clause this library simulates. Pass a Filter, a Summary, "
            + "or a Segment.");
    }

    /// <summary>
    /// Simulates a filter driven by <see cref="Filter.From"/> against a map of allowed source types.
    /// Any dynamic joins in the filter are simulated against the same map.
    /// </summary>
    public static PolicySimulation<Filter> Simulate(
        Filter filter,
        IReadOnlyDictionary<string, Type> fromSources,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyResolver resolver)
    {
        if (filter is null) throw new ArgumentNullException(nameof(filter));
        if (fromSources is null) throw new ArgumentNullException(nameof(fromSources));
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));

        return RunFrom<Filter>(
            filter.From,
            fromSources,
            context,
            options,
            (entityType, probe, trace) =>
                InvokeSanitizeFilter(entityType, filter, fromSources, resolver, probe, options, trace));
    }

    /// <summary>
    /// Simulates a summary driven by <see cref="Summary.From"/> against a map of allowed source types.
    /// Any dynamic joins in the summary are simulated against the same map.
    /// </summary>
    public static PolicySimulation<Summary> Simulate(
        Summary summary,
        IReadOnlyDictionary<string, Type> fromSources,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyResolver resolver)
    {
        if (summary is null) throw new ArgumentNullException(nameof(summary));
        if (fromSources is null) throw new ArgumentNullException(nameof(fromSources));
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));

        return RunFrom<Summary>(
            summary.From,
            fromSources,
            context,
            options,
            (entityType, probe, trace) =>
                InvokeSanitizeSummary(entityType, summary, fromSources, resolver, probe, options, trace));
    }

    /// <summary>
    /// Simulates a segment driven by <see cref="Segment.From"/> against a map of allowed source types.
    /// </summary>
    public static PolicySimulation<Segment> Simulate(
        Segment segment,
        IReadOnlyDictionary<string, Type> fromSources,
        DwPolicyContext context,
        DwPolicyOptions options,
        PolicyResolver resolver)
    {
        if (segment is null) throw new ArgumentNullException(nameof(segment));
        if (fromSources is null) throw new ArgumentNullException(nameof(fromSources));
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));

        return RunFrom<Segment>(
            segment.From,
            fromSources,
            context,
            options,
            (entityType, probe, trace) =>
                InvokeSanitizeSegment(entityType, segment, resolver, probe, options, trace));
    }

    private static readonly ConcurrentDictionary<Type, MethodInfo> SanitizeJoinFilterDispatch = new();
    private static readonly ConcurrentDictionary<Type, MethodInfo> SanitizeJoinSummaryDispatch = new();
    private static readonly ConcurrentDictionary<Type, MethodInfo> SanitizeSegmentDispatch = new();

    private static readonly MethodInfo SanitizeJoinFilterTemplate =
        typeof(PolicySimulator).GetMethod(nameof(RunSanitizeJoinFilter), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo SanitizeJoinSummaryTemplate =
        typeof(PolicySimulator).GetMethod(nameof(RunSanitizeJoinSummary), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo SanitizeSegmentTemplate =
        typeof(PolicySimulator).GetMethod(nameof(RunSanitizeSegment), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static Filter InvokeSanitizeFilter(
        Type entityType,
        Filter filter,
        IReadOnlyDictionary<string, Type> fromSources,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace)
    {
        MethodInfo method = SanitizeJoinFilterDispatch.GetOrAdd(
            entityType, static t => SanitizeJoinFilterTemplate.MakeGenericMethod(t));
        return InvokeUnwrapped<Filter>(method, filter, fromSources, resolver, probe, options, trace);
    }

    private static Summary InvokeSanitizeSummary(
        Type entityType,
        Summary summary,
        IReadOnlyDictionary<string, Type> fromSources,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace)
    {
        MethodInfo method = SanitizeJoinSummaryDispatch.GetOrAdd(
            entityType, static t => SanitizeJoinSummaryTemplate.MakeGenericMethod(t));
        return InvokeUnwrapped<Summary>(method, summary, fromSources, resolver, probe, options, trace);
    }

    private static Filter RunSanitizeJoinFilter<T>(
        Filter filter,
        IReadOnlyDictionary<string, Type> fromSources,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace)
        where T : class =>
        filter is { Joins.Count: > 0 }
            ? FilterSanitizer.SanitizeWithJoins<T>(
                filter,
                joinSources: null,
                resolver,
                probe,
                options,
                trace,
                isTypedRootProjection: false,
                simulationJoinTargets: fromSources).Clause
            : FilterSanitizer.Sanitize<T>(filter, resolver, probe, options, trace);

    private static Summary RunSanitizeJoinSummary<T>(
        Summary summary,
        IReadOnlyDictionary<string, Type> fromSources,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace)
        where T : class =>
        summary is { Joins.Count: > 0 }
            ? FilterSanitizer.SanitizeWithJoins<T>(
                summary,
                joinSources: null,
                resolver,
                probe,
                options,
                trace,
                simulationJoinTargets: fromSources).Clause
            : FilterSanitizer.Sanitize<T>(summary, resolver, probe, options, trace);

    private static Segment InvokeSanitizeSegment(
        Type entityType,
        Segment segment,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace)
    {
        MethodInfo method = SanitizeSegmentDispatch.GetOrAdd(
            entityType, static t => SanitizeSegmentTemplate.MakeGenericMethod(t));
        return InvokeUnwrapped<Segment>(method, segment, resolver, probe, options, trace);
    }

    private static Segment RunSanitizeSegment<T>(
        Segment segment,
        PolicyResolver resolver,
        DwPolicyContext probe,
        DwPolicyOptions options,
        PolicyTrace trace)
        where T : class =>
        FilterSanitizer.Sanitize<T>(segment, resolver, probe, options, trace);

    private static TResult InvokeUnwrapped<TResult>(MethodInfo method, params object?[] args)
    {
        try
        {
            return (TResult)method.Invoke(null, args)!;
        }
        catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(wrapped.InnerException).Throw();
            throw;
        }
    }

    private static PolicySimulation<TClause> RunFrom<TClause>(
        string? from,
        IReadOnlyDictionary<string, Type> fromSources,
        DwPolicyContext context,
        DwPolicyOptions options,
        Func<Type, DwPolicyContext, PolicyTrace, TClause> execute)
        where TClause : class
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (options is null) throw new ArgumentNullException(nameof(options));

        DwPolicyContext probe = context.ForSimulation();
        bool strict = options.Tier == DwTier.Strict;
        bool dryRun = options.DryRun || context.DryRun;
        PolicyTrace trace = new(options.Tier, dryRun);

        string wanted = FromQueryEngine.ResolveName(fromSources, from, options.RequireFrom, options.DefaultFrom);

        Type? entityType = FindType(fromSources, wanted);
        if (entityType is null)
        {
            if (strict)
            {
                trace.Add(new PolicyDecision(wanted, PolicyFeature.None, PolicyAction.Denied, "Unlisted From source"));
                PolicyException refusal = new(PolicyErrorCode.FromSourceDenied, "*", PolicyFeature.None, options.Tier)
                {
                    SourceOrigin = "Unlisted From source",
                    AuditPath = wanted
                };
                return new PolicySimulation<TClause>(clause: null, trace, refusal);
            }

            throw new LogicException(ErrorCode.FromSourceNotFound(wanted));
        }

        if (entityType.IsValueType)
        {
            throw new LogicException(ErrorCode.FromSourceMustBeClassType(wanted));
        }

        if (options.RequireCatalogForFrom && options.Entities.Resolve(wanted) != entityType)
        {
            trace.Add(new PolicyDecision(wanted, PolicyFeature.None, PolicyAction.Denied, FromRefusal.CatalogOrigin));
            if (!dryRun)
            {
                PolicyException refusal = new(
                    PolicyErrorCode.FromSourceDenied, strict ? "*" : wanted, PolicyFeature.None, options.Tier)
                {
                    SourceOrigin = FromRefusal.CatalogOrigin,
                    AuditPath = wanted
                };
                return new PolicySimulation<TClause>(clause: null, trace, refusal);
            }
        }

        if (FromRefusal.Declared(entityType))
        {
            trace.Add(new PolicyDecision(wanted, PolicyFeature.None, PolicyAction.Denied, FromRefusal.Origin));
            if (!dryRun)
            {
                PolicyException refusal = new(
                    PolicyErrorCode.FromSourceDenied, strict ? "*" : wanted, PolicyFeature.None, options.Tier)
                {
                    SourceOrigin = FromRefusal.Origin,
                    AuditPath = wanted
                };
                return new PolicySimulation<TClause>(clause: null, trace, refusal);
            }
        }

        try
        {
            return new PolicySimulation<TClause>(execute(entityType, probe, trace), trace, refusal: null);
        }
        catch (PolicyException refused)
        {
            return new PolicySimulation<TClause>(clause: null, trace, refused);
        }
    }

    private static Type? FindType(IReadOnlyDictionary<string, Type> fromSources, string wanted)
    {
        if (fromSources.TryGetValue(wanted, out Type? direct) && direct is not null)
        {
            return direct;
        }

        foreach (KeyValuePair<string, Type> entry in fromSources)
        {
            if (string.Equals(entry.Key, wanted, StringComparison.OrdinalIgnoreCase) && entry.Value is not null)
            {
                return entry.Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Sanitizes on a copy of the caller's context, turning a refusal into an answer.
    /// </summary>
    /// <remarks>
    /// The copy is what keeps a simulation out of the audit log. Sanitizing consults the policy
    /// exactly as a real query does and would otherwise record the caller as having touched every
    /// audited field the clause names — an access that did not happen, written into the log kept
    /// precisely to establish which ones did.
    /// </remarks>
    private static PolicySimulation<TClause> Run<TClause>(
        DwPolicyContext context,
        DwPolicyOptions options,
        Func<DwPolicyContext, PolicyTrace, TClause> sanitize)
        where TClause : class
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        DwPolicyContext probe = context.ForSimulation();
        PolicyTrace trace = new(options.Tier, options.DryRun || context.DryRun);

        try
        {
            return new PolicySimulation<TClause>(sanitize(probe, trace), trace, refusal: null);
        }
        catch (PolicyException refused)
        {
            return new PolicySimulation<TClause>(clause: null, trace, refused);
        }
    }
}
