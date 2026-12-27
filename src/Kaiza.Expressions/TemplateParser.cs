using System.Runtime.CompilerServices;
using static Kaiza.Expressions.TemplateSyntax;

namespace Kaiza.Expressions;

internal static class TemplateParser
{
    internal const string LoopMetadataName = "loop";

    internal static IReadOnlyList<Node> ParseNodes(string template, CancellationToken cancellationToken) =>
        new Parser(template, cancellationToken).Parse();

    internal static void ValidateSyntax(string template, CancellationToken cancellationToken,
        Action<string, int> validateExpression)
    {
        new Parser(template, cancellationToken, validateExpression).Parse();
    }

    internal static ParsedTemplate Parse(string template, CancellationToken cancellationToken)
    {
        var expressions = new Dictionary<string, ExpressionNode>(ReferenceEqualityComparer.Instance);
        void ParseEmbeddedExpression(string expression, int offset)
        {
            try
            {
                expressions.Add(expression, ExpressionEvaluator.ParseSyntax(expression, cancellationToken));
            }
            catch (SourceSyntaxException error)
            {
                throw new SourceSyntaxException(error.Detail, offset + error.Span.Start, error.Span.Length);
            }
        }

        IReadOnlyList<Node> nodes = new Parser(template, cancellationToken, ParseEmbeddedExpression).Parse();
        cancellationToken.ThrowIfCancellationRequested();
        return new ParsedTemplate(nodes, expressions, template.Length);
    }

    private sealed class Parser(string template, CancellationToken cancellationToken,
        Action<string, int>? onExpression = null)
    {
        private const char TrimMarker = '~';
        private int _position;

        internal IReadOnlyList<Node> Parse()
        {
            IReadOnlyList<Node> nodes = ReadNodes(out Directive? closing);
            if (closing is not null)
                throw closing.Error($"Unexpected {closing.Name}");

            return nodes;
        }

        private IReadOnlyList<Node> ReadNodes(out Directive? closing)
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new SourceSyntaxException("The template is too deeply nested", _position, 0);

            var nodes = new List<Node>();
            while (_position < template.Length)
            {
                int opening = FindTag(template, _position, cancellationToken);
                if (opening < 0)
                {
                    nodes.Add(new Text(template[_position..]));
                    _position = template.Length;
                    break;
                }

                char tag = template[opening + 1];
                int start = opening + 2;
                bool trimLeft = HasTrimMarker(start);
                AddText(nodes, _position, opening, trimLeft);
                if (trimLeft)
                    start++;

                int end = FindTagEnd(template, start, tag == '{' ? '}' : tag, cancellationToken);
                if (end < 0)
                {
                    string kind = tag switch { '{' => "placeholder", '#' => "comment", _ => "tag" };
                    throw new SourceSyntaxException($"Unclosed template {kind}", opening, 2);
                }

                int tagEnd = end + 2;
                bool trimRight = end > start && HasTrimMarker(end - 1);
                if (trimRight)
                    end--;
                _position = trimRight ? SkipWhitespace(tagEnd) : tagEnd;
                if (tag == '#')
                    continue;

                if (tag == '{')
                {
                    string expression = template[start..end];
                    onExpression?.Invoke(expression, start);
                    nodes.Add(new Placeholder(expression));
                    continue;
                }

                ReadOnlySpan<char> content = template.AsSpan(start, end - start).TrimEnd();
                int contentEnd = start + content.Length;
                content = content.TrimStart();
                string name = ReadWord(ref content);
                var directive = new Directive(name, content.ToString(),
                    new SourceSpan(opening, tagEnd - opening), contentEnd - content.Length);
                switch (directive.Name)
                {
                    case "if":
                        nodes.Add(ReadConditional(directive));
                        break;
                    case "for":
                        nodes.Add(ReadLoop(directive));
                        break;
                    case "raw" when content.IsEmpty:
                        ReadRaw(directive, nodes);
                        break;
                    case "elif":
                    case "else" or "endif" or "endfor" or "endraw" when content.IsEmpty:
                        closing = directive;
                        return nodes;
                    default:
                        throw directive.Error("Invalid template directive");
                }
            }

            closing = null;
            return nodes;
        }

