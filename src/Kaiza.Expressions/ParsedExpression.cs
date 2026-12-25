namespace Kaiza.Expressions;

/// <summary>Expression syntax that can be evaluated repeatedly with different contexts.</summary>
public sealed class ParsedExpression
{
    internal ParsedExpression(ExpressionNode root, int sourceLength)
    {
        Root = root;
        SourceLength = sourceLength;
    }

    internal ExpressionNode Root { get; }

    internal int SourceLength { get; }
}
