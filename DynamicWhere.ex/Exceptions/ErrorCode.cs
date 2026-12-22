using DynamicWhere.ex.Policies.Audit;

namespace DynamicWhere.ex.Exceptions;

/// <summary>
/// Provides error codes used for indicating specific validation or logic errors in the application.
/// </summary>
internal static class ErrorCode
{
    /// <summary>
    /// Indicates that a list of condition sets must have unique sort values.
    /// </summary>
    public static string SetsUniqueSort => "ListOfConditionsSetsMustHasUniqueSortValue";

    /// <summary>
    /// Indicates that any list of conditions must have unique sort values.
    /// </summary>
    public static string ConditionsUniqueSort => "AnyListOfConditionsMustHasUniqueSortValue";

    /// <summary>
    /// Indicates that any list of sub-condition groups must have unique sort values.
    /// </summary>
    public static string SubConditionsGroupsUniqueSort => "AnyListOfSubConditionsGroupsMustHasUniqueSortValue";

    /// <summary>
    /// Indicates that condition sets of index [1-N] must have an intersection specified.
    /// </summary>
    public static string RequiredIntersection => "ConditionsSetOfIndex[1-N]MustHasIntersection";

    /// <summary>
    /// Indicates that a condition must have a valid field name.
    /// </summary>
    public static string InvalidField => "ConditionMustHasValidFieldName";

    /// <summary>
    /// Indicates that condition values are null or whitespace.
    /// </summary>
    public static string InvalidValue => "ConditionValuesAreNullOrWhiteSpace";

    /// <summary>
    /// Indicates that a condition with operators [In, IIn, NotIn, INotIn] must have one or more values.
    /// </summary>
    public static string RequiredValues => "ConditionWithOperator[In-IIn-NotIn-INotIn]MustHasOneOrMoreValues";

    /// <summary>
    /// Indicates that a condition with operators [IsNull, IsNotNull] must have no values.
    /// </summary>
    public static string NotRequiredValues => "ConditionWithOperator[IsNull-IsNotNull]MustHasNoValues";

    /// <summary>
    /// Indicates that a condition with operators [Between, NotBetween] must have exactly two values.
    /// </summary>
    public static string RequiredTwoValue => "ConditionWithOperator[Between-NotBetween]MustHasOnlyTwoValues";

    /// <summary>
    /// Indicates that a condition with the specified operator must have exactly one value.
    /// </summary>
    /// <param name="name">The operator name.</param>
    /// <returns>
    /// A formatted error message indicating the operator-specific validation requirement.
    /// </returns>
    public static string RequiredOneValue(string name) => $"ConditionWithOperator[{name}]MustHasOnlyOneValue";

    /// <summary>
    /// Indicates that a page number must be greater than zero.
    /// </summary>
    public static string InvalidPageNumber => "PageNumberMustBeGreaterThanZero";

    /// <summary>
    /// Indicates that a page size must be greater than zero.
    /// </summary>
    public static string InvalidPageSize => "PageSizeMustBeGreaterThanZero";

    /// <summary>
    /// Indicates that the fields list must have at least one field.
    /// </summary>
    public static string MustHaveFields => "MustHasFields";

    /// <summary>
    /// Indicates that the field must be a valid date format.
    /// </summary>
    public static string InvalidFormat => "InvalidFormat";

    /// <summary>
    /// Indicates that an aggregation must have a non-empty alias.
    /// </summary>
    public static string InvalidAlias => "AggregationMustHasValidAlias";

    /// <summary>
    /// Indicates that the aggregator is not supported for the specified field type.
    /// </summary>
    /// <param name="aggregator">The aggregator name.</param>
    /// <param name="fieldType">The field type name.</param>
    /// <returns>
    /// A formatted error message indicating the aggregator is not supported for the field type.
    /// </returns>
    public static string UnsupportedAggregatorForType(string aggregator, string fieldType) =>
        $"Aggregator[{aggregator}]IsNotSupportedForFieldType[{fieldType}]";

    /// <summary>
    /// Indicates that aggregation fields must be simple types (primitive, string, DateTime, Guid, etc.).
    /// </summary>
    public static string AggregationFieldMustBeSimpleType => "AggregationFieldMustBeSimpleType";

    /// <summary>
    /// Indicates that aggregation fields cannot be collection types.
    /// </summary>
    public static string AggregationFieldCannotBeCollection => "AggregationFieldCannotBeCollectionType";

    /// <summary>
    /// Indicates that GroupBy fields list must contain at least one field.
    /// </summary>
    public static string GroupByMustHaveFields => "GroupByMustHasAtLeastOneField";

