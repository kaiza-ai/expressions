namespace Kaiza.Expressions;

internal static class TemplateSyntax
{
    internal abstract record Node;
    internal sealed record Text(string Value) : Node;
    internal sealed record Placeholder(string Expression) : Node;
    internal sealed record Conditional(IReadOnlyList<ConditionalBranch> Branches, IReadOnlyList<Node> ElseBody) : Node;
    internal sealed record ConditionalBranch(Directive Directive, IReadOnlyList<Node> Body);
    internal sealed record Loop(string Variable, string Collection, int Position, IReadOnlyList<Node> Body,
        IReadOnlyList<Node> EmptyBody) : Node;
    internal sealed record Directive(string Name, string Expression, SourceSpan Span, int ExpressionStart)
    {
        internal int Position => Span.Start;

        internal SourceSyntaxException Error(string detail) => new(detail, Span.Start, Span.Length);
    }

}
