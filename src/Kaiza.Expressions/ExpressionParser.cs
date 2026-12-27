using System.Globalization;
using System.Runtime.CompilerServices;
using Kaiza.Expressions.Functions;

namespace Kaiza.Expressions;

internal sealed class ExpressionParser(string source, CancellationToken cancellationToken)
{
    private const int ConditionalPrecedence = 1;
    private const int PipePrecedence = 9;
    private const int UnaryPrecedence = 10;
    private static readonly string[] TimestampFormats =
        ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];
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

    private ExpressionNode ParseExpression(int minimumPrecedence = ConditionalPrecedence)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Expected("a less deeply nested expression");

        ExpressionNode left = ParseAccessPath(ParseOperand());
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

            // Coalescing is right-associative.
            ExpressionNode right = ParseExpression(operation == TokenKind.Coalesce ? precedence : precedence + 1);
            left = new BinaryNode(left, operation, right);
        }

        if (minimumPrecedence > ConditionalPrecedence || _current.Kind != TokenKind.QuestionMark)
            return left;

        Advance();
        ExpressionNode whenTrue = ParseExpression();
        if (_current.Kind != TokenKind.Colon)
            throw Expected("':'");

        Advance();
        return new ConditionalNode(left, whenTrue, ParseExpression());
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

    private ObjectLiteralNode ParseObjectLiteral()
    {
        Advance();
        if (_current.Kind == TokenKind.CloseBrace)
        {
            Advance();
            return new ObjectLiteralNode([]);
        }

        var properties = new List<ObjectProperty>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            Token key = _current;
            string name = key.Kind switch
            {
                TokenKind.String => key.StringValue!,
                _ when IsPropertyName(key) => source.Substring(key.Position, key.Length),
                _ => throw Expected("an object key")
            };

            if (!keys.Add(name))
                throw new SourceSyntaxException($"Duplicate object key '{name}'", key.Position, key.Length);

            Advance();
            if (_current.Kind != TokenKind.Colon)
                throw Expected("':'");

            Advance();
            properties.Add(new ObjectProperty(name, ParseExpression()));

            if (_current.Kind == TokenKind.CloseBrace)
            {
                Advance();
                return new ObjectLiteralNode(properties);
            }
            if (_current.Kind != TokenKind.Comma)
                throw Expected("',' or '}'");

            Advance();
        }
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
                // The magnitude of Int64.MinValue does not fit in a signed integer.
                if (token.Kind == TokenKind.Minus && _current.Kind == TokenKind.Number &&
                    ulong.TryParse(source.AsSpan(_current.Position, _current.Length), NumberStyles.None,
                        CultureInfo.InvariantCulture, out ulong magnitude) &&
                    magnitude == (ulong)long.MaxValue + 1)
                {
                    Advance();
                    return new LiteralNode(Value.From(long.MinValue));
                }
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
            case TokenKind.OpenBrace:
                return ParseObjectLiteral();
            case TokenKind.Number:
                var digits = source.AsSpan(token.Position, token.Length);
                if (long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long integer))
                {
                    Advance();
                    return new LiteralNode(Value.From(integer));
                }
                if (!decimal.TryParse(digits,
                        NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number))
                {
                    throw new SourceSyntaxException("Invalid decimal number", token.Position, token.Length);
                }
                Advance();
                return new LiteralNode(Value.From(number));
            case TokenKind.String:
                Advance();
                return new LiteralNode(Value.From(token.StringValue));
            case TokenKind.Date:
                return ParseDateLiteral(token);
            case TokenKind.Duration:
                if (!DurationFunctions.TryParseDurationText(token.StringValue!, out TimeSpan duration))
                    throw new SourceSyntaxException("Invalid duration literal", token.Position, token.Length);

                Advance();
                return new LiteralNode(Value.From(duration));
            case TokenKind.Identifier:
                return ParseNamedOperand();
            case TokenKind.True:
            case TokenKind.False:
                Advance();
                return new LiteralNode(Value.From(token.Kind == TokenKind.True));
            case TokenKind.Null:
                Advance();
                return new LiteralNode(Value.Null);
            default:
                throw Expected("an operand");
        }
    }

    private LiteralNode ParseDateLiteral(Token token)
    {
        ReadOnlySpan<char> text = token.StringValue.AsSpan();
        const DateTimeStyles styles = DateTimeStyles.AssumeUniversal;
        DateTimeOffset date;
        if (text.Length == 10)
        {
            if (!DateTimeOffset.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, styles, out date))
                throw new SourceSyntaxException("Invalid date literal. Expected yyyy-MM-dd", token.Position, token.Length);
        }
        else
        {
            int offsetStart = GetTimestampOffsetStart(text);
            if (offsetStart < 16 || text[10] != 'T' || text[offsetStart - 1] == '.' ||
                !DateTimeOffset.TryParseExact(text, TimestampFormats, CultureInfo.InvariantCulture, styles, out date))
            {
                throw new SourceSyntaxException("Invalid date literal. Expected a date or an ISO timestamp with Z or ±HH:mm",
                    token.Position, token.Length);
            }
        }

        Advance();
        return new LiteralNode(Value.From(date));
    }

    private static int GetTimestampOffsetStart(ReadOnlySpan<char> text)
    {
        if (!text.IsEmpty && text[^1] == 'Z')
            return text.Length - 1;

        if (text.Length >= 6 && text[^6] is '+' or '-' && text[^3] == ':' &&
            char.IsAsciiDigit(text[^5]) && char.IsAsciiDigit(text[^4]) &&
            char.IsAsciiDigit(text[^2]) && char.IsAsciiDigit(text[^1]))
        {
            return text.Length - 6;
        }

        return -1;
    }

    private ExpressionNode ParseNamedOperand()
    {
        Token root = Advance();
        string name = source.Substring(root.Position, root.Length);
        return _current.Kind == TokenKind.OpenParenthesis
            ? ParseFunctionCall(name)
            : new VariableNode(name);
    }

    private ExpressionNode ParseAccessPath(ExpressionNode receiver)
    {
        if (!IsPathAccess(_current.Kind))
            return receiver;

        var path = new List<AccessSegment>();
        while (IsPathAccess(_current.Kind))
        {
            TokenKind access = Advance().Kind;
            if (access == TokenKind.OpenBracket)
            {
                ExpressionNode index = ParseExpression();
                if (_current.Kind != TokenKind.CloseBracket)
                    throw Expected("']'");

                Advance();
                path.Add(new IndexAccess(index));
                continue;
            }

            if (!IsPropertyName(_current))
                throw Expected("a member name");

            Token member = Advance();
            path.Add(new MemberAccess(source.Substring(member.Position, member.Length), access == TokenKind.NullSafeDot));
        }

        return new AccessPathNode(receiver, path);
    }

    private bool IsPropertyName(Token token) => token.Kind switch
    {
        TokenKind.Identifier or TokenKind.True or TokenKind.False or TokenKind.Null => true,
        // Only the keyword spellings of the Boolean operators can be property names.
        TokenKind.And or TokenKind.Or or TokenKind.Not => char.IsLetter(source[token.Position]),
        _ => false
    };

    private static bool IsPathAccess(TokenKind kind) =>
        kind is TokenKind.Dot or TokenKind.NullSafeDot or TokenKind.OpenBracket;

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
        TokenKind.Coalesce => 2,
        TokenKind.Or => 3,
        TokenKind.And => 4,
        TokenKind.Equal or TokenKind.NotEqual => 5,
        TokenKind.Less or TokenKind.LessOrEqual or TokenKind.Greater or TokenKind.GreaterOrEqual => 6,
        TokenKind.Plus or TokenKind.Minus => 7,
        TokenKind.Multiply or TokenKind.Divide => 8,
        TokenKind.Pipe => PipePrecedence,
        _ => 0
    };
}