    /// <summary>
    /// Indicates that GroupBy fields list must have unique field names.
    /// </summary>
    public static string GroupByFieldsMustBeUnique => "GroupByFieldsMustBeUnique";

    /// <summary>
    /// Indicates that GroupBy fields cannot be complex types.
    /// </summary>
    public static string GroupByFieldCannotBeComplexType => "GroupByFieldCannotBeComplexType";

    /// <summary>
    /// Indicates that GroupBy fields cannot be collection types.
    /// </summary>
    public static string GroupByFieldCannotBeCollection => "GroupByFieldCannotBeCollectionType";

    /// <summary>
    /// Indicates that aggregation aliases must be unique within the GroupBy.
    /// </summary>
    public static string AggregationAliasesMustBeUnique => "AggregationAliasesMustBeUnique";

    /// <summary>
    /// Indicating that the specified aggregation alias cannot be used as a group by field.
    /// </summary>
    /// <param name="alias">The aggregation alias to check for invalid usage in group by fields.</param>
    /// <returns>
    /// A formatted error message string that specifies the invalid aggregation alias.
    /// </returns>
    public static string AggregationAliasCannotBeGroupByField(string alias) =>
        $"AggregationAlias[{alias}]CannotBeUsedInGroupByFields";

    /// <summary>
    /// Indicates that a summary order field must exist in the group-by fields or aggregate-by aliases.
    /// </summary>
    /// <param name="fieldName">The order field name that does not match any group-by field or aggregate alias.</param>
    /// <returns>
    /// A formatted error message indicating the invalid order field.
    /// </returns>
    public static string SummaryOrderFieldMustExistInGroupByOrAggregate(string fieldName) =>
        $"SummaryOrderField[{Named(fieldName)}]MustExistInGroupByFieldsOrAggregateByAliases";

    /// <summary>
    /// Indicates that an order field path ends on a collection whose elements are not simple values,
    /// leaving nothing comparable to sort by.
    /// </summary>
    /// <param name="fieldName">The order field path that ends on a collection of complex elements.</param>
    /// <returns>
    /// A formatted error message indicating the invalid order field.
    /// </returns>
    public static string OrderFieldCannotEndOnComplexCollection(string fieldName) =>
        $"OrderField[{fieldName}]CannotEndOnCollectionOfComplexElements";

    /// <summary>
    /// Indicates that a Having condition field must reference a valid aggregate-by alias.
    /// </summary>
    /// <param name="fieldName">The Having condition field name that does not match any aggregate-by alias.</param>
    /// <returns>
    /// A formatted error message indicating the invalid Having field.
    /// </returns>
    public static string HavingFieldMustExistInAggregateByAlias(string fieldName) =>
        $"HavingField[{Named(fieldName)}]MustExistInAggregateByAliases";

    /// <summary>
    /// Indicates that a Select projection was asked for on a type it cannot construct.
    /// </summary>
    /// <remarks>
    /// The projection builds the type and assigns the requested members, so a type with no
    /// parameterless constructor — a positional record, most often — cannot be projected into. The
    /// type's name is carried by <see cref="LogicException.Subject"/> rather than inside this string,
    /// so the message stays one of the fixed codes a caller can match on.
    /// </remarks>
    public static string SelectTypeMustHaveParameterlessConstructor =>
        "SelectTypeMustHaveParameterlessConstructor";

    /// <summary>
    /// Indicates a date value whose day and month cannot be told apart.
    /// </summary>
    /// <remarks>
    /// Raised for a numeric date that leads with a day or a month — <c>01/09/2026</c>,
    /// <c>15.09.2026</c> — when no accepted format reads it, and for a value two accepted formats read
    /// as different dates. Distinct from <see cref="InvalidFormat"/> because the fix is different: the
    /// value is a date, and the caller either sends ISO 8601 or the deployment declares the order it
    /// uses through <c>DwDates.Configure</c>. <see cref="LogicException.Subject"/> carries the field.
    /// </remarks>
    public static string AmbiguousDateFormat => "AmbiguousDateFormat";

    /// <summary>
    /// Indicates a field path beginning with a name the expression parser keeps for itself.
    /// </summary>
    /// <remarks>
    /// The parser reads its own functions and literals — <c>new</c>, <c>iif</c>, <c>np</c>,
    /// <c>isnull</c>, <c>is</c>, <c>as</c>, <c>cast</c>, <c>true</c>, <c>false</c> and <c>null</c> — before
    /// it looks for a member, so a path starting with one never reaches it. Only the first segment is
    /// affected, and <see cref="LogicException.Subject"/> carries it. Rename the member and map the column
    /// with <c>[Column]</c>.
    /// </remarks>
    /// <param name="propertyPath">The path as the caller wrote it.</param>
    /// <returns>
    /// A formatted error message naming the refused path.
    /// </returns>
    public static string StartsWithReservedName(string propertyPath) =>
        $"FieldPath[{propertyPath}]StartsWithReservedName";

