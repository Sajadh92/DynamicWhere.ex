using System.Reflection;
using DynamicWhere.ex.Optimization.Cache.Source;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.DTOs;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Masking;
using DynamicWhere.ex.Policies.Source;

namespace DynamicWhere.ex.Policies.Validation;

/// <summary>
/// Checks a policy model at startup, so a misconfiguration fails a deployment rather than a query.
/// </summary>
/// <remarks>
/// Every rule here is one whose violation would otherwise surface on a caller's request, at whatever
/// hour that request happens — a mask on a decimal, a transformer that is not one, two attributes
/// that contradict each other. None of them can be wrong in a way that grants access, because the
/// run-time checks fail closed; they can be wrong in a way that fails the query, which is what this
/// moves forward in time.
/// <para>
/// Reported as a list rather than thrown one at a time. Fixing a model one exception per run is the
/// slowest possible way to learn what is wrong with it.
/// </para>
/// </remarks>
public static class PolicyModelValidator
{
    /// <summary>
    /// Inspects the given types and returns everything wrong with their policy attributes.
    /// </summary>
    /// <param name="types">The entity and DTO types to inspect.</param>
    /// <returns>The problems found, empty when the model is sound.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="types"/> is null.</exception>
    public static PolicyModelReport Inspect(IEnumerable<Type> types) => Inspect(types, null);

    /// <summary>
    /// Inspects the given types against a posture, which lets it check what the attributes alone
    /// cannot answer.
    /// </summary>
    /// <param name="types">The entity and DTO types to inspect.</param>
    /// <param name="options">The posture the model will run under, or null to skip those checks.</param>
    /// <returns>The problems found, empty when the model is sound.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="types"/> is null.</exception>
    /// <remarks>
    /// One check needs both halves: a hash mask is only as good as the salt the deployment supplies,
    /// and the attribute cannot carry a salt — committing one to source control would defeat it. So
    /// the pairing is invisible to a scan that sees only the types.
    /// </remarks>
    public static PolicyModelReport Inspect(IEnumerable<Type> types, DwPolicyOptions? options)
    {
        if (types is null)
        {
            throw new ArgumentNullException(nameof(types));
        }

        List<string> errors = new();
        List<string> warnings = new();

        foreach (Type type in types)
        {
            Inspect(type, errors, warnings, options);
        }

        CheckFrom(options, errors, warnings);

        return new PolicyModelReport(errors, warnings);
    }

    /// <summary>Inspects one type.</summary>
    private static void Inspect(
        Type type, List<string> errors, List<string> warnings, DwPolicyOptions? options)
    {
        Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);

        CheckDefaultOrder(type, errors, warnings);
        CheckTiebreak(type, warnings);
        CheckRefuseSelects(type, warnings);
        CheckRefuseJoins(type, warnings);
        CheckRefuseFrom(type, warnings);

        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string member = $"{type.Name}.{property.Name}";

            CheckAlias(property, member, type, aliases, errors);
            CheckFacts(property, member, errors);
            CheckForced(property, member, errors);

            ValueTransform chain;

            // The stage constructors refuse exactly the misconfigurations this scan exists to
            // report ahead of a query. Letting one escape aborts the whole scan, so the operator
            // learns about their model one restart at a time — and the exception names the
            // parameter rather than the member, which is the one thing they need.
            try
            {
                chain = ChainOn(property);
            }
            catch (ArgumentException malformed)
            {
                errors.Add($"{member}: {malformed.Message}");

                continue;
            }

            if (chain.IsEmpty)
            {
                continue;
            }

