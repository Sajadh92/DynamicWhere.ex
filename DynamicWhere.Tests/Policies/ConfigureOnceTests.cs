using System.Reflection;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Enums;
using DynamicWhere.ex.Policies.Resolution;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DynamicWhere.Tests.Policies
{
    /// <summary>
    /// A second <c>DwPolicy.Configure</c> asking for the posture already in force.
    /// </summary>
    /// <remarks>
    /// An integration suite starts many hosts over one composition root, and each one runs the
    /// registration again. Refusing the second host made every such suite write its own
    /// <c>IsConfigured</c> check, which is a check-then-act two hosts can both pass — so the package
    /// answers it, inside the same lock that does the configuring.
    /// <para>
    /// The posture in this process is whatever configured it first, so every case here builds its
    /// candidate from <c>DwPolicy.Options</c> rather than from a fixed set of values. A case that
    /// expects a refusal changes nothing: the refusal happens before anything is installed.
    /// </para>
    /// </remarks>
    public sealed class ConfigureOnceTests
    {
        public ConfigureOnceTests() => Ensure();

        /// <summary>
        /// Configures the assembly's one posture, which every suite here asks for.
        /// </summary>
        /// <remarks>
        /// Calling it from each test is the feature under test: before 3.3.0 only the first caller
        /// could do this, and the cases below all read what is in force rather than assuming a
        /// posture of their own.
        /// </remarks>
        private static void Ensure() => PolicyBootstrap.Ensure();

        /// <summary>A posture holding exactly what is in force, value by value.</summary>
        private static DwPolicyOptions Copy()
        {
            DwPolicyOptions inForce = DwPolicy.Options;

            DwPolicyOptions copy = new()
            {
                Tier = inForce.Tier,
                DryRun = inForce.DryRun,
                IncludeTraceInResult = inForce.IncludeTraceInResult,
                AuditRefusals = inForce.AuditRefusals,
                RequireFrom = inForce.RequireFrom,
                DefaultOrderAsTiebreak = inForce.DefaultOrderAsTiebreak,
                StoreFailure = inForce.StoreFailure,
                MaxSnapshotAge = inForce.MaxSnapshotAge,
                RefreshInterval = inForce.RefreshInterval
            };

            if (!string.IsNullOrEmpty(inForce.HashSalt))
            {
                copy.HashSalt = inForce.HashSalt;
            }

            copy.Caps.MaxPageSize = inForce.Caps.MaxPageSize;
            copy.Caps.DefaultPageSize = inForce.Caps.DefaultPageSize;
            copy.Caps.MaxConditions = inForce.Caps.MaxConditions;
            copy.Caps.MaxConditionDepth = inForce.Caps.MaxConditionDepth;
            copy.Caps.MaxConditionSets = inForce.Caps.MaxConditionSets;
            copy.Caps.MaxConditionValues = inForce.Caps.MaxConditionValues;
            copy.Caps.MaxAggregates = inForce.Caps.MaxAggregates;
            copy.Caps.MaxOrderFields = inForce.Caps.MaxOrderFields;
            copy.Caps.MaxJoins = inForce.Caps.MaxJoins;
            copy.Caps.AllowManyToManyJoins = inForce.Caps.AllowManyToManyJoins;
            copy.Caps.MaxNavigationDepth = inForce.Caps.MaxNavigationDepth;
            copy.Caps.MaxQueryCost = inForce.Caps.MaxQueryCost;
            copy.Caps.DefaultFieldCost = inForce.Caps.DefaultFieldCost;
            copy.Caps.MaxAuditEvents = inForce.Caps.MaxAuditEvents;
            copy.Caps.SchemaDepth = inForce.Caps.SchemaDepth;
            copy.Caps.SchemaCycleLimit = inForce.Caps.SchemaCycleLimit;
            copy.Caps.MaxSchemaFields = inForce.Caps.MaxSchemaFields;

            if (inForce.Caps.IsMinGroupSizeSet)
            {
                copy.Caps.MinGroupSize = inForce.Caps.MinGroupSize;
            }

            foreach (KeyValuePair<string, DwPageCaps> purpose in inForce.Caps.Purposes)
            {
                copy.Caps.Purposes[purpose.Key] = new DwPageCaps
                {
                    MaxPageSize = purpose.Value.MaxPageSize,
                    DefaultPageSize = purpose.Value.DefaultPageSize
                };
            }

            foreach (KeyValuePair<Type, string> exposed in inForce.Entities.Entities)
            {
                copy.Entities.Expose(exposed.Key, exposed.Value);
            }

            return copy;
        }

        [Fact]
        public void The_same_posture_configured_again_changes_nothing()
        {
            DwPolicyOptions inForce = DwPolicy.Options;

            DwPolicy.Configure(Copy());

            Assert.Same(inForce, DwPolicy.Options);
            Assert.True(DwPolicy.IsConfigured);
        }

        [Fact]
        public void The_posture_handed_to_a_second_call_is_frozen_rather_than_left_settable()
        {
            DwPolicyOptions second = Copy();

            DwPolicy.Configure(second);

            Assert.True(second.IsFrozen);
            Assert.Throws<InvalidOperationException>(() => second.Tier = DwTier.Convenience);
        }

        [Fact]
        public void A_different_tier_is_still_refused()
        {
            DwPolicyOptions different = Copy();

            different.Tier = DwPolicy.Options.Tier == DwTier.Strict ? DwTier.Convenience : DwTier.Strict;

            Refused(different);
        }

        [Fact]
        public void A_different_cap_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.Caps.MaxPageSize = DwPolicy.Options.Caps.MaxPageSize - 1;

            Refused(different);
        }

        [Fact]
        public void Writing_the_group_floor_the_default_already_holds_is_the_same_posture()
        {
            // The floor that applies, not whether somebody wrote it down. The documented appsettings
            // sample writes "MinGroupSize": 5, so a host binding it and a host on the defaults
            // enforce the same floor — and refusing the second is refusing the case this is for.
            DwPolicyOptions different = Copy();

            different.Caps.MinGroupSize = DwPolicy.Options.Caps.MinGroupSize;

            Assert.NotEqual(DwPolicy.Options.Caps.IsMinGroupSizeSet, different.Caps.IsMinGroupSizeSet);
            Assert.Equal(DwPolicy.Options.Caps.MinGroupSize, different.Caps.MinGroupSize);

            DwPolicyOptions inForce = DwPolicy.Options;

            DwPolicy.Configure(different);

            Assert.Same(inForce, DwPolicy.Options);
        }

        [Fact]
        public void Writing_the_trace_flag_the_tier_already_answers_is_the_same_posture()
        {
            // The value that applies, not whether somebody wrote it down. IncludeTraceInResult
            // defaults to the tier's own answer, so a host writing that answer out and a host
            // leaving it null hand a caller the same result.
            DwPolicyOptions different = Copy();

            different.IncludeTraceInResult = DwPolicy.Options.IncludeTraceInResult
                                             ?? DwPolicy.Options.Tier == DwTier.Convenience;

            Assert.NotEqual(DwPolicy.Options.IncludeTraceInResult, different.IncludeTraceInResult);

            DwPolicyOptions inForce = DwPolicy.Options;

            DwPolicy.Configure(different);

            Assert.Same(inForce, DwPolicy.Options);
        }

        [Fact]
        public void A_trace_flag_that_answers_differently_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.IncludeTraceInResult = !(DwPolicy.Options.IncludeTraceInResult
                                               ?? DwPolicy.Options.Tier == DwTier.Convenience);

            Refused(different);
        }

        [Fact]
        public void A_different_group_floor_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.Caps.MinGroupSize = DwPolicy.Options.Caps.MinGroupSize == 7 ? 8 : 7;

            Refused(different);
        }

        [Fact]
        public void A_different_dry_run_flag_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.DryRun = !DwPolicy.Options.DryRun;

            Refused(different);
        }

        [Fact]
        public void A_different_refusal_audit_flag_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.AuditRefusals = !DwPolicy.Options.AuditRefusals;

            Refused(different);
        }

        [Fact]
        public void A_different_tiebreak_flag_is_refused()
        {
            // It changes the order, and so the pages, every guarded caller who sends orders receives.
            DwPolicyOptions different = Copy();

            different.DefaultOrderAsTiebreak = !DwPolicy.Options.DefaultOrderAsTiebreak;

            Refused(different);
        }

        [Fact]
        public void A_different_snapshot_age_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.MaxSnapshotAge = DwPolicy.Options.MaxSnapshotAge + TimeSpan.FromMinutes(1);

            Refused(different);
        }

        [Fact]
        public void A_different_refresh_interval_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.RefreshInterval = DwPolicy.Options.RefreshInterval + TimeSpan.FromSeconds(1);

            Refused(different);
        }

        [Fact]
        public void A_different_store_failure_mode_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.StoreFailure = DwPolicy.Options.StoreFailure == StoreFailureMode.FailClosed
                ? StoreFailureMode.LastKnownGood
                : StoreFailureMode.FailClosed;

            Refused(different);
        }

        [Fact]
        public void A_different_hash_salt_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.HashSalt = new string('s', DwPolicyOptions.MinimumHashSaltLength + 1);

            Refused(different);
        }

        [Fact]
        public void A_catalogue_exposing_one_more_type_is_refused()
        {
            DwPolicyOptions different = Copy();

            different.Entities.Expose<ConfigureOnceOnlyHere>("configure-once-only-here");

            Refused(different);
        }

        [Fact]
        public void A_catalogue_exposing_a_type_under_another_name_is_refused()
        {
            // The floor leg runs this suite alone, where nothing has exposed anything, so the
            // difference has to be made rather than found.
            DwPolicyOptions different = Copy();

            if (DwPolicy.Options.Entities.IsEmpty)
            {
                different.Entities.Expose<ConfigureOnceOnlyHere>("under-one-name");

                Refused(different);

                return;
            }

            KeyValuePair<Type, string> first = DwPolicy.Options.Entities.Entities.First();

            different = new DwPolicyOptions { Tier = DwPolicy.Options.Tier };

            foreach (KeyValuePair<Type, string> exposed in DwPolicy.Options.Entities.Entities)
            {
                different.Entities.Expose(
                    exposed.Key, exposed.Key == first.Key ? $"{exposed.Value}-renamed" : exposed.Value);
            }

            Refused(different);
        }

        [Fact]
        public void One_more_policy_source_is_refused()
        {
            Refused(Copy(), new FakePolicyProvider());
        }

        [Fact]
        public async Task Many_hosts_starting_at_once_all_get_through()
        {
            // The race the package now answers: two hosts reading IsConfigured as false and both
            // configuring. Nothing here takes a lock of its own, which is the point.
            Task[] hosts = Enumerable
                .Range(0, 16)
                .Select(_ => Task.Run(() => DwPolicy.Configure(Copy())))
                .ToArray();

            await Task.WhenAll(hosts);

            Assert.True(DwPolicy.IsConfigured);
        }

        [Fact]
        public void A_second_registration_hands_the_container_the_posture_in_force()
        {
            IServiceCollection services = new ServiceCollection();
            IConfiguration section = new ConfigurationBuilder().Build().GetSection("DynamicWhere:Policies");

            services.AddDwPolicies(section, options =>
            {
                options.Tier = DwPolicy.Options.Tier;
                options.RequireFrom = DwPolicy.Options.RequireFrom;

                foreach (KeyValuePair<Type, string> exposed in DwPolicy.Options.Entities.Entities)
                {
                    options.Entities.Expose(exposed.Key, exposed.Value);
                }
            });

            using ServiceProvider provider = services.BuildServiceProvider();

            Assert.Same(DwPolicy.Options, provider.GetRequiredService<DwPolicyOptions>());
        }

        [Fact]
        public void The_posture_in_force_handed_back_with_a_source_beside_it_is_refused()
        {
            // The instance carries the same values by definition and says nothing about the sources.
            // Answering "same posture" here would drop the source: the resolver is never rebuilt, the
            // source is never consulted, and every rule in it quietly does not apply.
            PolicyResolver before = DwPolicy.Resolver;

            InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(
                () => DwPolicy.Configure(DwPolicy.Options, new FakePolicyProvider()));

            Assert.Contains("already configured", refusal.Message);
            Assert.Same(before, DwPolicy.Resolver);
        }

        [Fact]
        public void The_posture_in_force_handed_back_with_nothing_beside_it_is_the_same_posture()
        {
            DwPolicyOptions inForce = DwPolicy.Options;

            DwPolicy.Configure(inForce);

            Assert.Same(inForce, DwPolicy.Options);
        }

        [Fact]
        public void A_catalogue_answering_to_one_more_name_for_the_same_type_is_refused()
        {
            // Entities reports the last name a type was exposed under; both stay resolvable. Two
            // catalogues reporting the same pairs can still answer differently to an admin request.
            DwPolicyOptions different = Copy();

            if (DwPolicy.Options.Entities.IsEmpty)
            {
                different.Entities.Expose<ConfigureOnceOnlyHere>("only-here");

                Refused(different);

                return;
            }

            KeyValuePair<Type, string> first = DwPolicy.Options.Entities.Entities.First();

            // Exposed again under an extra name, then back under the one in force, so Entities
            // matches pair for pair and only the name map differs.
            different.Entities.Expose(first.Key, $"{first.Value}-also");
            different.Entities.Expose(first.Key, first.Value);

            Assert.Equal(DwPolicy.Options.Entities.Entities.Count, different.Entities.Entities.Count);
            Assert.Equal(first.Value, different.Entities.NameOf(first.Key));

            Refused(different);
        }

        /// <summary>
        /// Every settable value on the posture and on the caps decides whether a second call is the
        /// same posture, and the two that do not are named here on purpose.
        /// </summary>
        /// <remarks>
        /// Written by reflection rather than by hand: a value added to <c>DwPolicyOptions</c> or
        /// <c>DwCaps</c> later and forgotten in the comparison would let a second host run with a
        /// posture it did not ask for, silently, which is the one failure this feature can cause. A
        /// new property fails this test until somebody decides which column it belongs in.
        /// </remarks>
        [Theory]
        [InlineData(typeof(DwPolicyOptions))]
        [InlineData(typeof(DwCaps))]
        public void Every_value_on_the_posture_is_compared(Type declaring)
        {
            // The objects a host builds for itself. A second host builds its own, so comparing them
            // by reference would refuse every second call; they stay as the first call left them.
            HashSet<string> notCompared = new() { nameof(DwPolicyOptions.TokenVault), nameof(DwPolicyOptions.Services) };

            List<string> settable = declaring
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetSetMethod() is not null)
                .Select(property => property.Name)
                .ToList();

            Assert.NotEmpty(settable);

            foreach (string name in settable)
            {
                if (notCompared.Remove(name))
                {
                    continue;
                }

                DwPolicyOptions different = Copy();
                object target = declaring == typeof(DwCaps) ? different.Caps : different;
                PropertyInfo property = declaring.GetProperty(name)!;

                // The trace flag is compared by the value that applies, and it defaults to the
                // tier's own answer, so what proves it is compared is a value answering differently.
                // Writing the default down is the case above.
                object? replacement = name == nameof(DwPolicyOptions.IncludeTraceInResult)
                    ? !(DwPolicy.Options.IncludeTraceInResult ?? DwPolicy.Options.Tier == DwTier.Convenience)
                    : Other(property.GetValue(target), property.PropertyType);

                property.SetValue(target, replacement);

                DwPolicyOptions inForce = DwPolicy.Options;

                Assert.Throws<InvalidOperationException>(() => DwPolicy.Configure(different));
                Assert.Same(inForce, DwPolicy.Options);
            }

            // Both names belong to the posture, so nothing may be left over once it has been walked.
            // A stale exclusion would otherwise sit here hiding a property nobody compares.
            if (declaring == typeof(DwPolicyOptions))
            {
                Assert.Empty(notCompared);
            }
        }

        [Fact]
        public void A_purpose_whose_page_caps_are_the_deployment_ones_is_the_same_posture()
        {
            // Compared by the caps that apply: a purpose writing out the deployment's numbers enforces
            // what no entry enforces.
            DwPolicyOptions same = Copy();

            same.Caps.Purposes["zz-same"] = new DwPageCaps
            {
                MaxPageSize = DwPolicy.Options.Caps.MaxPageSize,
                DefaultPageSize = DwPolicy.Options.Caps.DefaultPageSize == 0 ? null : DwPolicy.Options.Caps.DefaultPageSize
            };

            DwPolicyOptions inForce = DwPolicy.Options;

            DwPolicy.Configure(same);

            Assert.Same(inForce, DwPolicy.Options);
        }

        [Fact]
        public void A_purpose_with_other_page_caps_is_a_different_posture()
        {
            DwPolicyOptions larger = Copy();
            larger.Caps.Purposes["zz-export"] = new DwPageCaps { MaxPageSize = DwPolicy.Options.Caps.MaxPageSize + 1 };

            Refused(larger);

            DwPolicyOptions defaulted = Copy();
            defaulted.Caps.Purposes["zz-export"] = new DwPageCaps { DefaultPageSize = DwPolicy.Options.Caps.DefaultPageSize + 1 };

            Refused(defaulted);
        }

        /// <summary>
        /// Every property of the caps either sets a value the comparison walks above, or is one of the
        /// two named here; and every value a purpose holds is compared.
        /// </summary>
        /// <remarks>
        /// The reflection walk above reads settable properties, and the purposes are a collection with no
        /// setter, so this is what keeps a later collection on the caps from being forgotten the same way.
        /// </remarks>
        [Fact]
        public void Every_page_cap_a_purpose_holds_is_compared()
        {
            List<string> unsettable = typeof(DwCaps)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetSetMethod() is null)
                .Select(property => property.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            Assert.Equal(new[] { nameof(DwCaps.IsMinGroupSizeSet), nameof(DwCaps.Purposes) }, unsettable);

            List<PropertyInfo> held = typeof(DwPageCaps)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetSetMethod() is not null)
                .ToList();

            Assert.NotEmpty(held);

            foreach (PropertyInfo property in held)
            {
                DwPolicyOptions different = Copy();
                DwPageCaps caps = new();

                property.SetValue(caps, 7);
                different.Caps.Purposes["zz-" + property.Name] = caps;

                // Seven differs from both deployment caps the bootstrap posture holds.
                Assert.NotEqual(7, DwPolicy.Options.Caps.MaxPageSize);
                Assert.NotEqual(7, DwPolicy.Options.Caps.DefaultPageSize);

                Refused(different);
            }
        }

        /// <summary>A value of the same type that is not the one held.</summary>
        private static object? Other(object? held, Type type) => type switch
        {
            _ when type == typeof(bool) => !(bool)held!,
            _ when type == typeof(bool?) => held is true ? false : true,
            _ when type == typeof(int) => (int)held! + 1,
            _ when type == typeof(TimeSpan) => (TimeSpan)held! + TimeSpan.FromMinutes(1),
            _ when type == typeof(string) => new string('x', DwPolicyOptions.MinimumHashSaltLength + 2),
            _ when type == typeof(DwTier) => (DwTier)held! == DwTier.Strict ? DwTier.Convenience : DwTier.Strict,
            _ when type == typeof(StoreFailureMode) => (StoreFailureMode)held! == StoreFailureMode.FailClosed
                ? StoreFailureMode.LastKnownGood
                : StoreFailureMode.FailClosed,
            _ => throw new InvalidOperationException(
                $"No second value is defined for {type.Name}. Add one, and decide whether the comparison covers it.")
        };

        private static void Refused(DwPolicyOptions different, params IDwPolicyProvider[] providers)
        {
            DwPolicyOptions inForce = DwPolicy.Options;

            InvalidOperationException refusal =
                Assert.Throws<InvalidOperationException>(() => DwPolicy.Configure(different, providers));

            Assert.Contains("already configured", refusal.Message);
            Assert.Same(inForce, DwPolicy.Options);
        }
    }

    /// <summary>A type nothing else exposes, so exposing it is a difference by itself.</summary>
    public sealed class ConfigureOnceOnlyHere
    {
        public int Id { get; set; }
    }
}