    /// <summary>
    /// Indicates that a list in the request holds a null entry.
    /// </summary>
    /// <remarks>
    /// A request body can say <c>"conditions": [null]</c>, and a list is read entry by entry by
    /// everything that follows, so a null entry used to surface wherever it was first touched, as a
    /// <see cref="NullReferenceException"/> or an <see cref="ArgumentNullException"/> from inside the
    /// library rather than as a refusal of the request.
    /// </remarks>
    /// <param name="list">The name of the list, as the request shape declares it.</param>
    /// <returns>
    /// A formatted error message naming the list.
    /// </returns>
    public static string NullEntry(string list) => $"ListOf[{list}]MustNotHasNullEntry";

    /// <summary>
    /// Indicates that a list of joins must have unique sort values.
    /// </summary>
    public static string JoinsUniqueSort => "ListOfJoinsMustHasUniqueSortValue";

    /// <summary>
    /// Indicates that a join must declare a valid, non-reserved C# identifier as its alias.
    /// </summary>
    public static string InvalidJoinAlias => "JoinMustHasValidAlias";

    /// <summary>
    /// Indicates that a join names a type that is neither <c>Inner</c> nor <c>Left</c>.
    /// </summary>
    public static string InvalidJoinType => "JoinMustHasValidType";

    /// <summary>
    /// Indicates that join aliases must be unique within a request.
    /// </summary>
    public static string DuplicateJoinAlias(string alias) => $"JoinAlias[{Named(alias)}]MustBeUnique";

    /// <summary>
    /// Indicates that a join alias collides with an existing property or alias on the root entity type.
    /// </summary>
    public static string JoinAliasCollidesWithRootMember(string alias) => $"JoinAlias[{alias}]CollidesWithRootMember";

    /// <summary>
    /// Indicates that a join must specify a non-empty target source name.
    /// </summary>
    public static string InvalidJoinTarget => "JoinMustHasValidTarget";

    /// <summary>
    /// Indicates that a join target could not be found in the supplied join sources dictionary.
    /// </summary>
    /// <remarks>
    /// The name is text a caller wrote, so it is cut to 256 characters and every control, format, line
    /// separator and paragraph separator character in it is written as its <c>\uXXXX</c> escape, as
    /// <see cref="FromSourceNotFound"/> escapes a source name: the message stays bounded, and a line break in
    /// a name cannot forge a second line in a log that writes it.
    /// </remarks>
    /// <param name="target">The join target, as the request wrote it.</param>
    /// <returns>A formatted error message naming the target.</returns>
    public static string JoinTargetNotFound(string target) =>
        $"JoinTarget[{Named(target)}]NotFound";

    /// <summary>
    /// A name the caller wrote, as a message carries it: cut to 256 characters and marked as cut, with every
    /// control, format and separator character escaped. A name within the bound with none of them is itself.
    /// </summary>
    private static string Named(string? name) =>
        RefusalAudit.Escaped(RefusalAudit.Cut(name ?? string.Empty, DynamicWhere.ex.Source.FromQueryEngine.MaxNameLength));

    /// <summary>
    /// Indicates that a join was requested without providing any join sources dictionary.
    /// </summary>
    public static string JoinSourcesRequired => "JoinSourcesRequiredWhenJoinsAreSpecified";

    /// <summary>
    /// Indicates that a join must contain at least one ON key-equality condition.
    /// </summary>
    public static string JoinMustHaveConditions => "JoinMustHasAtLeastOneOnCondition";

    /// <summary>
    /// Indicates that a join names more ON key-equality conditions than one key can hold.
    /// </summary>
    public static string JoinHasTooManyConditions(int most) => $"JoinMustHasAtMost[{most}]OnConditions";

    /// <summary>
    /// Indicates that a join condition field path cannot traverse a collection navigation.
    /// </summary>
    public static string JoinFieldCannotBeCollection => "JoinConditionFieldCannotCrossCollection";

    /// <summary>
    /// Indicates that a join condition field must resolve to a comparable scalar or value type.
    /// </summary>
    public static string JoinFieldMustBeComparable => "JoinConditionFieldMustBeComparableType";

