namespace Kaiza.Expressions;

/// <summary>Template syntax and its parsed expressions, reusable with different contexts.</summary>
public sealed class ParsedTemplate
{
    internal ParsedTemplate(IReadOnlyList<TemplateRenderer.Node> nodes,
        IReadOnlyDictionary<string, ExpressionNode> expressions, int sourceLength)
    {
        Nodes = nodes;
        Expressions = expressions;
        SourceLength = sourceLength;
    }

    internal IReadOnlyList<TemplateRenderer.Node> Nodes { get; }

    internal IReadOnlyDictionary<string, ExpressionNode> Expressions { get; }

    internal int SourceLength { get; }
}
