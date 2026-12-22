<!-- Generated from llms.txt section 34 (part 1 of 2, start with version-history.md) by build/skill/generate.mjs. Do not edit. -->

## 34. Version history, breaking changes and limits

### History

```
3.9.0   Date conditions on a DateTime member work where the column is a timestamp with time zone.
        - New. DwDateOptions.UtcDateTime (bool, false), set in DwDates.Configure or bound from configuration as
          "UtcDateTime". On, a DateTime or DateTime? member is read as a DateTimeOffset member is and compared with
          a DateTime of Kind Utc, which is what Npgsql's default mapping of DateTime requires: without it every
          DataType.DateTime or DataType.Date condition on such a member was refused by the provider. Off, nothing
          changes. Section 6, "Date formats".
        - Fixed. A join source that states no element type is refused with
          JoinSource[<target>]ElementTypeMustBeReferenceType, guarded and unguarded, where it threw
          NullReferenceException or ArgumentNullException.
        - Fixed. A C# DateTime of Kind Local in Values is validated in the same written form the builder reads, so
          validation no longer accepts a value the builder then refuses.
        - Changed, answers only. JoinTarget[<target>]NotFound, JoinAlias[<alias>]MustBeUnique,
          HavingField[<field>]MustExistInAggregateByAliases and
          SummaryOrderField[<field>]MustExistInGroupByFieldsOrAggregateByAliases carry at most the first 256
          characters of the name, then …, with control, format and separator characters and an unpaired surrogate
          escaped. A name within the bound with none of them is answered as before. Section 8.
        - Changed, under a policy. DwTier.Strict answers a join target that holds no rows of a class with
          JoinTargetDenied, as it answers a name that matches nothing, where it answered
          JoinSource[<target>]ElementTypeMustBeReferenceType; the trace reason for an unknown join target is
          escaped as the error is. Section 17.
3.8.0   One endpoint can serve several tables: a request names its root source with From, under the policy of the
        source it names.
        - New. Filter.From, Summary.From and Segment.From (string?), copied by Clone(), and 13 Extension methods on
          IReadOnlyDictionary<string, IQueryable>: From<T> -> IQueryable<T>, and FilterDynamic, ToListDynamic,
          ToListAsyncDynamic, Summary, ToList and ToListAsync for a Filter, a Summary and a Segment, which find the
          root by name and join against the same dictionary. Extension has 61 public methods. Sections 2 and 6.
        - New. sources.ApplyPolicy(context) -> PolicySources, the same 13 under a policy: From<T> returns a guarded
          PolicyQueryable<T>, and no method returns a source by name as a plain query. Section 13.
        - New. DwPolicyOptions.RequireFrom, DefaultFrom and RequireCatalogForFrom, [DwEntity(RefuseFrom = true)],
          PolicySchema.RefusesFrom, PolicyErrorCode.FromSourceDenied (27), and three PolicySimulator.Simulate
          overloads taking IReadOnlyDictionary<string, Type> fromSources. Under Strict an unknown, an unexposed and
          a closed source, and a listed one no request can run on, are refused alike. Sections 12, 13, 14, 23 and 30.
        - New. 3 core error strings: FromMustHasValidSource, FromSource[<from>]NotFound and
          FromSource[<from>]ElementTypeMustBeReferenceType (section 8). The two that carry the name write its
          control, format and line or paragraph separator characters as escapes (section 6). ValidateModel reports
          a DefaultFrom no request could be answered from (section 20).
        - Visible to existing code. A Filter, Summary or Segment written as JSON carries "from", null when unset. A
          class deriving from one of the three that declares a From of its own now hides the inherited member
          (compiler warning CS0108). A typed call ignores From, as it ignored an unknown "from" before.
        - Changed, join targets. PolicyRequired for a joined source that requires a policy carries the JoinBy.Target
          the request wrote as FieldPath, where it carried the joined type's short name (section 13).
        - Changed, join targets under ApplyPolicy. A target that is not an IQueryable<T> of its own row type is
          refused with JoinSource[<target>]ElementTypeMustBeReferenceType, and JoinTargetDenied under Strict, where
          it failed with an ArgumentException naming CLR types. A target that matches nothing is named by at most
          its first 256 characters in JoinTarget[<target>]NotFound and in the trace (sections 8 and 17).
        - No existing signature changes, and no other behaviour does.
3.7.0   Join is an extension method of its own, returning a chain whose Where, Order and Page can name the aliases.
        - New. Extension.Join<T>(JoinBy, joinSources) and Join<T>(List<JoinBy>, joinSources) -> JoinedQuery<T>, and
          PolicyQueryable<T>.Join -> PolicyJoinedQuery<T>, each run as the Filter or Summary carrying the same Joins.
          Sections 6 and 13.
        - New. 3 core error strings: JoinSource[<target>]MustBeOneQuery, JoinedQueryTakesNoClauseAfterPage,
          JoinedQueryTakesJoinsThroughJoin (section 8).
        - No existing signature or behaviour changes.
3.6.0   Filter and Summary can join sources that share no navigation, under the policy of every source they join.
        - New. Filter.Joins and Summary.Joins, a List<JoinBy> (Sort, Type, Target, Alias, On), with JoinCondition
          (LeftField, RightField) and JoinType (Inner=0, Left=1); 18 new Extension overloads and their
          PolicyQueryable<T> mirrors taking IReadOnlyDictionary<string, IQueryable> joinSources. Sections 2, 3 and 6.
        - New. 17 core error strings for a malformed join or a host's sources (section 8).
        - New. PolicyFeature.Join (64), [DwNoJoin], PolicySchemaField.CanJoin, DwCaps.MaxJoins (5) and
          DwCaps.AllowManyToManyJoins (false), PolicyErrorCode.FieldDeniedForJoin (24), JoinTargetDenied (25) and JoinsRefused (26),
          [DwEntity(RefuseJoins = true)], PolicySchema.RefusesJoins, and PolicySimulator.Simulate overloads taking IReadOnlyDictionary<string, Type> joinTargets. A join key needs
          Join, Where with Equal and an untransformed Select; a key repeating on both sides is refused; the group
          floor counts distinct records of each source; DefaultOrderAsTiebreak covers the rows a join repeats.
          Sections 6, 12, 14, 15, 19 and 30.
        - Behaviour change. PolicyFeature.All is 127, not 63. [DwDenied] and a rule stored as All cover Join. An
          assembly compiled against 3.5.0 that names PolicyFeature.All means the first six until it is recompiled, a
          rule stored as the six names stays those six, and a process on 3.5.0 sharing a store refuses a rule naming
          Join. An explanation lists seven features.
        - Behaviour change. A request carrying joins to a method without joinSources is refused with
          JoinSourcesRequiredWhenJoinsAreSpecified; the property used to be unknown and ignored.
        - Behaviour change. An AggregateBy.Alias or a member named like one of the parser's operators (and, or, not, mod,
          eq, ...) is refused with AggregationMustHasValidAlias or FieldPath[<path>]StartsWithReservedName, where
          ParseException escaped. Sections 5, 6 and 8.
        - Fixed. A member or an alias called Item can be a column of SelectDynamic, FilterDynamic, ToListDynamic and a
          Summary against a database; each threw AmbiguousMatchException.
        - Fixed. New aliases no longer take memory for good: past 1,000 sets of them a request runs under fixed names and
          its rows come back under the caller's, readable through dynamic, by index and as JSON but not by reflection.
          Section 6.
        - Fixed. A value beneath an absent navigation is null wherever it is read: as a group key, in Minimum, Maximum,
          Average, FirstOrDefault and LastOrDefault, and in a projection inside a collection, against a database; and in
          every clause over rows in memory. Most of these threw. Sections 5 and 6.
        - Fixed. Two group fields ending in the same name group together; they threw.
        - Behaviour change. Two result columns of one name are refused, where one was lost without a word.
3.5.0   A row type can refuse a caller's projection inside the policy gate, where the refusal is traced and audited;
        the case-insensitive pattern operators can match by ILIKE on PostgreSQL, so a trigram index serves them; a
        type's default order can end a caller's orders as a tiebreak, so paging is total; and a summary with no
        grouping is refused as a malformed request rather than failing as a server error.
        - Behaviour change. A Summary whose GroupBy is null is refused with LogicException
          GroupByMustHasAtLeastOneField (ErrorCode.GroupByMustHaveFields), the refusal an empty grouping always had,
          by ToList and ToListAsync with a Summary and the composable Summary, guarded or not, before anything reads
          the request: it is the first check of the walk that refuses a null list entry, which runs ahead of
          validation and, under ApplyPolicy, at the top of the sanitizer. It used to reach validation and leave as
          ArgumentNullException (parameter "GroupBy"), which a host answers as a server error, for a body that only
          left out "groupBy". Under a policy it is a LogicException, not a PolicyException, so AuditRefusals does not
          record it, as it records no other malformed request. PolicySimulator.Simulate with such a summary throws the
          same LogicException, where it reported a summary that would run. A null argument to Group, guarded or not,
          is still ArgumentNullException for groupBy: Group takes the grouping itself, so it is a bad call. A
          ConditionSet whose ConditionGroup is null is still ArgumentNullException. This replaces the 3.3.0 statement
          that a null Summary.GroupBy is still an ArgumentNullException. Sections 7 and 8.
        - New. [DwEntity(RefuseSelects = true)] refuses a non-empty Selects for a type meant to be read whole, such as
          a read-only projection, where a partial row would report defaults for every member the caller did not name:
          PolicyException with the new PolicyErrorCode.SelectsRefused (23), FieldPath "*", Feature Select and
          SourceOrigin "DwEntityAttribute(RefuseSelects = true)". The refusal is the gate's own, so it is traced,
          audited when AuditRefusals is on (FieldPath "*", ErrorCode SelectsRefused) and reported by the simulator and
          POST /simulate, which a host refusing the list in its endpoint could never do. The names are gated first:
          under Strict a name the caller may not select, or one that matches nothing, is still FieldDeniedForSelect
          (FieldDeniedForSegment in a segment) and audited under its own path; a list whose every name was dropped is
          still AllSelectsDenied; only a list of selectable names reaches SelectsRefused. Both tiers refuse, since
          dropping the list would hand back whole rows the caller did not ask for, and a dry run records a Denied
          decision on "*" for Select and runs the projection as written. It covers the Filter terminals, ToListAsync
          with a Segment, the composable Filter, FilterDynamic, Select and SelectDynamic, and the simulator. A null or
          empty Selects and the projection the policy synthesizes to withhold denied fields never raise it. An
          unguarded query never reads the flag, so PolicyModelValidator warns when it stands without RequirePolicy,
          and a [DwEntity] on a derived type replaces the base type's. PolicySchema.RefusesSelects (bool, init),
          refusesSelects in POST /schema, says it once for the entity; PolicySchemaField.CanSelect keeps meaning
          whether the field's value comes back. Sections 13, 14, 20, 23, 29 and 30.
        - New. DwText.Configure(o => o.CaseInsensitive = TextMatching.ILike), or "DynamicWhere": { "Text":
          { "CaseInsensitive": "ILike" } } through DwTextOptions.Bind, compiles IContains, INotContains, IStartsWith,
          INotStartsWith, IEndsWith and INotEndsWith to column ILIKE pattern ESCAPE '\' through Npgsql's
          EF.Functions.ILike, which a pg_trgm GIN or GiST index on the column can serve where lower(column) LIKE
          cannot. The predicate the library parsed is rewritten after Where(Condition) and Where(ConditionGroup), so
          the predicate text is unchanged and getQueryString shows the ILIKE SQL; a backslash, % and _ in a value are
          escaped with a backslash, so it still matches as text; a negation keeps its NOT and the null guard stays.
          IEqual, INotEqual, IIn and INotIn stay lower(column) = value, which an index on lower(column) serves, and
          HAVING stays lowered. Only a query EF Core's own provider translates is rewritten, so LINQ to objects, the
          IEnumerable overloads and a provider wrapping EF Core's keep lowering; but every EF Core query in the
          process is, so a process that also queries another database through EF Core must not choose it: there the
          query fails translation with InvalidOperationException. Configure finds NpgsqlDbFunctionsExtensions.ILike by
          name and throws InvalidOperationException when Npgsql.EntityFrameworkCore.PostgreSQL cannot be loaded, so a
          deployment without it refuses to start; an undefined value is ArgumentException; a second Configure with
          the same choice does nothing and a different one throws InvalidOperationException; Bind refuses an unknown
          key, a value it cannot read and a single value where the section belongs. Against PostgreSQL 16 it returns
          the same rows as lowering for all six operators over ASCII values carrying %, _, \ and quotes. New public
          types: TextMatching (DynamicWhere.ex.Enums), DwText and DwTextOptions (DynamicWhere.ex.Source). The
          default, TextMatching.Lower, is unchanged. Sections 1, 3, 4 and 11.
        - New. [DwEntity(DefaultOrderAsTiebreak = true)], or DwPolicyOptions.DefaultOrderAsTiebreak for every type that
          declares a DefaultOrder, ends a guarded caller's orders with every default field the caller did not name,
          in its declared direction, after the caller's last Sort, so rows tied on the caller's fields (a status, a
          shared timestamp) keep one order from page to page instead of one row showing on two pages and another on
          none. A field the caller names keeps the caller's place and direction; a field this caller may not order by
          is left out and recorded, and in a Segment so is one the caller may not use there; an audited field is
          recorded once. It covers the Filter terminals, ToListAsync with a Segment, the composable Filter,
          FilterDynamic and Order, and the simulator; a projection hiding a default field, one composed on the handle,
          and a Summary never take it. A caller whose orders were all dropped under Convenience gets the whole
          default. The order is total only when the default ends with a unique field. The option is off by default,
          freezes with the posture, binds from DefaultOrderAsTiebreak, and is compared by a second Configure;
          ValidateModel warns when the attribute is set on a type with no usable DefaultOrder. Sections 12, 13 and 20.
3.4.0   Page caps per declared purpose; the parts of a struct, a nullable one's included, policed as the struct is,
        and a transform on a struct's member applied; a path through a member a constructor builds refused under
        Strict rather than failing in the provider; and a typed selection through a struct, or beneath a collection of
        them, that carries what it names and nothing beside it.
        - New. DwCaps.Purposes, a DwPurposeCaps (IDictionary<string, DwPageCaps>), gives a declared purpose page caps
          of its own: DwPageCaps.MaxPageSize and DefaultPageSize, each an int? whose null takes the deployment's
          cap. MaxPageSize and DefaultPageSize bound what one response carries and are set for screens; an export
          or a report read the same rows under the same field policy and was held to the same page, so it stopped
          at the first page or walked the rest one page at a time, a statement and a count per page and no single
          snapshot. A query runs under a purpose's caps when its DwPolicyContext.Purpose names that purpose,
          trimmed and compared without regard to letter case as a purpose-bound rule is; a context naming no
          purpose, or one no entry names, runs under the deployment's caps. A value set is at least 1
          (ArgumentOutOfRangeException), so no purpose can switch a bound off, and the default page a purpose runs
          under is bounded by the maximum it runs under. Only the two page caps are replaced. A page above the purpose's maximum is
          refused with CapExceeded, in both tiers, never trimmed, wherever a guarded call takes a page: the Filter
          terminals, a Summary's page, a Segment's page and the composable Page. Any name and as many as a
          deployment has; several names may share one DwPageCaps; a null or blank name → ArgumentException, a null
          value → ArgumentNullException, and TryGetValue and ContainsKey answer false for one. It binds from
          Caps:Purposes:<name>:MaxPageSize and :DefaultPageSize, where any other key refuses to start; it freezes
          with the posture, each DwPageCaps it holds included; and a second Configure compares purposes by the
          caps that apply. The purpose is the host's statement, never the caller's: a request that could name its
          own purpose could name its own caps. Section 12.
        - Behaviour change. DwPolicyContext.Purpose is stored trimmed, and a null, empty or blank value as null. A
          rule's purpose was already trimmed where the rule is built, so " export " on a context now matches a
          purpose-bound rule for export, which it used to miss, and means to a rule what it means to a purpose's
          page caps.
        - Security fix and behaviour change. A path beneath a member whose type is an application's own struct, or
          a collection of them, takes that member's policy, as a path beneath a framework-typed member has since
          3.3.0. A struct is a value, not a navigation: with [DwDenied] on an Iban struct, Iban.Number was filtered
          on (a test for a guessed value), sorted by, grouped by with its values as the group keys and handed back
          by a dynamic projection, under Strict. Taken from the struct member, from every provider: its denials,
          its operators (intersected with the path's own), its cost and its audit; not its alias, required filter,
          forced scope or descriptive facts, which come from the path's own member. The path's own attributes still
          apply beside the struct member's, and precedence decides as usual: a rule allowing Soft.Number replaces
          an overridable deny on Soft, and no rule replaces a sealed [DwDenied] on the struct. Every struct on the
          path decides it (Card.Inner.Ar), a struct inside a class navigation counts (Owner.Name.Ar), and the class
          itself does not: a denial of Customer still denies only that path. A transformed struct member refuses
          Select, Group and Aggregate on its parts. Past the walk's depth the attributes of each struct the path
          passes through are read directly. Explain names the struct member's attribute, and the schema reports
          the parts with its denials. A nullable struct's parts are covered by the next bullet. Both tiers; present
          in 3.3.0 and earlier.
        - Security fix. A member of a nullable struct is policed as the policy names it. A query reaches a member of
          an Iban? through the nullable, Iban.Value.Number, while the attribute walk, the transforms and the
          fragments name it Iban.Number, so a lookup by the query's spelling matched none of them: a [DwDenied] on
          the nullable member or on a member of the struct did not stop a filter, a sort, a grouping key or a
          selection of that member, Iban.HasValue was open, and a mask on a member of the struct was not applied
          when a selection named it through Value, as a result column or as a group key. Present since the policy
          layer shipped in 3.0.0; this release's typed selection change had widened it to the typed terminal before
          release. A Value after a nullable struct of the application's is dropped now wherever the policy reads a
          path — the resolver, the outbound walk, the summary's key and aggregate transforms, the group floor and
          the past-depth transforms — so Iban.Value.Number is decided as Iban.Number and Iban.Value as Iban; a
          nullable's own members, HasValue included, are read as the nullable member; and the walk steps through
          Value on a dynamic projection's generated row. A framework nullable, Salary.Value, is unchanged. Resolve
          and Explain report the path as the policy names it. Section 14.
        - Behaviour change. Under Strict outside a dry run, a filter, an order, a grouping key, an aggregated field
          or a segment condition naming a path through a member the projection builds by calling an application
          type's constructor with arguments is refused as an unknown name is (the clause's FieldDeniedFor* code,
          FieldPath "*"), where EF Core threw "could not be translated" and the caller saw a five-hundred. EF Core
          follows a member only through an initializer's binding: new LocalizedText(t.NameAr, t.NameEn).Ar cannot
          be translated, and new LocalizedText { Ar = t.NameAr, En = t.NameEn }.Ar is the column. A row built by its
          own constructor has every member a clause names refused, and so is a clause on the constructed member
          itself; a member an initializer beside the constructor binds stays usable; a constructor in either
          branch of a conditional refuses what that branch leaves unbound. Left alone: an anonymous type, the framework's own types, a collection, a type the model stores
          as a column, a projection with no EF Core entity behind it, a provider that is not EF Core's own, rows in
          memory, Convenience and a dry run. A selection through such a member still works. This replaces the
          3.3.0 statement that such a projection has no member refused. Section 17.
        - Fix. A typed selection through a struct returns its values. Select(List<string>), and a Filter's or a
          Segment's Selects on the typed terminals, skipped every value-typed member a path went beneath, so
          Select(["Name.Ar"]) over a LocalizedText struct returned the struct's default, an empty name, with
          nothing refused, guarded or not. An application's own struct is built member by member now, as a class
          navigation is: the row carries what was named and nothing beside it, nested structs are built level by
          level, a collection inside one is carried, and a nullable struct is named through Value and built where
          it has one. Still unbound: a class navigation inside a struct, a struct in which nothing named can be set,
          and a path beneath a framework-typed member (Born.Year), which a typed row cannot hold apart from the
          date; the dynamic terminals carry that as it is named. Section 6.
        - Behaviour change. A guarded selection through a struct carries only what was named. The gate added the
          key (Id) of every node a selected path passes through, since the builder adds a class's key, and read a
          struct as one: DeniedBy.Value.Why came back with the struct's Id beside it, typed and dynamic, and a
          struct whose Id is denied had a selection of its other members refused and was left out of a
          synthesized projection. Neither builder adds a struct's key, so the gate adds and gates a class's key
          only. Section 17.
        - Security fix. A typed selection beneath a collection of structs carries only what it names. The typed
          projection bound every collection of values whole, so Pairs.Shown over a List<Pair> handed back each
          element whole, a [DwDenied] member included, in both tiers, while the policy had approved only
          Pairs.Shown. Selecting Pairs whole was, and is, refused when an element member is denied, and the dynamic
          terminals were never affected: they project Pairs.Select(v => new(v.Shown)). Each element of a
          collection of an application's own structs is built member by member now,
          Pairs.Select(v => new Pair { Shown = v.Shown }).ToList(), into a List<T>, any member type a List<T> can
          be assigned to, or a T[]. A null collection stays null; a collection of nullable structs, one of another
          shape, and an element in which nothing named can be set are left unbound, carrying nothing rather than
          everything; a collection of scalars is still bound whole. It works on EF Core where the projection reads
          the list from a query, and in memory. Behaviour change beside it: a typed selection beneath a list a
          projection builds with a collection initializer now fails on EF Core as the dynamic one always did
          (limits, below). Present since the policy layer shipped in 3.0.0. Section 6.
        - Fix. A projection the policy synthesizes for a request with no Selects narrows a member holding an
          application's own struct that has a denied member, held directly or in a list, any type a list can be
          assigned to, or an array, as it narrows a class: the allowed members come back and the denied one does
          not. The gate read a struct as a type the core could not build and left it out whole ("left out whole:
          the core cannot build '…', which it narrows into"), so its allowed members came back empty. A nullable
          struct, or structs in a collection of another shape, are still left out whole. Section 17.
        - Security fix and behaviour change. A transform declared on a member of an application's own struct is
          applied. The outbound walk read the struct as a boxed copy and the compiled setter unboxed a second copy
          to write into, so [DwMask] (Hash and Tokenize included), [DwGeneralize], [DwFormat], [DwTruncate],
          [DwDefault] and [DwMutate] on a struct's member landed on a temporary and the stored value was emitted: in
          both tiers, from rows in memory and from EF Core, typed and dynamic, whether the struct came back in a
          whole row or was selected whole. A class member was never affected, nor a dynamic selection of a path
          beneath the struct, which builds an object of its own. The setter writes into the box in
          place now, and both passes of the walk write each changed struct back where it was read from, innermost
          first: into the member that held it, into its position in a list or an array, or into the outer struct
          that held it. A member the policy names is transformed once, by the pass along its path. Fail-closed: a
          changed struct that cannot be written back — held by a member with no setter, in a collection that
          cannot be written by position such as a HashSet, or as a dictionary's value — fails the query with
          InvalidOperationException rather than emit the stored value. Present since the policy layer shipped in
          3.0.0. Section 18.
        - Behaviour change. Bind reports a value a property refuses — a cap below 1, a purpose's page cap below 1, a
          hash salt too short, a snapshot age or refresh interval that is not positive — as the
          InvalidOperationException it documents, with the property's own exception as InnerException however
          deep the binder wrapped it. The binder calls each setter by reflection, so such a value arrived as a
          TargetInvocationException. Section 12.
        - Docs. A filter on a whole struct-typed member throws InvalidOperationException from the builder,
          guarded or not (section 11, trap 17).
3.3.0   A second host may configure the same posture, a path the query cannot compute is refused rather than run,
        a path or a member the attribute walk cannot name is still policed, a malformed request is refused as one
        rather than reaching the caller as a server error, a token vault can hold a key, and Clone is public on
        Filter, Segment and Summary.
        - New. DwPolicy.Configure, and AddDwPolicies with it, take a second call asking for the posture already in
          force and do nothing. A different posture still throws. The check is inside the lock that configures, so a
          caller needs no IsConfigured check of its own — that check is a check-then-act two hosts can both pass.
          Compared: tier, DryRun, IncludeTraceInResult, AuditRefusals, HashSalt, StoreFailure, MaxSnapshotAge,
          RefreshInterval, every cap value, the exposed catalogue with every name it answers to and the name each
          type is reported under, and the provider types in order. The group floor and the tier's own answer for
          IncludeTraceInResult are compared by the value that applies, not by whether somebody wrote them down;
          every other cap is compared as written.
          Not compared and not replaced: TokenVault, Services and the provider instances, so a second host runs with
          the first host's vault, container and rule stores. AddDwPolicies registers the posture in force rather than
          the instance it built.
        - Behaviour change. Under Strict outside a dry run, a path that exists on the type and names no value the
          query can compute — LocalizedText.IsEmpty over two columns, an unmapped getter on the entity — is refused
          as an unknown name is, in every clause the database has to compute, where the provider used to throw and
          the caller saw a five-hundred. Selects is not one of them: EF Core evaluates the last projection on the
          client. Refused only where the producible members are known: the queried type's own model, and the
          initializers of a projection EF Core ran before ApplyPolicy, including a member it copies from the entity.
          Rows in memory, a framework member such as Length or Year, anything beneath a column, a query a provider
          in front of EF Core translates — an expression expander, a decompiler — Convenience and a dry run are
          unchanged. The refusal raises no [DwAudit] event, as an unknown name raises none; AuditRefusals and the
          trace record it. A simulation has no source, so PolicySimulator and /simulate cannot refuse such a path.
        - Behaviour change. LastTrace is assigned before a request is sanitized, so a refused request leaves its own
          trace readable instead of the previous request's.
        - Security fix and behaviour change. Under Strict outside a dry run, four refusals that named a field name
          the clause instead. AmbiguousFieldName said the caller's name matched more than one field, and so at
          least one; it is refused as an unknown name is now, with the trace keeping the ambiguity.
          AmbiguousGroupKey reported the column behind the caller's alias and an origin saying its values are
          transformed; TransformRequiresMaterialization listed every transformed column on the type;
          MissingHashSalt and MissingTokenVault named the masked field a deployment had not configured for. The
          three report "*" and no origin, and TransformRequiresMaterialization keeps an origin that names the
          method rather than a field. Convenience and a dry run, either switch, are unchanged.
        - Behaviour change and security fix. Under Strict outside a dry run, a query exhausting the audit buffer is
          refused with the clause's own field refusal rather than with CapExceeded and an origin naming the cap. An
          unknown name is never audited, so the two answers told a caller which names are real and audited.
          Convenience and a dry run are unchanged.
        - New. Clone() is public on Filter, Segment and Summary. A deep copy: the condition tree, the projection list,
          each order, the page, and a summary's GroupBy and Having. Every node is new; a condition's values are the
          caller's own objects, in a new list.
        - Security fix and behaviour change. A path the attribute walk cannot name takes the policy of the
          member it reads. The pipeline validates, and a provider translates, a path continuing beneath a member
          whose type the framework declares: Salary.Value and Salary.HasValue on a decimal?, Secret.Length on a
          string, Born.Year and Born.Date.Year on a DateTime, Bag.Count on a dictionary, Lines.Count on an
          application's own collection class (the collection's own member, not an element's). No attribute can
          be placed there and no fragment named such a path, so it resolved as allowed: a [DwDenied] decimal?
          was filtered on, sorted by, grouped by with its values as the group keys, aggregated
          (MAX(Salary.Value)) and handed back by a dynamic projection, under Strict; a transformed member gave
          its stored value the same way; a [DwAudit] member was read with nothing recorded; a [DwCost] member
          cost the default; and a [DwOperators] restriction did not hold. Such a path now takes every fragment
          of the member it reads, whichever provider supplied it, an attribute and a store rule on Salary alike:
          the deny effects per feature, the operator restriction (intersected), the cost weight and the audited
          features. It does not take what is said to the caller about the member: the alias, the required filter
          ([DwRequireWhere] on TenantId is not satisfied by a filter on TenantId.Value), the forced scope, and
          the descriptive facts (label, description, group, order, allowed values). A rule naming the sub-path
          itself still applies alongside. One feature is one feature: [DwNoWhere] Born refuses WHERE Born.Year
          and still allows GROUP BY Born.Year, and a member nothing denies is read beneath exactly as before, so
          Name.Length still runs. A member only a subtype of the navigated type declares is not such a path:
          Zone.Parent, where a subclass of Zone's type declares Parent, is decided by the fragments naming it,
          so a grant of Zone under a "*" deny does not grant it. Both tiers; present in 3.2.0 and earlier.
        - Security fix and behaviour change. Past the attribute walk's depth, the member at the end of the path
          is read directly. Caps.MaxNavigationDepth defaults to 4, the depth the walk reads to, and can be
          raised; a request naming five or more segments then reached what no attribute fragment covered, and a
          [DwDenied] member at segment five was filtered on, grouped by and returned, under Strict. Its
          attributes are read now: the deny family, [DwOperators], the transform stages, [DwCost], [DwAudit],
          [DwDescribe] and allowed values. What is declared about the queried entity itself is not read there,
          as it is not around a cycle: [DwAlias], [DwRequireWhere], [DwForceWhere]. Only a resolver that reads
          attributes does this, which every resolver DwPolicy.Configure builds does. Default configuration was
          never exposed to this one.
        - Behaviour change. Beneath a transformed member there is no member to apply the chain to, Bonus.Value
          being a decimal where Bonus is what is rounded, so Select, Group and Aggregate on such a path are
          refused: FieldDeniedForSelect, FieldDeniedForGroup and FieldDeniedForAggregate, with a Selects entry
          dropped under Convenience as any field denied for Select is. A transformed member past the walk is
          itself a member, so it comes back transformed where a row carries it, a typed projection and a
          generated row alike: the chains of the members a projection names past the walk are handed to the
          outbound walk beside the type's own list. Only Group and Aggregate are refused there, because a
          summary's own transform finds a generated row's columns by the type's list, which stops at four
          segments. Refusing Select there instead made the projection gate read a masked column five segments
          down an Include chain as a denial and leave the whole included navigation out rather than mask the
          column. Where and Order follow the member's own decision and run on stored values, as they do along a
          named path.
        - Security fix. A transform the outbound walk reached no path to is applied to the rows themselves. That
          walk transformed along the paths the policy names, the declared types four segments deep, and a value
          sitting elsewhere in the materialized rows came back exactly as stored: a [DwMask] member five
          segments down an included or in-memory graph (B.C.D.E.Card, while B.C.D.Pin four segments down was
          masked), a masked member only a subtype of the row's type declares (Dog.Chip on rows typed Animal, in
          memory or in a TPH hierarchy), a masked member of an object a dictionary holds, and the far side of a
          cycle, with no Selects, with a navigation named whole in Selects, and in a dynamic projection holding
          a real object, at the default caps, under Strict. The rows are walked by run-time type as well now,
          and a member that declares a transform attribute and was not transformed along a named path is
          transformed by its own attributes, exactly once: an object reached both ways is not transformed twice.
          Only members that declare a transform or can lead to one are read, so a navigation whose type can
          reach neither a transform nor an audit for Select is never touched and a lazy loader behind it is not
          woken, and a model that declares neither anywhere pays for no second pass. A transformed member with
          no setter fails the query with InvalidOperationException, as one along a named path does; the trace
          records the path with its stages and the note
          "(declared on the member; no path of the policy names it)"; no rule can speak to such a
          member, since no path names it; a resolver built over no AttributePolicyProvider reads no attribute
          here either; and it runs in a dry run, as transforms always have. Default configuration, both tiers.
          Still a limit: a member typed object, or a collection that is not generic, says nothing about what it
          holds and is not read into.
        - Security fix. The attribute walk returned at its depth limit with the type still marked as being
          inside it, so a type first met at the fourth segment read as a cycle wherever it was met again in the
          same walk, and what a cycle leaves out, [DwForceWhere], [DwRequireWhere] and [DwAlias], was left out
          of a shorter path reaching that type directly. Which of two members was declared first decided whether
          a forced tenant scope on a navigated type applied. The scope, the requirement and the alias now apply
          on every path within four segments that is not around a cycle, as documented. A query that ran
          unscoped is scoped, and a required filter may now be demanded.
        - Fix. The page offset, (PageNumber - 1) * PageSize, was worked out in 32 bits and wrapped for a large
          enough page number: a negative offset is an error on SQL Server and PostgreSQL, so the request became
          a five-hundred, and the first page again on SQLite and in memory, so a page far past the last row
          returned rows. It is worked out in 64 bits and held to int.MaxValue now, in Page and in the three
          summary methods, guarded or not. A page past the last row is an empty page however far past it is,
          as it always was for a page number that did not wrap. The policy layer caps PageSize (MaxPageSize) and
          never PageNumber, so a guarded query took the same path.
        - Security fix. The ASP.NET Core audit middleware drained a request's events with the request's own
          abort token, so a client that closed the connection, as the rows arrived or the moment they had,
          cancelled the write that follows the response: the sink threw, the middleware logged it, and the
          events went with the context, an audited read with nothing written down. The drain has a budget of its
          own now, thirty seconds, which the caller cannot cancel and a hung sink cannot outlast.
        - Fix. RedisPolicyStore.UpsertAsync and DeleteAsync commit conditionally on the rule's owner entry.
          Where a rule lives is read before the transaction that moves or deletes it, so two writers of one rule
          could read the same answer: the slower one cleaned up after a copy the faster had already moved and
          left that writer's copy behind, a rule applying to a caller nobody any longer wrote it for, with no
          owner entry to find it by. The writer that loses the race gets the InvalidOperationException a failed
          commit always raised, whose message now says another writer moved or removed the same rule and to
          write it again, and should retry.
        - Fix. DynamicWhere.ex names Microsoft.Extensions.Caching.Memory 6.0.2, the version patched for
          CVE-2024-43483 (GHSA-qj66-m88j-hmgj). EF Core 6.0.22 asks for 6.0.1 or later and 6.0.1 is the last
          version open to it, so a host on the EF Core 6 floor resolved a vulnerable version through all four
          packages. A host on EF Core 8 or later already resolves a newer one and sees no change.
        - Fix. A guarded Summary whose Having carried "conditions": null or "subConditionGroups": null failed
          with a NullReferenceException wherever the group floor is on, Caps.MinGroupSize of 2 or more, which
          the default of 5 is, although the same summary ran unguarded. A request body sending either overwrites
          the list's initializer, and the floor's own walk over Having, which looks for its reserved alias, was
          the one reader in the gate that did not check. It runs now, and the floor still applies.
        - Performance. A property lookup takes no lock and allocates nothing on a hit. Every lookup of every
          query, several per field, locked and copied the cache configuration, allocated an input object for the
          tracking call and built a closure whether or not the entry was cached, and under LRU, the default,
          wrote the entry's last-access time on every read. One million lookups of one cached member went from
          152 ms to 35 ms on one thread and from 2697 ms to 108 ms on eight, and from 167 MB allocated to 22 MB.
          A last-access time is refreshed once it is a second old instead (section 33); GetCacheConfigOptions()
          still returns a copy.
        - Security fix and behaviour change. SelectDynamic, Group, FilterDynamic and Summary on the guarded
          handle hand back a query for the caller to run, which the library never sees materialized, so they are
          refused with TransformRequiresMaterialization on a type whose values are transformed on the way out.
          Whether a type is one was read from the paths the policy names, so a type whose only transforms sit
          off them, on a member only a subtype declares, five segments down, or on an object a dictionary holds,
          was handed the query and its rows came back exactly as stored: the same gap the outbound walk's second
          pass closed for the terminals, one method call away from them. The refusal asks what a row of the type
          can hold as well, any transform attribute anywhere in what the type can reach, read only by a resolver
          that reads attributes. With no named column to list it names the clause, FieldPath "*", in both tiers,
          where under Convenience it otherwise lists the transformed columns. A type nothing transforms anywhere
          still gets its query.
        - Security fix and behaviour change. [DwAudit] records a member no path of the policy names, once the
          rows show it. The gate records a use by path, before the query runs, and a member only a subtype of
          the row's type declares, or one past the four segments the attribute walk reads, has no path it could
          ask about: handed back inside a row returned whole or a navigation kept whole, it was read with
          nothing written down. The outbound walk's second pass reports each audited member it meets where no
          path names it, and the terminal records it: one DwAuditEvent per path per query, not per row, Feature
          Select, Effect Mask where the member is transformed as well and Allow otherwise, EntityType the
          queried type's full name, and FieldPath the path through the rows. Only a member its own [DwAudit]
          audits for Select, and only where the projection carries it, since a member the projection left out is
          not a read. A member the declared types hold within four segments is the gate's and is left to it, and
          so is a path the projection spells out however long it is, so neither is recorded twice. At
          Caps.MaxAuditEvents it fails closed as the gate does and the rows are withheld: under Strict outside a
          dry run the clause's own refusal with FieldPath "*", FieldDeniedForSegment inside a segment, and
          CapExceeded otherwise. Recorded in a dry run too, read only by a resolver that reads attributes, and a
          model that declares neither an audit for Select nor a transform anywhere pays for no second pass.
          Default configuration, both tiers; a deployment already running the control sees more events for such
          models.
        - Docs. DwEntity(DefaultOrder)'s remarks said a projected query takes no default; it has since 3.2.0. The
          aggregation sections now lead with Caps.MinGroupSize shipping on at 5.
        - Fix and behaviour change. A DataType.Number value is read as the expression parser reads it, not as the
          host's culture does. The builder writes a number into the expression unquoted, exactly as sent, while
          validation checked it with byte/short/int/long/float/double/decimal TryParse in the host's culture, and
          the two disagreed: "1,000", "5-", "+5", ".5", "5.", "-.5", "1.e5", "NaN", "Infinity", "-Infinity" and an
          integer past UInt64, or below Int64 when negative, all passed validation and then threw the parser's own
          ParseException, which a host maps to a server error; "1,5" passed on a de-DE host and was refused on an
          en-US one; and "NaN" and "Infinity" were written into the expression as identifiers, so on a type with a
          member of that name the condition compared two columns. A value is read in two steps now. First the
          parser's own grammar, in the invariant culture and ASCII digits only: optional white space, an optional
          minus, digits, an optional fraction with a digit on both sides of the point, an optional exponent; an
          integer must fit UInt64, or Int64 when negative, and a real has no bound. Then, in a WHERE condition and
          for the operators that write the value into a comparison, whether the literal compares with the member the
          condition names — the parser itself is asked, against the member's declared type, a collection at the end
          of the path standing for itself. Refused there, where the parser used to throw: a literal written with a
          point and no exponent on a nullable integral member, an exponent form or a real longer than a decimal
          holds on a decimal, an integer above Int64.MaxValue on a signed integral member, a negative number on
          ulong, any number on a string, bool, Guid, DateTime or char member or on a collection of simple values,
          and a nullable enum under an ordering operator. A HAVING condition reads the grammar and stops, since an
          alias has no member type to ask about. Every refusal is a LogicException with InvalidFormat, the same in
          both tiers under a policy, where the gate still answers first. Nothing that ran before is refused now:
          every value refused is one the parser refused. Section 4.
        - Fix and behaviour change. A null entry in a request's list is a malformed request, refused as one. A body
          can say "conditions": [null], "subConditionGroups": [null], "conditionSets": [null], "orders": [null],
          "aggregateBy": [null] or "selects": [null]. Nothing read a list expecting that, so the null surfaced
          wherever it was first touched: a NullReferenceException from the sort-order check, from the ordering, or,
          under a policy, from the copy the sanitizer takes before it reads anything, and an ArgumentNullException
          from the name lookup — a server error for a request that was simply malformed. Every method that takes a
          shape walks its lists before anything else reads them now, with or without a policy, in both tiers, sync
          and async: the composables Where(ConditionGroup), Order(List<OrderBy>), Select, SelectDynamic, Group and
          Summary, and every terminal for a Filter, a Segment and a Summary. Under a policy the walk runs at the top
          of the sanitizer, before the caps and before the gate, because it is about the request's shape and not a
          policy decision. A null condition, sub-group, condition set, order or aggregate is a LogicException naming
          the list, ListOf[Conditions]MustNotHasNullEntry. A Selects entry that is null or blank is
          ConditionMustHasValidFieldName, the refusal a null or blank GroupBy field has always had. A list that is
          itself null still means what it meant; a ConditionSet whose ConditionGroup is null is still an
          ArgumentNullException, as is a null Summary.GroupBy (until 3.5.0, which refuses it as
          GroupByMustHasAtLeastOneField); and a null element inside Condition.Values still
          reads as "". Clone copies a null entry as a null entry rather than failing on it, so the refusal is the
          running method's and reads the same for a copy. Sections 2 and 8.
        - New. A token vault can hold a key, so a copy of the store gives no value back. The key a vault stores a
          mapping under is a plain SHA-256 of the value, and a tokenized column is nearly always drawn from a space
          small enough to hash whole, so a backup, a replica or a dump of the store gives back every value in it,
          and with them the value behind every token ever issued. DwToken.KeyFor(scope, value, key) is an HMAC-SHA256
          under a key of at least DwToken.MinimumKeyLength, sixteen bytes, over the scope, one zero byte and the
          value, written DwToken.KeyedPrefix + scope + ":" + 64 lowercase hex characters, so one value in two scopes
          shares no digest; DwToken.RequireKey refuses a key that is null or short and returns a copy of it.
          RedisTokenVault and EfTokenVault take the key in a constructor of their own, with a retireUnkeyed switch;
          the existing constructors are unchanged and unkeyed, and the unkeyed KeyFor is unchanged.
          InMemoryTokenVault draws a random 32-byte key of its own per instance, with nothing to configure and no
          API change. A keyed vault adopts the token an unkeyed mapping already gave a value, so every token already
          issued is kept, and the unkeyed mapping stays until retireUnkeyed is on: give every instance the key
          first, because one still running without it mints a new token for a value whose unkeyed mapping is gone.
          No schema change — a keyed key is at most 326 characters against the 512 the Key column holds — and one
          more round trip or read for a value the store has not seen. Sections 24, 27 and 28.

3.2.0   A projected row keeps its members, denials the gate could not see are enforced, a default order that
        reaches projected rows, and a CancellationToken on every async terminal. The security fixes refuse or
        withhold what 3.1.0 returned; the bullets marked "Behaviour change" also change what a correct query
        returns; and one call form stops compiling (the token bullet).
        - Security fix and behaviour change. With no Selects, a field denied for Select only beneath a member, none at
          the top of T, synthesized no projection, so the whole row came back with the denied value in it: in a list or
          nested object of a row projected before ApplyPolicy, in a row in memory, and in an entity's included,
          automatically included, lazily loaded or owned member. Such a denial now synthesizes the projection when its
          value can reach the result, in both tiers, typed and dynamic, for a Filter and a Segment. On an entity that
          means beneath a column, an owned or complex member, or a navigation the query loads; a denial beneath a
          navigation nothing loads never leaves the database, and the entity is read as in 3.1.0.
        - Security fix. Where the query hides what loads, every navigation now counts as loaded: an include named from
          the root and re-rooted by Select(o => o.Customer), SelectMany or Join, which EF Core still applies, and a
          projection behind another Select (an identity Select, a member of an anonymous row, a conditional). So does
          a lazy loader the constructor takes, delegate or ILazyLoader, kept in a field or a property of any name, and
          an initializer after a constructor with arguments counts every member as assigned. So do an injected
          DbContext and EF Core 7's asynchronous loader delegate. So does a reshaped chain whose lambda hands its rows
          an object an application's method returns from the row, or one it captured: another query with its own
          include or projection, or an object in memory. Each returned the denied value. A reshaped chain with none of
          these is still read from the model, so it is not projected for a denial beneath a navigation it does not
          load. A specification, a repository's query, FromSql and a context's Set through an interface are evaluated
          as EF Core evaluates them, a context's query function is a query root, and an anonymous object carrying
          range variables or a composite key, or a value that only feeds a predicate or a key, builds nothing.
        - Security fix. A guarded query through a provider that wraps EF Core's, LinqKit's AsExpandable or
          DelegateDecompiler's Decompile, ran tracking: EF Core's AsNoTracking hands such a query back unchanged. The
          rows' navigations were then filled from entities the context already tracked, the denied ones included,
          and a masked value became a pending change the next SaveChanges would write. AsNoTracking now goes into the
          query itself.
        - Security fix and behaviour change. A member declared as a base type or an interface holds its subtypes,
          whose denied fields the declared type never names. They are read now: the types the EF Core model derives,
          for an entity, and every loaded subtype for a projected or in-memory row, an open generic one and an
          application's subclass of a framework class included. A query over the root of a hierarchy whose derived
          type declares a denied field, an included or named base-typed navigation, a base-typed member of a row, and
          a projection constructing a subtype of T, all returned it. Such rows are projected to T and such members
          narrowed to the declared type, which drops the subtype's fields, allowed ones too. Over an abstract T the
          typed terminals then fail with SelectTypeMustHaveParameterlessConstructor, as for any T they cannot build;
          the dynamic terminals return the root's allowed members. A rule on a subtype's field through a base-typed
          member was dropped as naming nothing; it is enforced.
        - Security fix. A deny-family attribute on an override, on a public member a subtype hides with new, on the
          implementation of an interface member (through a variant instantiation too), or on the interface member a
          class implements, was read only from its own declaration, so the base type's or the interface's path
          filtered, sorted, grouped and returned the value. It applies to the path now.
        - Security fix. Under a "*" deny with exact allows, a path the walk never asked about (past four segments,
          around a cycle, with no setter, on a subtype) resolved as allowed, so a member holding one was returned
          whole, named or not. Each such path is asked of the policy now; one it does not name is denied, and a
          member holding one is refused, narrowed or projected as one with a denial beneath it is.
        - Security fix. A field denied at the top of T whose type is not a simple value (a blob, a list, an owned
          object or a JSON column, say) synthesized no projection either, so with nothing else denied it came back.
        - Security fix. The attribute walker read any namespace starting with "System" as the framework's, so an
          application's SystemsCorp.Payroll got no fragment beneath its types, and a [DwDenied] field there was
          returned, filterable and sortable. Only System and the namespaces beneath it are the framework's now.
        - Security fix. Under Convenience, Selects naming a navigation whose element key (Id) is denied narrowed the
          key away, and the core's typed projection added it back. Such a narrowing is refused with
          FieldDeniedForSelect in both tiers, as naming a sibling of the key already was. A navigation named through
          another, Main.Lead, now gates Main's key, which the builder adds; it did not.
        - Security fix. Selects naming a member typed as a collection the core does not unwrap (IReadOnlyList<T>,
          IReadOnlyCollection<T>, Collection<T> or an application's own) returned every field beneath it, denied ones
          included, in both tiers: the projection gate read collections through a narrower list than the attribute
          walker. It reads them as the walker does, and a narrowing the core cannot project is refused.
        - Security fix. Selects naming a member that carries a field denied for Select no path names returned it:
          deeper than four segments, inside a framework generic such as Dictionary<string, T>, or, on a named entity
          navigation, in its owned chain or a converted column. What a member carries is read from the source, from
          the EF Core model for an entity. Strict refuses it; Convenience narrows it where the core can, and refuses it
          where it cannot. A denied property with no setter, and a rule on a path reached through a cycle, are found
          beneath a named member too.
        - Behaviour change. The synthesized projection keeps what the source carries. A row a projection builds keeps
          its assigned nested objects and lists; an entity keeps its columns, converted and JSON ones included, and its
          owned and complex members, and every member holding a collection of simple values (byte[], List<string>). In
          3.1.0 all of these came back null or empty whenever a field was denied. A member is kept whole when nothing
          it can hold is denied, narrowed around a denial where the core's narrowing translates, and otherwise left out
          whole with a "left out whole" Dropped decision. An entity's navigations and the objects of a row in memory
          are left out, as before, and each one the unguarded call would have returned is recorded as Dropped; a
          value EF Core does not map is left out too. A member that can hold an object of any type, a geometry or a
          JSON bag say, asks for no projection on its own, and an entity keeps it whole, unless a value converter
          hands back its value, directly or inside a complex property: a converter is the application's code, so
          such a column is left out. BitArray and the framework's string collections hold values. An application's
          own collection class, generic or not, has its own members read; a collection of values stays a value unless
          one of them is denied. Two members sharing a name, one hidden with new under another type or spelled in
          another case, are left out when either holds a denial, since the core reads one and a row carries both.
          Rows in memory are projected when a member a base type declares, and the row type hides with new, is
          denied. A projected member is read as the type its initializer constructs, and an
          initializer after a constructor with arguments narrows its own bindings. The trace records a member left
          out only when a projection is built, or, in a dry run, would be.
        - Behaviour change. [DwEntity(DefaultOrder)] applies to a projected source whose outermost Select builds T
          in an object initializer assigning every field the default names a column: a mapped member, read directly,
          through reference navigations or through EF.Property. A computed value or any other projection still leaves
          the query in its own order. A Select, or a Filter with Selects, composed on the guarded handle keeps the rest
          of the chain unordered. A composed Filter that sent orders gets no default later in the chain, as a composed
          Order already did not.
        - Every async terminal has overloads taking a CancellationToken, guarded and unguarded: ToListAsync and
          ToListAsyncDynamic with a Filter, ToListAsync with a Summary, and ToListAsync with a Segment. The 3.1
          signatures are unchanged, so code compiled against 3.1 still binds. The token reaches the count and the
          read. ToListAsync(filter, default) no longer compiles, since default fits both bool and CancellationToken,
          and a reflection lookup of one of these methods by name alone finds more overloads than it did.
        - Behaviour change. The async Summary counts through EF Core's CountAsync, where it counted synchronously, and
          it and ToListAsyncDynamic read through EF Core's ToListAsync instead of Dynamic LINQ's ToDynamicListAsync,
          so on an EF Core query a canceled token reaches the database. A provider that is not EF Core's keeps Dynamic
          LINQ's read, on the calling thread.
3.1.0   Dates rebuilt, segments combined in the database, five new caps, two new error codes, preparation enforced,
        a strict tier that discloses less, declared default orders, forced predicates that admit null, audited
        refusals, and long In lists that no longer end the process. The eleven bullets marked "Behaviour change"
        change what code written for 3.0.0 does; the others fix what threw or add what was missing.
        - Behaviour change. DataType.Date / DataType.DateTime resolve the member's type before building the
          predicate. Every comparison on a DateTimeOffset member used to throw, and DataType.Date on any nullable
          date member used to throw; both work. The null guard is emitted only where the value can be null:
          IsNull / IsNotNull on a non-nullable date member of the entity answer false / true (on a DateTimeOffset
          member they threw), and through a navigation they test the navigation.
        - Behaviour change. A date value must be ISO 8601, year-first, or a format declared through
          DwDates.Configure. A numeric day/month date such as "01/09/2026" throws the new AmbiguousDateFormat;
          lenient forms such as "12:00" are InvalidFormat. The server's culture no longer decides anything.
          DateTimeOffset values normalise to UTC, and a value with no zone is read as UTC. C# date objects in
          Values are written year-first; a DateTime of Kind Local compared under DataType.DateTime with a
          DateTimeOffset member is written with its UTC offset, so it filters on the moment it holds. Configure
          refuses a declared format whose own text ISO 8601 or a year-first date already reads, such as
          yyyy-MM-dd'T'HH:mm:ss'Z': declaring one could only change what such a value means, and off UTC it did.
        - DateOnly members can be compared; no comparison on one worked under either date data type (IsNull and
          IsNotNull did).
        - HAVING on a date alias takes its type from the aggregate, so it works on DateTimeOffset.
        - Security fix and behaviour change. A member named Root, It or Parent, and an alias named root, it or
          parent, was read by System.Linq.Dynamic.Core as a context keyword. Root.Name and It.Name filtered,
          sorted, grouped, aggregated and projected the row's own Name; Parent threw. Under ApplyPolicy that
          projected [DwDenied] values, let a filter test a denied column, and applied a [DwForceWhere] scope
          reached through such a navigation to the row's own column. Expressions are parsed with a library-owned
          ParsingConfig with the context keywords off, and ParsingConfig.Default is no longer read. The words the
          parser does keep are refused by name: a path whose first segment is new, iif, np, isnull, is, as, cast,
          true, false or null, whatever the letter case, throws LogicException
          FieldPath[<path>]StartsWithReservedName in every clause, guarded or not. Seven of them used to raise the
          parser's ParseException, True and False an InvalidOperationException, and Null was read as the null
          literal, so the query returned no rows and no error. Only a path's first segment is affected, so Owner.New
          names the member. Predefined type names such as String, Math and Guid name members too, and always did.
        - Behaviour change. ToListAsync(Segment) combines its condition sets into one query the database answers.
          Union and Intersect combine the sets' conditions; Except removes its set's rows with NOT EXISTS on the
          primary key; a type with no primary key uses SQL UNION / INTERSECT / EXCEPT. The sets used to be loaded
          into lists and combined by object reference, so with AsNoTracking(), with Selects, and under ApplyPolicy
          (always untracked) Intersect returned nothing, Except removed nothing and Union counted a row once per
          set. Ordering, paging, projection and TotalCount now run in SQL exactly as for a Filter: text sorts by
          the database's collation, Orders apply before Selects, and only the requested page is read.
        - Behaviour change. PageCount on an unpaged result is 1 (0 with no rows), rather than TotalCount, or 0
          for a Segment with condition sets.
        - DwCaps.DefaultPageSize (default 0 = off) bounds a guarded query that sends no Page.
        - Behaviour change for guarded requests. DwCaps.MaxConditionDepth (default 10) bounds how deeply
          condition groups nest, and DwCaps.MaxConditionSets (default 10) how many condition sets a Segment
          carries. A guarded request nested 11 levels deep, or a segment with 11 or more sets, which 3.0.0 ran,
          is refused with CapExceeded unless the deployment raises the cap. Unguarded calls are not capped.
        - Behaviour change for guarded requests. DwCaps.MaxConditionValues (default 1000) bounds the values one
          condition carries, comparing the largest condition of the where clause, Having and every Segment set: an
          In was one comparison per value for the price of one condition and one field. DwCaps.MaxAggregates
          (default 50) bounds a summary's AggregateBy entries, on the Summary terminals and the composable Group and
          Summary; the group floor's own count is not counted. Both refuse with CapExceeded and FieldPath "*" in
          both tiers ("MaxConditionValues cap (1000), request had 1001"), refuse a value below 1, freeze with the
          posture and bind from Caps:MaxConditionValues and Caps:MaxAggregates. An aggregate with no field, such as
          a Count, is charged DefaultFieldCost toward MaxQueryCost; it was free. Every count cap is now checked
          before any name is resolved, so an oversized request that also names an unknown field is refused with
          CapExceeded, where 3.0.0 answered ConditionMustHasValidFieldName first. Unguarded calls are not
          capped.
        - Security fix. In, NotIn, IIn and INotIn on Text, and In and NotIn on Guid, Number and Enum, joined their
          values into one flat chain, one level of expression nesting per value. EF Core and the expression compiler
          walk that tree recursively, so a condition with about seven hundred values overflowed the request
          thread's stack and ended the process, guarded or not; no catch can stop a stack overflow. A list longer
          than 32 values is now a balanced tree of flat chains of at most 32 terms. A list of 32 or fewer is written
          exactly as before, and the rows returned are the same.
        - Behaviour change. ErrorCode.SelectTypeMustHaveParameterlessConstructor replaces the English sentence a
          Select on an unconstructible type used to throw; LogicException gained Subject, which carries the type
          name.
        - Behaviour change. ApplyPolicy(ctx) refuses a context that never went through PrepareAsync, with or
          without a store configured. DwPolicyContext.IsPrepared is public.
        - Behaviour change. Under the Strict tier a guarded result carries no trace: result.Policy is null unless
          DwPolicyOptions.IncludeTraceInResult (bool?, default null = follow the tier: off under Strict, on under
          Convenience) is true. PolicyQueryable<T>.LastTrace still holds it.
        - Behaviour change. Under the Strict tier an unknown field and a denied field answer alike. Outside dry
          run, a path that matches nothing is refused with its clause's FieldDeniedFor* code instead of
          LogicException ConditionMustHasValidFieldName; every FieldDeniedFor* refusal carries FieldPath "*" and
          no RuleId or SourceOrigin, and every CapExceeded refusal carries FieldPath "*". Inside a Segment every
          field refusal is FieldDeniedForSegment, and a name padded with dots is normalized as a real path is.
          MaxQueryCost is checked after every field gate, so a [DwCost] weight cannot tell a hidden field from a
          missing one. MissingContextValue carries FieldPath "*" and no SourceOrigin.
          The trace keeps the field. The Convenience tier and dry run are unchanged.
        - [DwEntity(DefaultOrder = "CreatedAt desc, Id")] orders a guarded query whose caller sends no orders,
          less the fields that caller may not order by, and in a Segment less the fields denied for segments.
          Unguarded calls ignore it, and so does a projected query or one that composed an Order. A field the
          default keeps that is audited for Order is recorded as a use, as a caller's own order is; a field left out
          is not. PolicyModelValidator reports unreadable entries, fields no query can order by and fields sealed
          attributes deny for ordering as errors; unknown fields, fields only overridable attributes deny for
          ordering, and fields denied for segments as warnings.
        - [DwForceWhere(AllowNull = true)], ForcedPredicate.AllowNull with FromConstant / FromContext overloads
          taking bool allowNull, and "allowNull" in a stored rule's forced object inject
          (field op value OR field IS NULL). AllowNull on IsNull or IsNotNull is refused by the attribute, by both
          factories and by a stored rule, value or no value. PolicyModelValidator now reports every malformed
          [DwForceWhere] at startup; it used to surface on the first guarded query of the type.
        - DwPolicyOptions.AuditRefusals (default false) writes every refused guarded query to the context's audit
          buffer, under the canonical path, cut to 256 characters with control, format, line separator and
          paragraph separator characters escaped. DwAuditEvent gains ErrorCode and a constructor taking it.
        - StorePolicyProvider renews MaxSnapshotAge on a poll that reads back the version it serves, and that poll
          clears IsDegraded. A healthy store nobody wrote to refused every guarded query one MaxSnapshotAge after
          the provider last loaded it. A poll whose read was overtaken by a failed refresh or poll reloads instead.
        - The composable PolicyQueryable<T>.Group applies the group floor. It went past the summary pipeline and
          returned the small groups ToList(Summary) suppresses; it and the composable Summary also handed back the
          floor's own __dwGroupSize column, which they no longer do.
        - A forced null check built from a context key failed every guarded query on its type: the key was still
          required, and its value landed on a null check that validation refuses. ForcedPredicate.FromContext now
          refuses IsNull and IsNotNull and points to FromNullCheck, and a stored rule of that shape is refused when
          it is read, as [DwForceWhere] already refused a ContextValue on a null check.
        - The reflection cache no longer keeps an access record for a field path that fails validation. Under LRU,
          the default, or LFU every invented name a caller sent stayed recorded for the life of the process.
3.0.0   Field-level policies (sections 12–32) and three companion packages. Additive for 2.x callers:
        - every 2.x signature and the query engine are unchanged;
        - FilterResult<T> and SummaryResult gained Policy : PolicyTrace? (null unless guarded), so JSON output
          gains "policy": null;
        - the core package gained Microsoft.Extensions.Configuration.Abstractions, .Configuration.Binder and
          .DependencyInjection.Abstractions 6.0.0;
        - PolicyException derives from LogicException, so an existing catch (LogicException) also receives
          policy refusals;
        - every extension method first checks [DwEntity(RequirePolicy = true)]; types without it are unaffected;
        - the group floor (default 5) applies to guarded summaries only.
2.1.5   XML documentation fixes only.
2.1.4   Security fix. Condition values are escaped before they are embedded: a value ending in \ used to throw
        ParseException, and a crafted value could close its literal and append predicate logic.
        AggregateBy.Alias must be an identifier (AggregationMustHasValidAlias): an alias holding a comma used to
        append projection terms.
2.1.3   MIT license; no API change.
2.1.2   Ordering by a path through a collection ("Tags.Value") works — Min ascending, Max descending — where it
        threw "No property or field 'Value' exists in type 'List`1'". Added
        OrderField[<field>]CannotEndOnCollectionOfComplexElements.
2.1.0   Condition.Values became List<object> (was List<string>): JSON callers are unaffected, C# code assigning a
        List<string> no longer compiles. Values are coerced per DataType. Cache presets added.
```

