namespace Kaiza.Expressions;

internal abstract record ExpressionNode;

internal sealed record LiteralNode(Value Value) : ExpressionNode;

internal sealed record ArrayLiteralNode(IReadOnlyList<ExpressionNode> Elements) : ExpressionNode;

internal sealed record ObjectLiteralNode(IReadOnlyList<ObjectProperty> Properties) : ExpressionNode;

internal sealed record ObjectProperty(string Name, ExpressionNode Value);

internal sealed record VariableNode(string Name) : ExpressionNode;

internal sealed record AccessPathNode(ExpressionNode Receiver, IReadOnlyList<AccessSegment> Segments) : ExpressionNode;

internal abstract record AccessSegment;

internal sealed record MemberAccess(string Name, bool NullSafe) : AccessSegment;

internal sealed record IndexAccess(ExpressionNode Index) : AccessSegment;

internal sealed record UnaryNode(TokenKind Operator, ExpressionNode Operand) : ExpressionNode;

internal sealed record BinaryNode(ExpressionNode Left, TokenKind Operator, ExpressionNode Right)
    : ExpressionNode;

internal sealed record ConditionalNode(ExpressionNode Condition, ExpressionNode WhenTrue, ExpressionNode WhenFalse)
    : ExpressionNode;

internal sealed record FunctionCallNode(string Name, IReadOnlyList<ExpressionNode> Arguments)
    : ExpressionNode;

internal readonly record struct Token(TokenKind Kind, int Position, int Length, string? StringValue = null);

internal enum TokenKind
{
    End,
    Number,
    String,
    Date,
    Duration,
    Identifier,
    True,
    False,
    Null,
    OpenParenthesis,
    CloseParenthesis,
    OpenBracket,
    CloseBracket,
    OpenBrace,
    CloseBrace,
    QuestionMark,
    Colon,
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