        private void ReadRaw(Directive opening, List<Node> nodes)
        {
            const string endName = "endraw";
            for (int index = _position; index < template.Length - 1; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (template[index] != '{' || template[index + 1] != '%')
                    continue;

                int start = index + 2;
                bool trimLeft = HasTrimMarker(start);
                int name = SkipWhitespace(trimLeft ? start + 1 : start);
                if (!template.AsSpan(name).StartsWith(endName, StringComparison.Ordinal))
                    continue;

                int end = SkipWhitespace(name + endName.Length);
                bool trimRight = HasTrimMarker(end);
                if (trimRight)
                    end++;
                if (end >= template.Length - 1 || template[end] != '%' || template[end + 1] != '}')
                    continue;

                AddText(nodes, _position, index, trimLeft);
                int tagEnd = end + 2;
                _position = trimRight ? SkipWhitespace(tagEnd) : tagEnd;
                return;
            }

            throw opening.Error("Missing endraw for raw block");
        }

        private bool HasTrimMarker(int position) => position < template.Length && template[position] == TrimMarker;

        private int SkipWhitespace(int position)
        {
            while (position < template.Length && char.IsWhiteSpace(template[position]))
            {
                cancellationToken.ThrowIfCancellationRequested();
                position++;
            }

            return position;
        }

        private void AddText(List<Node> nodes, int start, int end, bool trimEnd)
        {
            if (trimEnd)
            {
                while (end > start && char.IsWhiteSpace(template[end - 1]))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    end--;
                }
            }

            if (end > start)
                nodes.Add(new Text(template[start..end]));
        }

        private Conditional ReadConditional(Directive opening)
        {
            var branches = new List<ConditionalBranch>();
            Directive directive = opening;
            Directive? closing;
            while (true)
            {
                if (directive.Expression.Length == 0)
                    throw directive.Error($"Expected a condition for {directive.Name}");

                onExpression?.Invoke(directive.Expression, directive.ExpressionStart);
                branches.Add(new ConditionalBranch(directive, ReadNodes(out closing)));
                if (closing?.Name != "elif")
                    break;

                directive = closing;
            }

            return new Conditional(branches, ReadElseBody(opening, closing, "endif"));
        }

        private Loop ReadLoop(Directive opening)
        {
            ReadOnlySpan<char> expression = opening.Expression;
            string variable = ReadWord(ref expression);
            if (!ExpressionLexer.IsIdentifier(variable) || ReadWord(ref expression) != "in" || expression.IsEmpty)
                throw opening.Error("Expected a for variable and collection expression");
            if (variable == LoopMetadataName)
                throw opening.Error("The name 'loop' is reserved for loop metadata");

            string collection = expression.ToString();
            onExpression?.Invoke(collection, opening.ExpressionStart + opening.Expression.Length - collection.Length);
            IReadOnlyList<Node> body = ReadNodes(out Directive? closing);
            IReadOnlyList<Node> emptyBody = ReadElseBody(opening, closing, "endfor");
            return new Loop(variable, collection, opening.Position, body, emptyBody);
        }

        private IReadOnlyList<Node> ReadElseBody(Directive opening, Directive? closing, string endTag)
        {
            IReadOnlyList<Node> elseBody = Array.Empty<Node>();
            if (closing?.Name == "else")
                elseBody = ReadNodes(out closing);

            RequireClosing(opening, closing, endTag);
            return elseBody;
        }

        private static string ReadWord(ref ReadOnlySpan<char> content)
        {
            int length = 0;
            while (length < content.Length && !char.IsWhiteSpace(content[length]))
                length++;

            string word = content[..length].ToString();
            content = content[length..].TrimStart();
            return word;
        }

        private static void RequireClosing(Directive opening, Directive? closing, string expected)
        {
            if (closing is null)
                throw opening.Error($"Missing {expected} for {opening.Name} block");
            if (closing.Name != expected)
                throw closing.Error($"Unexpected {closing.Name} (expected {expected})");
        }
    }

    private static int FindTag(string template, int start, CancellationToken cancellationToken)
    {
        for (int index = start; index < template.Length - 1; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (template[index] == '{' && template[index + 1] is '{' or '%' or '#')
                return index;
        }

        return -1;
    }

    private static int FindTagEnd(string template, int start, char closingPrefix, CancellationToken cancellationToken)
    {
        char quote = '\0';
        int objectDepth = 0;
        for (int index = start; index < template.Length - 1; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            char character = template[index];
            if (quote != '\0')
            {
                if (character == '\\')
                    index++;
                else if (character == quote)
                    quote = '\0';
            }
            else if (closingPrefix != '#' && character is ('\'' or '"'))
            {
                quote = character;
            }
            else if (closingPrefix == '}' && character == '{')
            {
                objectDepth++;
            }
            else if (closingPrefix == '}' && character == '}' && objectDepth > 0)
            {
                objectDepth--;
            }
            else if (character == closingPrefix && template[index + 1] == '}')
            {
                return index;
            }
        }

        return -1;
    }
}
