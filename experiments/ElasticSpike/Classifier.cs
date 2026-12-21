namespace ElasticSpike;

/// <summary>
/// Patterns that fold a failure into one named cause. Each is matched against
/// "case name :: stage :: error :: ES|QL"; the first match wins.
/// </summary>
public static class Classifier
{
    public static readonly List<(string Pattern, string Cause)> Rules = new()
    {
        (@"No applicable method '\w+' exists in type", "Contains/StartsWith on an enum member: Dynamic LINQ refuses it"),
        (@"DateTime method Parse is not supported", "date literals arrive as DateTime.Parse(...), which LINQ to ES|QL does not evaluate (EF Core folds it to a constant)"),
        (@"'Skip' is not directly supported", "Skip is not supported, so Page (any page, even page 1: Skip(0)) cannot translate"),
        (@"Type '(DateTime|Nullable`1)' uses a custom JsonConverter", "a member of a DateTime or Nullable (.Date, .Value, .Year) cannot be translated"),
        (@"IAsyncQueryProvider", "ToListAsync(Filter) calls EF Core's async operators directly, with no fallback for a non-EF provider"),
        (@"Queryable\.(Union|Intersect|Except)' is not supported", "set operators Union/Intersect/Except are not supported (Segment)"),
        (@"MemberInitExpression is not supported", "GroupBy on a composite key (more than one field) is not supported"),
        (@"TypedParameterExpression", "Join: the joined row's parameter expression is not supported"),
        (@"Object must implement IConvertible", "Count() over a grouped (STATS) query does not return a number, so Summary terminals fail"),
        (@"^(Group by enum with CountDistinct|Group with FirstOrDefault) :: match", "CountDistinct and FirstOrDefault are rendered as COUNT(*): wrong numbers, no error"),
        (@"^Order by nullable", "null ordering differs: ES|QL puts nulls first on DESC, SQLite last (no NULLS FIRST/LAST in the request)"),
    };
}
