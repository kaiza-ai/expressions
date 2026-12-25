namespace Kaiza.Expressions;

internal abstract record ExpressionNode;

internal sealed record LiteralNode(object? Value) : ExpressionNode;

internal sealed record ArrayLiteralNode(IReadOnlyList<ExpressionNode> Elements) : ExpressionNode;

internal sealed record VariableNode(string Name, IReadOnlyList<ContextAccess> Path) : ExpressionNode;

internal abstract record ContextAccess;

internal sealed record MemberAccess(string Name, bool NullSafe) : ContextAccess;

internal sealed record IndexAccess(ExpressionNode Index) : ContextAccess;

internal sealed record UnaryNode(TokenKind Operator, ExpressionNode Operand) : ExpressionNode;

internal sealed record BinaryNode(ExpressionNode Left, TokenKind Operator, ExpressionNode Right)
    : ExpressionNode;

internal sealed record FunctionCallNode(string Name, IReadOnlyList<ExpressionNode> Arguments)
    : ExpressionNode;

internal readonly record struct Token(TokenKind Kind, int Position, int Length, string? StringValue = null);

internal enum TokenKind
{
    End,
    Number,
    String,
    Identifier,
    True,
    False,
    Null,
    OpenParenthesis,
    CloseParenthesis,
    OpenBracket,
    CloseBracket,
    Comma,
    Dot,
    NullSafeDot,
    Pipe,
    Plus,
    Minus,
    Multiply,
    Divide,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    Equal,
    NotEqual,
    Not,
    And,
    Or,
    Coalesce
}
