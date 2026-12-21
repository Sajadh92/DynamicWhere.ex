using System.Linq.Expressions;

namespace ElasticSpike;

/// <summary>
/// Spike-side workaround, not the library: folds every subtree that reads no row into a constant before
/// the provider sees it, so <c>DateTime.Parse("...")</c> arrives as a DateTime value. EF Core does this
/// itself; LINQ to ES|QL does not.
/// </summary>
public static class PartialEvaluator
{
    public static IQueryable Apply(IQueryable query) =>
        query.Provider.CreateQuery(Evaluate(query.Expression));

    public static Expression Evaluate(Expression expression)
    {
        var nominator = new Nominator();
        nominator.Visit(expression);
        return new Folder(nominator.Candidates).Visit(expression)!;
    }

    private sealed class Folder(HashSet<Expression> candidates) : ExpressionVisitor
    {
        public override Expression? Visit(Expression? node)
        {
            if (node is null || !candidates.Contains(node) || node is ConstantExpression)
            {
                return base.Visit(node);
            }

            object? value = Expression.Lambda(node).Compile().DynamicInvoke();
            return Expression.Constant(value, node.Type);
        }
    }

    /// <summary>Marks the largest subtrees with no parameter, no query root and no lambda in them.</summary>
    private sealed class Nominator : ExpressionVisitor
    {
        public HashSet<Expression> Candidates { get; } = new();
        private bool _blocked;

        public override Expression? Visit(Expression? node)
        {
            if (node is null)
            {
                return null;
            }

            bool saved = _blocked;
            _blocked = false;
            base.Visit(node);

            if (!_blocked)
            {
                if (CanFold(node))
                {
                    Candidates.Add(node);
                }
                else
                {
                    _blocked = true;
                }
            }

            _blocked |= saved;
            return node;
        }

        private static bool CanFold(Expression node) =>
            node.NodeType is not (ExpressionType.Parameter or ExpressionType.Lambda or ExpressionType.Quote)
            && !(node is ConstantExpression c && c.Value is IQueryable)
            && node.Type != typeof(void);
    }
}