    /// <summary>
    /// Indicates that the left and right key types of a join condition cannot be unified for equality comparison.
    /// </summary>
    public static string IncompatibleJoinKeyTypes(string leftField, string leftType, string rightField, string rightType) =>
        $"JoinKeyTypes[{leftField}:{leftType}]And[{rightField}:{rightType}]AreIncompatible";

    /// <summary>
    /// Indicates that a strongly-typed <c>Select&lt;T&gt;</c> / <c>ToList&lt;T&gt;</c> projection cannot project fields from a joined alias.
    /// </summary>
    public static string TypedSelectCannotProjectJoinedField(string field) =>
        $"TypedSelectField[{field}]CannotReferenceJoinedAlias";

    /// <summary>
    /// Indicates that a join source's element type must be a reference type (class), or, on a guarded query,
    /// that the source is not a typed query of its own element type.
    /// </summary>
    public static string JoinSourceMustBeClassType(string target) =>
        $"JoinSource[{target}]ElementTypeMustBeReferenceType";

    /// <summary>
    /// Indicates that a join source uses an incompatible query provider relative to the root query.
    /// </summary>
    public static string JoinProviderMismatch(string target) =>
        $"JoinSource[{target}]QueryProviderMismatch";

    /// <summary>
    /// Indicates that only some of the joined queries ignore the model's query filters, which EF Core would
    /// then ignore on all of them.
    /// </summary>
    public static string JoinQueryFiltersMismatch(string target) =>
        $"JoinSource[{target}]QueryFiltersMismatch";

    /// <summary>
    /// Indicates that two <c>Join</c> calls of one joined query handed over different queries under one target name.
    /// </summary>
    /// <remarks>
    /// A joined query keeps one source per target name, compared ignoring case, as the joins sources dictionary of a
    /// single request does. Taking the later query would quietly change what an earlier join reads.
    /// </remarks>
    /// <param name="target">The target name, as the join wrote it.</param>
    /// <returns>A formatted error message naming the target.</returns>
    public static string JoinSourceMustBeOneQuery(string target) =>
        $"JoinSource[{target}]MustBeOneQuery";

    /// <summary>
    /// Indicates that a joined query was given a clause after its <c>Page</c>.
    /// </summary>
    /// <remarks>
    /// On a plain query, <c>Page(...).Where(...)</c> filters the page that was taken. A joined query records its
    /// clauses and runs them as one request, where the condition would apply before the page, so it refuses the
    /// clause rather than silently change what the chain means. A projection is not refused: it reads the page.
    /// </remarks>
    public static string JoinedQueryAlreadyPaged => "JoinedQueryTakesNoClauseAfterPage";

    /// <summary>
    /// Indicates that a filter or summary ending a joined query carries joins of its own.
    /// </summary>
    /// <remarks>
    /// The host chose the joins of a joined query and the sources they read. A request body ending the chain must
    /// not add more of either.
    /// </remarks>
    public static string JoinsBelongInJoin => "JoinedQueryTakesJoinsThroughJoin";

    /// <summary>
    /// Indicates that a request executed against a dictionary of named sources names no source: its <c>From</c>
    /// is missing or blank where one is needed, or is longer than 256 characters.
    /// </summary>
    public static string InvalidFrom => "FromMustHasValidSource";

    /// <summary>
    /// Indicates that no source of the supplied dictionary answers to the requested <c>From</c> name: no key
    /// matches it, the key holds null, more than one key equals it ignoring case, or the source holds rows of
    /// another type than a typed caller asked for.
    /// </summary>
    /// <remarks>
    /// The name is text a caller wrote, so every control, format, line separator and paragraph separator
    /// character in it is written as its <c>\uXXXX</c> escape, as the refusal audit records a path: a line
    /// break in a name cannot forge a second line in a log that writes the message.
    /// </remarks>
    /// <param name="from">The source name, as the request wrote it.</param>
    /// <returns>A formatted error message naming the source.</returns>
    public static string FromSourceNotFound(string from) => $"FromSource[{RefusalAudit.Escaped(from)}]NotFound";

    /// <summary>
    /// Indicates that a <c>From</c> source cannot be queried by name: its element type is not a class, or is
    /// <see cref="string"/> or <see cref="object"/>, or the source is not a typed query of its own element type.
    /// </summary>
    /// <remarks>The name is escaped as <see cref="FromSourceNotFound"/> escapes it.</remarks>
    /// <param name="from">The source name, as the request wrote it.</param>
    /// <returns>A formatted error message naming the source.</returns>
    public static string FromSourceMustBeClassType(string from) =>
        $"FromSource[{RefusalAudit.Escaped(from)}]ElementTypeMustBeReferenceType";
}
