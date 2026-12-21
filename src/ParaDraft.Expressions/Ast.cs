namespace ParaDraft.Expressions;

public enum UnaryOperator
{
    Plus,
    Minus
}

public enum BinaryOperator
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Power
}

public abstract record ExprNode
{
    public IReadOnlySet<string> CollectReferencedIdentifiers()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        Collect(this, ids);
        return ids;
    }

    private static void Collect(ExprNode node, HashSet<string> ids)
    {
        switch (node)
        {
            case IdentifierNode id:
                ids.Add(id.Name);
                break;
            case UnaryNode u:
                Collect(u.Operand, ids);
                break;
            case BinaryNode b:
                Collect(b.Left, ids);
                Collect(b.Right, ids);
                break;
            case CallNode c:
                foreach (ExprNode arg in c.Arguments)
                {
                    Collect(arg, ids);
                }
                break;
        }
    }
}

public sealed record NumberNode(double RawValue, string? UnitToken) : ExprNode;

public sealed record IdentifierNode(string Name) : ExprNode;

public sealed record UnaryNode(UnaryOperator Operator, ExprNode Operand) : ExprNode;

public sealed record BinaryNode(BinaryOperator Operator, ExprNode Left, ExprNode Right) : ExprNode;

public sealed record CallNode(string FunctionName, IReadOnlyList<ExprNode> Arguments) : ExprNode;