            CheckConflict(chain, member, errors);
            CheckMutator(chain, member, errors);
            CheckSalt(chain, member, options, errors);
            CheckTokenVault(chain, member, options, errors);
            CheckOutputType(chain, property, member, errors);
            CheckMaskedButOrderable(chain, property, member, warnings);
        }
    }

    /// <summary>
    /// Warns when <c>[DwEntity(DefaultOrderAsTiebreak = true)]</c> has no default order to append.
    /// </summary>
    /// <remarks>
    /// The tiebreak is the type's <c>DefaultOrder</c>, less what the caller named, so a type that declares
    /// none, or none a query can use, appends nothing and its pages are exactly as stable as before. A
    /// warning rather than an error, since nothing is refused or widened. Whether the default ends with a
    /// unique field is not checked: without the model a key configured in code is invisible here.
    /// </remarks>
    private static void CheckTiebreak(Type type, List<string> warnings)
    {
        if (DefaultOrder.DeclaresTiebreak(type) && DefaultOrder.For(type).Count == 0)
        {
            warnings.Add(
                $"{type.Name}: DefaultOrderAsTiebreak is set, but DefaultOrder names no field a query can order by, "
                + "so nothing is appended to a caller's orders.");
        }
    }

    /// <summary>
    /// Warns when <c>[DwEntity(RefuseSelects = true)]</c> stands without <c>RequirePolicy</c>.
    /// </summary>
    /// <remarks>
    /// The refusal is the policy's, so only a guarded query makes it. Without <c>RequirePolicy</c> the type
    /// can still be queried unguarded, and that query honours a <c>Selects</c> the type declares it takes
    /// none of. A warning rather than an error: a host that never queries the type unguarded loses nothing.
    /// </remarks>
    private static void CheckRefuseSelects(Type type, List<string> warnings)
    {
        if (Attribute.GetCustomAttribute(type, typeof(DwEntityAttribute)) is DwEntityAttribute
            {
                RefuseSelects: true,
                RequirePolicy: false
            })
        {
            warnings.Add(
                $"{type.Name}: RefuseSelects is set without RequirePolicy, so a query that does not apply a "
                + "policy still honours Selects.");
        }
    }

    /// <summary>
    /// Warns when <c>[DwEntity(RefuseJoins = true)]</c> stands without <c>RequirePolicy</c>.
    /// </summary>
    /// <remarks>
    /// For the reason <see cref="CheckRefuseSelects"/> warns: only a guarded query makes the refusal, and
    /// without <c>RequirePolicy</c> the type can still be queried, and joined, unguarded.
    /// </remarks>
    private static void CheckRefuseJoins(Type type, List<string> warnings)
    {
        if (Attribute.GetCustomAttribute(type, typeof(DwEntityAttribute)) is DwEntityAttribute
            {
                RefuseJoins: true,
                RequirePolicy: false
            })
        {
            warnings.Add(
                $"{type.Name}: RefuseJoins is set without RequirePolicy, so a query that does not apply a "
                + "policy still joins it.");
        }
    }

    /// <summary>
    /// Warns when <c>[DwEntity(RefuseFrom = true)]</c> stands without <c>RequirePolicy</c>.
    /// </summary>
    /// <remarks>
    /// For the reason <see cref="CheckRefuseSelects"/> and <see cref="CheckRefuseJoins"/> warn: only a
    /// guarded query makes the refusal, and without <c>RequirePolicy</c> the type can still be selected
    /// via <c>From</c> on an unguarded sources dictionary.
    /// </remarks>
    private static void CheckRefuseFrom(Type type, List<string> warnings)
    {
        if (Attribute.GetCustomAttribute(type, typeof(DwEntityAttribute)) is DwEntityAttribute
            {
                RefuseFrom: true,
                RequirePolicy: false
            })
        {
            warnings.Add(
                $"{type.Name}: RefuseFrom is set without RequirePolicy, so a query that does not apply a "
                + "policy can still select it via From.");
        }
    }

    /// <summary>
    /// Reports a <c>DwPolicyOptions.DefaultFrom</c> that no request relying on it could be answered from.
    /// </summary>
    /// <remarks>
    /// The default is a name the caller never wrote. When the gate refuses it, every request that omits
    /// <c>From</c> fails, and under the strict tier with a refusal that names nothing, so the host learns of
    /// it from its callers. Two defaults are refused always: one the catalogue does not expose while
    /// <c>RequireCatalogForFrom</c> is set, and one naming a type that declares <c>RefuseFrom</c>. Only the
    /// catalogue says which type a name stands for, so a default it does not hold is not checked for the
    /// second. With <c>RequireFrom</c> set the default is never read: a warning, since nothing fails, but one
    /// of the two settings is not what the host meant.
    /// </remarks>
    private static void CheckFrom(DwPolicyOptions? options, List<string> errors, List<string> warnings)
    {
        if (options?.DefaultFrom is not { } name)
        {
            return;
        }

        Type? named = options.Entities.Resolve(name);

        if (options.RequireCatalogForFrom && named is null)
        {
            errors.Add(
                $"DwPolicyOptions.DefaultFrom: '{name}' is not exposed in Entities while RequireCatalogForFrom "
                + "is set, so every request that omits From is refused.");
        }

        if (named is not null && FromRefusal.Declared(named))
        {
            errors.Add(
                $"DwPolicyOptions.DefaultFrom: '{name}' names {named.Name}, which declares RefuseFrom, so every "
                + "request that omits From is refused.");
        }

        if (options.RequireFrom)
        {
            warnings.Add(
                $"DwPolicyOptions.DefaultFrom: '{name}' is never read, because RequireFrom refuses a request "
                + "that omits From.");
        }
    }

    /// <summary>
    /// Reports what a guarded query would silently skip in <c>[DwEntity(DefaultOrder = ...)]</c>.
    /// </summary>
    /// <remarks>
    /// A guarded query never fails over a default order, so this scan is the only place a mistake in one is
    /// said out loud. An entry that is not a field and a direction is an error, because the author
    /// meant something by it; a field the type does not have is a warning, because a model shared
    /// across types can name one on purpose; a field no query can order by, such as a collection of
    /// entities, is an error, because it can never be applied; and a field the type's own attributes
    /// deny for ordering is an error, because every caller would have it left out and the order would
    /// never be the one declared.
    /// <para>
    /// Only where the denial is sealed. One every attribute marks overridable can be lifted by a rule
    /// for some callers, so it is a warning: a model that grants ordering at runtime is valid. A field
    /// denied for segments alone is a warning too, since only a segment leaves it out.
    /// </para>
    /// </remarks>
    private static void CheckDefaultOrder(Type type, List<string> errors, List<string> warnings)
    {
        (List<string> malformed, List<string> unknown, List<string> unorderable, List<string> reserved) =
            DefaultOrder.Problems(type);

        foreach (string entry in malformed)
        {
            errors.Add(
                $"{type.Name}: DefaultOrder entry '{entry}' is not a field optionally followed by asc or desc, "
                + "so guarded queries skip it.");
        }

        foreach (string field in unknown)
        {
            warnings.Add($"{type.Name}: DefaultOrder names '{field}', which {type.Name} does not have, so guarded queries skip it.");
        }

        foreach (string field in unorderable)
        {
            errors.Add($"{type.Name}: DefaultOrder names '{field}', which no query can order by, so guarded queries skip it.");
        }

        foreach (string field in reserved)
        {
            errors.Add(
                $"{type.Name}: DefaultOrder names '{field}', which starts with a name the expression parser keeps "
                + "for itself, so no query can use it. Rename the member.");
        }

        IReadOnlyList<DefaultOrder.Entry> entries = DefaultOrder.For(type);

        if (entries.Count == 0)
        {
            return;
        }

        Resolution.PolicyResolver attributes = new(new Resolution.IDwPolicyProvider[] { new Resolution.AttributePolicyProvider() });

        foreach (DefaultOrder.Entry entry in entries)
        {
            FieldPolicy policy = attributes.Resolve(type, entry.Field, new Context.DwPolicyContext());

            if (!policy.Allows(PolicyFeature.Order))
            {
                if (DeniedOnlyOverridably(type, entry.Field, PolicyFeature.Order))
                {
                    warnings.Add(
                        $"{type.Name}: DefaultOrder names '{entry.Field}', which its attributes deny for ordering "
                        + "unless a rule allows it, so guarded queries leave it out until one does.");
                }
                else
                {
                    errors.Add(
                        $"{type.Name}: DefaultOrder names '{entry.Field}', which its attributes deny for ordering, "
                        + "so every guarded query leaves it out.");
                }
            }
            else if (!policy.Allows(PolicyFeature.Segment))
            {
                warnings.Add(
                    $"{type.Name}: DefaultOrder names '{entry.Field}', which its attributes deny for segments, "
                    + "so guarded segments leave it out.");
            }
        }
    }

    /// <summary>
    /// True when the member a path ends on is denied a feature by its attributes, and every one of those
    /// attributes is overridable. They include those of the member's other declarations: an interface
    /// member it implements, and a subtype's override.
    /// </summary>
    private static bool DeniedOnlyOverridably(Type type, string path, PolicyFeature feature)
    {
        PropertyInfo? member = null;
        Type owner = type;

        foreach (string segment in path.Split('.'))
        {
            owner = type;
            member = CacheReflection.FindProperty(type, segment);

            if (member is null)
            {
                return false;
            }

            type = CacheReflection.GetCollectionElementType(member.PropertyType) ?? member.PropertyType;
        }

        List<DwDenyAttribute> denials = member!
            .GetCustomAttributes<DwDenyAttribute>(inherit: true)
            .Concat(Resolution.AttributePolicyProvider.DenialsElsewhere(owner, member!))
            .Where(attribute => (attribute.Features & feature) == feature)
            .ToList();

        return denials.Count > 0 && denials.TrueForAll(attribute => attribute.Overridable);
    }

    /// <summary>
    /// Refuses a forced predicate that resolution would refuse, so the first query does not find it.
    /// </summary>
    /// <remarks>
    /// Resolution is the one place these are decided — naming neither a constant nor a context key,
    /// naming both, a member with no data type, and <c>AllowNull</c> where it has no comparison to
    /// widen or no null to admit — so the scan asks it rather than restating its rules.
    /// </remarks>
    private static void CheckForced(PropertyInfo property, string member, List<string> errors)
    {
        foreach (DwForceWhereAttribute attribute in property.GetCustomAttributes<DwForceWhereAttribute>(inherit: true))
        {
            try
            {
                Resolution.AttributePolicyProvider.ToFragment(property.Name, property, attribute);
            }
            catch (ArgumentException malformed)
            {
                errors.Add($"{member}: {malformed.Message}");
            }
        }
    }

    /// <summary>Refuses two members of one type answering to the same public name.</summary>
    private static void CheckAlias(
        PropertyInfo property,
        string member,
        Type type,
        Dictionary<string, string> aliases,
        List<string> errors)
    {
        if (property.GetCustomAttribute<DwAliasAttribute>(inherit: true) is not { } alias)
        {
            return;
        }

        // An alias spelled like another member of the same type is the same collision as two members
        // sharing one alias, and it is worse on the way out: a generated row would carry one name
        // twice, so one of the two values is the one the caller receives.
        PropertyInfo? shadowed = !string.Equals(alias.Name, property.Name, StringComparison.OrdinalIgnoreCase)
            ? type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(other => string.Equals(other.Name, alias.Name, StringComparison.OrdinalIgnoreCase))
            : null;

        if (shadowed is not null)
        {
            errors.Add(
                $"{member}: the alias '{alias.Name}' is the name of {type.Name}.{shadowed.Name}. A name " +
                "that could mean two fields is refused at query time, and a generated row cannot " +
                "carry the name twice, so rename one of them.");

            return;
        }

        if (aliases.TryGetValue(alias.Name, out string? existing))
        {
            errors.Add(
                $"{member}: the alias '{alias.Name}' is already used by {existing}. A name that " +
                "could mean two fields is refused at query time, so neither member can be filtered " +
                "on by it.");

            return;
        }

        aliases[alias.Name] = member;
    }

    /// <summary>
    /// Refuses the four descriptive and budgetary attributes when they state something the fragment
    /// they become would reject.
    /// </summary>
    /// <remarks>
    /// Every refusal here also exists at fragment construction, which is where the same rule has to
    /// hold for a runtime rule that never passes through this scan. The point of repeating it is
    /// <em>when</em>: fragments are built lazily on the first query that touches the type, so
    /// without this a bare <c>[DwDescribe]</c> surfaces as an exception on a caller's request rather
    /// than on the deployment that introduced it, and names neither the type nor the member.
    /// </remarks>
    private static void CheckFacts(PropertyInfo property, string member, List<string> errors)
    {
        if (property.GetCustomAttribute<DwDescribeAttribute>(inherit: true) is { } describe
            && describe.Label is null
            && describe.Description is null
            && describe.Group is null
            && describe.DeclaredOrder is null)
        {
            errors.Add(
                $"{member}: [DwDescribe] sets nothing. Give it a Label, Description, Group or Order, " +
                "or remove it.");
        }

        if (property.GetCustomAttribute<DwAllowedValuesAttribute>(inherit: true) is { } values
            && values.Values.Length == 0)
        {
            errors.Add(
                $"{member}: [DwAllowedValues] lists no values, which advertises a field with nothing " +
                "to choose from. List the values, or remove the attribute.");
        }

        if (property.GetCustomAttribute<DwCostAttribute>(inherit: true) is { Weight: < 0 } cost)
        {
            errors.Add(
                $"{member}: [DwCost({cost.Weight})] is negative, so a query naming this field would " +
                "buy budget back. Use zero for a field the budget should not charge for.");
        }

        if (property.GetCustomAttribute<DwAuditAttribute>(inherit: true) is { } audit)
        {
            if (audit.Features == PolicyFeature.None)
            {
                errors.Add(
                    $"{member}: [DwAudit(PolicyFeature.None)] records nothing, which cannot be told " +
                    "apart from no audit at all. Name the features to record, or remove it.");
            }
            else if ((audit.Features & ~PolicyFeature.All) != 0)
            {
                errors.Add(
                    $"{member}: [DwAudit({audit.Features})] names a feature this library does not " +
                    "define.");
            }
        }
    }

    /// <summary>Refuses a replacement declared alongside a stage it would silently discard.</summary>
    private static void CheckConflict(ValueTransform chain, string member, List<string> errors)
    {
        if (chain.HasConflictingDefault)
        {
            errors.Add(
                $"{member}: [DwDefault] replaces the value outright and short-circuits every other " +
                "stage, so the other transforms on this member would never run. Remove one.");
        }
    }

    /// <summary>Refuses a hash mask the deployment supplied no salt for.</summary>
    /// <remarks>
    /// Reported here as well as refused at query time, so it surfaces at a deployment rather than on
    /// a caller's request. The runtime refusal is the guarantee — a host that never calls this scan
    /// is still not served a reversible digest — and this is the half that says so in time to fix
    /// it.
    /// </remarks>
    private static void CheckSalt(
        ValueTransform chain, string member, DwPolicyOptions? options, List<string> errors)
    {
        if (options is null
            || chain.Mask?.Strategy != MaskStrategy.Hash
            || !string.IsNullOrEmpty(options.HashSalt))
        {
            return;
        }

        errors.Add(
            $"{member}: [DwMask(MaskStrategy.Hash)] with no DwPolicyOptions.HashSalt. An unsalted " +
            "hash of a low-entropy value — a national identifier, a postcode — is reversed by " +
            "hashing a dictionary of candidates and comparing, and the digest is well formed either " +
            "way, so nothing about the output says so. Set a salt and keep it stable for the life " +
            "of the deployment.");
    }

    /// <summary>Refuses a tokenizing mask the deployment configured no vault for.</summary>
    /// <remarks>
    /// The same arrangement as <see cref="CheckSalt"/>: refused at query time whatever a host does,
    /// and reported here in time to fix it. A missing vault is if anything the louder of the two
    /// failures, because there is no output at all that a token could take — the mapping has
    /// nowhere to be written down.
    /// </remarks>
    private static void CheckTokenVault(
        ValueTransform chain, string member, DwPolicyOptions? options, List<string> errors)
    {
        if (options is null
            || chain.Mask?.Strategy != MaskStrategy.Tokenize
            || options.TokenVault is not null)
        {
            return;
        }

        errors.Add(
            $"{member}: [DwMask(MaskStrategy.Tokenize)] with no DwPolicyOptions.TokenVault. A token " +
            "is only a mask because the mapping is written down somewhere; with nowhere to write " +
            "it, the value has no stand-in that would survive being read twice. Set a vault — " +
            "InMemoryTokenVault for a single process, RedisTokenVault or EfTokenVault for anything " +
            "that compares a tokenized column across restarts.");
    }

    /// <summary>Refuses a transformer type that cannot transform anything.</summary>
    private static void CheckMutator(ValueTransform chain, string member, List<string> errors)
    {
        if (chain.Mutate is { } mutate && !typeof(IValueTransformer).IsAssignableFrom(mutate.Transformer))
        {
            errors.Add(
                $"{member}: [DwMutate] names {mutate.Transformer.Name}, which does not implement " +
                "IValueTransformer, so there is nothing to run.");
        }
    }

    /// <summary>
    /// Refuses a chain whose output the member cannot hold.
    /// </summary>
    /// <remarks>
    /// The whole applicability question, checked once. Masking, formatting, truncation and bucketing
    /// all emit text; a member that is not text cannot hold their result, so the pairing is a
    /// configuration error however sensible each attribute looks alone. Rounding and date reduction
    /// keep the value's kind and are therefore valid wherever the member already is.
    /// <para>
    /// A chain containing <c>[DwMutate]</c> is not checked, because a transformer returns whatever
    /// it likes and only its author knows what that is. The run-time check still catches it.
    /// </para>
    /// </remarks>
    private static void CheckOutputType(
        ValueTransform chain, PropertyInfo property, string member, List<string> errors)
    {
        Type declared = property.PropertyType;
        Type target = Nullable.GetUnderlyingType(declared) ?? declared;

        if (chain.Default is { } replacement)
        {
            CheckReplacement(replacement, declared, member, errors);

            return;
        }

        if (chain.Mutate is not null)
        {
            return;
        }

        if (chain.Mask?.Strategy == MaskStrategy.Null
            && declared.IsValueType
            && Nullable.GetUnderlyingType(declared) is null)
        {
            errors.Add(
                $"{member}: MaskStrategy.Null removes the value, which a non-nullable " +
                $"{declared.Name} cannot hold. Emitting the type's default instead would turn a " +
                "removed value into a real-looking zero, so make the member nullable or choose " +
                "another strategy.");

            return;
        }

        if (!EmitsText(chain) || target == typeof(string))
        {
            return;
        }

        errors.Add(
            $"{member}: {Naming(chain)} emits text, which cannot be assigned to " +
            $"{declared.Name}. Use [DwGeneralize] to reduce a number or a date while keeping its " +
            "type, or project into a type whose member is a string.");
    }

    /// <summary>Refuses a constant that cannot be read as the member's type.</summary>
    private static void CheckReplacement(
        DefaultStage replacement, Type declared, string member, List<string> errors)
    {
        if (!replacement.HasValue)
        {
            return;
        }

        try
        {
            TransformPipeline.Coerce(replacement.Value, declared);
        }
        catch (Exception error) when (error is FormatException or InvalidCastException
                                          or OverflowException or ArgumentException)
        {
            errors.Add(
                $"{member}: [DwDefault(\"{replacement.Value}\")] cannot be read as " +
                $"{declared.Name}.");
        }
    }

    /// <summary>True when the last stage that changes the value's kind produces text.</summary>
    /// <remarks>
    /// <see cref="MaskStrategy.Null"/> is the exception among the masks: it removes the value
    /// rather than describing it, so it emits null and not text. Counting it here refused the one
    /// configuration the check immediately above recommends — a nullable member masked to null.
    /// </remarks>
    private static bool EmitsText(ValueTransform chain) =>
        chain.Truncate is not null
        || chain.Mask is { Strategy: not MaskStrategy.Null }
        || chain.Format is not null
        || chain.Generalize?.Mode == GeneralizeMode.Bucket;

    /// <summary>Names the text-emitting stages, for the message.</summary>
    private static string Naming(ValueTransform chain) =>
        string.Join(
            " and ",
            chain.Stages
                .Where(s => s.Kind is TransformKind.Format or TransformKind.Truncate
                            || (s is MaskStage m && m.Strategy != MaskStrategy.Null)
                            || (s is GeneralizeStage g && g.Mode == GeneralizeMode.Bucket))
                .Select(s => $"[Dw{s.Kind}]"));

    /// <summary>
    /// Warns when a member is transformed but nothing stops a caller sorting by it.
    /// </summary>
    /// <remarks>
    /// Design section 7.4. Sorting runs in SQL against the real value, so paging through a masked
    /// column ranks the true order and, combined with range filters, converges on the values the
    /// mask hides. A warning rather than an error because the engine does not get to decide: the fix
    /// is <c>[DwNoOrder]</c>, and there are models where the ordering is the point and the mask is
    /// only cosmetic.
    /// </remarks>
    private static void CheckMaskedButOrderable(
        ValueTransform chain, PropertyInfo property, string member, List<string> warnings)
    {
        bool denied = property
            .GetCustomAttributes<DwDenyAttribute>(inherit: true)
            .Any(a => (a.Features & PolicyFeature.Order) == PolicyFeature.Order);

        if (!denied && chain.Default is null)
        {
            warnings.Add(
                $"{member}: the value is transformed on output but the field can still be sorted " +
                "on, and sorting runs against the real value. Paging through it ranks the true " +
                "order. Add [DwNoOrder] unless that is intended.");
        }
    }

    /// <summary>Reads the chain a member's attributes describe.</summary>
    private static ValueTransform ChainOn(PropertyInfo property)
    {
        DwGeneralizeAttribute? generalize = property.GetCustomAttribute<DwGeneralizeAttribute>(inherit: true);
        DwMaskAttribute? mask = property.GetCustomAttribute<DwMaskAttribute>(inherit: true);
        DwTruncateAttribute? truncate = property.GetCustomAttribute<DwTruncateAttribute>(inherit: true);
        DwFormatAttribute? format = property.GetCustomAttribute<DwFormatAttribute>(inherit: true);
        DwMutateAttribute? mutate = property.GetCustomAttribute<DwMutateAttribute>(inherit: true);
        DwDefaultAttribute? replacement = property.GetCustomAttribute<DwDefaultAttribute>(inherit: true);

        return new ValueTransform(
            mutate is null ? null : new MutateStage(mutate.Transformer),
            generalize is null
                ? null
                : new GeneralizeStage(generalize.Mode, generalize.Step, generalize.Part, generalize.Decimals),
            format is null ? null : new FormatStage(format.Format),
            mask is null
                ? null
                : new MaskStage(
                    mask.Strategy, mask.KeepStart, mask.KeepEnd, mask.MaskChar, mask.PreserveLength,
                    mask.Pattern, mask.Replacement, mask.Text,
                    tokenScope: mask.TokenScope),
            truncate is null ? null : new TruncateStage(truncate.Length, truncate.Ellipsis),
            replacement is null ? null : new DefaultStage(replacement.Value, replacement.HasValue));
    }
}
