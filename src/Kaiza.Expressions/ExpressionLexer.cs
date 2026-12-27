using System.Text;

namespace Kaiza.Expressions;

internal sealed class ExpressionLexer(string source, CancellationToken cancellationToken)
{
    private int _position;

    public Token Read()
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (_position < source.Length && char.IsWhiteSpace(source[_position]))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _position++;
        }

        int start = _position;
        if (start == source.Length)
            return new Token(TokenKind.End, start, 0);

        char character = source[_position++];
        if (character is '\'' or '"')
            return ReadString(character, start);
        if (character == '@' && Match('\''))
            return ReadString('\'', start, TokenKind.Date);
        if (character == '#' && Match('\''))
            return ReadString('\'', start, TokenKind.Duration);

        TokenKind kind;

        if (char.IsAsciiDigit(character) || (character == '.' && IsNextDigit()))
        {
            ReadDigits();
            if (character != '.' && Match('.'))
                ReadDigits();

            kind = TokenKind.Number;
        }
        else if (IsIdentifierStart(character))
        {
            while (_position < source.Length && IsIdentifierPart(source[_position]))
            {
                cancellationToken.ThrowIfCancellationRequested();
                _position++;
            }

            kind = GetWordKind(source.AsSpan(start, _position - start));
        }
        else
        {
            kind = character switch
            {
                '(' => TokenKind.OpenParenthesis,
                ')' => TokenKind.CloseParenthesis,
                '[' => TokenKind.OpenBracket,
                ']' => TokenKind.CloseBracket,
                '{' => TokenKind.OpenBrace,
                '}' => TokenKind.CloseBrace,
                ':' => TokenKind.Colon,
                ',' => TokenKind.Comma,
                '.' => TokenKind.Dot,
                '?' when Match('.') => TokenKind.NullSafeDot,
                '?' when Match('?') => TokenKind.Coalesce,
                '?' => TokenKind.QuestionMark,
                '|' => Match('|') ? TokenKind.Or : TokenKind.Pipe,
                '&' when Match('&') => TokenKind.And,
                '+' => TokenKind.Plus,
                '-' => TokenKind.Minus,
                '*' => TokenKind.Multiply,
                '/' => TokenKind.Divide,
                '<' => Match('=') ? TokenKind.LessOrEqual : TokenKind.Less,
                '>' => Match('=') ? TokenKind.GreaterOrEqual : TokenKind.Greater,
                '=' when Match('=') => TokenKind.Equal,
                '!' => Match('=') ? TokenKind.NotEqual : TokenKind.Not,
                _ => throw new SourceSyntaxException("Unexpected character", start, 1)
            };
        }

        return new Token(kind, start, _position - start);
    }

    private Token ReadString(char quote, int start, TokenKind kind = TokenKind.String)
    {
        var value = new StringBuilder();
        while (_position < source.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            char character = source[_position++];
            if (character == quote)
                return new Token(kind, start, _position - start, value.ToString());

            value.Append(character == '\\' ? ReadEscape() : character);
        }

        string literal = kind switch
        {
            TokenKind.Date => "date",
            TokenKind.Duration => "duration",
            _ => "string"
        };
        throw new SourceSyntaxException($"Unterminated {literal} literal", start, _position - start);
    }

    private char ReadEscape()
    {
        int start = _position - 1;
        if (_position == source.Length)
            throw new SourceSyntaxException("Incomplete string escape", start, 1);

        return source[_position++] switch
        {
            '\\' => '\\',
            '\'' => '\'',
            '"' => '"',
            'n' => '\n',
            'r' => '\r',
            't' => '\t',
            _ => throw new SourceSyntaxException("Invalid string escape", start, 2)
        };
    }

    internal static bool IsIdentifier(string name)
    {
        if (name.Length == 0 || !IsIdentifierStart(name[0]) || GetWordKind(name) != TokenKind.Identifier)
            return false;

        for (int index = 1; index < name.Length; index++)
        {
            if (!IsIdentifierPart(name[index]))
                return false;
        }

        return true;
    }

    private static bool IsIdentifierStart(char character) => char.IsLetter(character) || character == '_';

    private static bool IsIdentifierPart(char character) => char.IsLetterOrDigit(character) || character == '_';

    private static TokenKind GetWordKind(ReadOnlySpan<char> word) => word switch
    {
        "true" => TokenKind.True,
        "false" => TokenKind.False,
        "null" => TokenKind.Null,
        "and" => TokenKind.And,
        "or" => TokenKind.Or,
        "not" => TokenKind.Not,
        _ => TokenKind.Identifier
    };

    private bool Match(char character)
    {
        if (_position == source.Length || source[_position] != character)
            return false;

        _position++;
        return true;
    }

    private bool IsNextDigit() =>
        _position < source.Length && char.IsAsciiDigit(source[_position]);

    private void ReadDigits()
    {
        while (IsNextDigit())
        {
            cancellationToken.ThrowIfCancellationRequested();
            _position++;
        }
    }
}
