using System.Globalization;
using System.Runtime.CompilerServices;

namespace Kaiza.Expressions;

internal sealed class ExpressionParser(string source, CancellationToken cancellationToken)
{
    private const int PipePrecedence = 7;
    private const int UnaryPrecedence = 8;
    private readonly ExpressionLexer _lexer = new(source, cancellationToken);
    private Token _current;

    public ExpressionNode Parse()
    {
        _current = _lexer.Read();
        ExpressionNode expression = ParseExpression();
        if (_current.Kind != TokenKind.End)
            throw Expected("end of expression");

        return expression;
    }

    private ExpressionNode ParseExpression(int minimumPrecedence = 1)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Expected("a less deeply nested expression");

        ExpressionNode left = ParseOperand();
        for (int precedence = GetPrecedence(_current.Kind);
             precedence >= minimumPrecedence;
             precedence = GetPrecedence(_current.Kind))
        {
            TokenKind operation = Advance().Kind;
            if (operation == TokenKind.Pipe)
            {
                left = ParsePipe(left);
                continue;
            }

            ExpressionNode right = ParseExpression(precedence + 1);
            left = new BinaryNode(left, operation, right);
        }

        return left;
    }

    private FunctionCallNode ParsePipe(ExpressionNode input)
    {
        if (_current.Kind != TokenKind.Identifier)
            throw Expected("a function name");

        Token nameToken = Advance();
        string name = source.Substring(nameToken.Position, nameToken.Length);
        return _current.Kind == TokenKind.OpenParenthesis
            ? ParseFunctionCall(name, input)
            : new FunctionCallNode(name, [input]);
    }

    private FunctionCallNode ParseFunctionCall(string name, ExpressionNode? pipedInput = null)
    {
        var arguments = new List<ExpressionNode>();
        if (pipedInput is not null)
            arguments.Add(pipedInput);

        Advance();
        ParseExpressionList(arguments, TokenKind.CloseParenthesis, "',' or ')'");
        if (arguments.Count == 0)
            throw Expected("a function input");
        Advance();

        return new FunctionCallNode(name, arguments);
    }

    private ArrayLiteralNode ParseArrayLiteral()
    {
        var elements = new List<ExpressionNode>();
        Advance();
        ParseExpressionList(elements, TokenKind.CloseBracket, "',' or ']'");
        Advance();

        return new ArrayLiteralNode(elements);
    }

    private void ParseExpressionList(List<ExpressionNode> expressions, TokenKind closingToken, string expected)
    {
        if (_current.Kind == closingToken)
            return;

        expressions.Add(ParseExpression());
        while (_current.Kind == TokenKind.Comma)
        {
            Advance();
            expressions.Add(ParseExpression());
        }

        if (_current.Kind != closingToken)
            throw Expected(expected);
    }

    private ExpressionNode ParseOperand()
    {
        Token token = _current;
        switch (token.Kind)
        {
            case TokenKind.Plus:
            case TokenKind.Minus:
            case TokenKind.Not:
                Advance();
                return new UnaryNode(token.Kind, ParseExpression(UnaryPrecedence));
            case TokenKind.OpenParenthesis:
                Advance();
                ExpressionNode expression = ParseExpression();
                if (_current.Kind != TokenKind.CloseParenthesis)
                    throw Expected("')'");
                Advance();
                return expression;
            case TokenKind.OpenBracket:
                return ParseArrayLiteral();
            case TokenKind.Number:
                if (!decimal.TryParse(source.AsSpan(token.Position, token.Length),
                        NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number))
                {
                    throw new SourceSyntaxException("Invalid decimal number", token.Position, token.Length);
                }
                Advance();
                return new LiteralNode(number);
            case TokenKind.String:
                Advance();
                return new LiteralNode(token.StringValue);
            case TokenKind.Identifier:
                return ParseNamedOperand();
            case TokenKind.True:
            case TokenKind.False:
                Advance();
                return new LiteralNode(token.Kind == TokenKind.True);
            case TokenKind.Null:
                Advance();
                return new LiteralNode(null);
            default:
                throw Expected("an operand");
        }
    }

    private ExpressionNode ParseNamedOperand()
    {
        Token root = Advance();
        string name = source.Substring(root.Position, root.Length);
        if (_current.Kind == TokenKind.OpenParenthesis)
            return ParseFunctionCall(name);

        if (_current.Kind is not (TokenKind.Dot or TokenKind.OpenBracket))
            return new VariableNode(name, Array.Empty<ContextAccess>());

        var path = new List<ContextAccess>();
        while (_current.Kind is TokenKind.Dot or TokenKind.OpenBracket)
        {
            if (Advance().Kind == TokenKind.OpenBracket)
            {
                ExpressionNode index = ParseExpression();
                if (_current.Kind != TokenKind.CloseBracket)
                    throw Expected("']'");

                Advance();
                path.Add(new IndexAccess(index));
                continue;
            }

            if (_current.Kind is not (TokenKind.Identifier or TokenKind.True or TokenKind.False or TokenKind.Null))
                throw Expected("a member name");

            Token member = Advance();
            path.Add(new MemberAccess(source.Substring(member.Position, member.Length)));
        }

        return new VariableNode(name, path);
    }

    private Token Advance()
    {
        Token previous = _current;
        _current = _lexer.Read();
        return previous;
    }

    private SourceSyntaxException Expected(string expected) =>
        new($"Expected {expected}", _current.Position, _current.Length);

    private static int GetPrecedence(TokenKind kind) => kind switch
    {
        TokenKind.Or => 1,
        TokenKind.And => 2,
        TokenKind.Equal or TokenKind.NotEqual => 3,
        TokenKind.Less or TokenKind.LessOrEqual or TokenKind.Greater or TokenKind.GreaterOrEqual => 4,
        TokenKind.Plus or TokenKind.Minus => 5,
        TokenKind.Multiply or TokenKind.Divide => 6,
        TokenKind.Pipe => PipePrecedence,
        _ => 0
    };
}
