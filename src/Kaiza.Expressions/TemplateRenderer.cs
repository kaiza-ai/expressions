using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Kaiza.Expressions;

internal static class TemplateRenderer
{
    private const string LoopMetadataName = "loop";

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

    internal static string Render(string template, Func<ExpressionNode, Func<string, object?>, object?> evaluate,
        Func<string, object?> resolveContext, EvaluationBudget budget)
    {
        IReadOnlyList<Node> nodes = new Parser(template, budget.CancellationToken).Parse();
        var expressions = new Dictionary<string, ExpressionNode>(ReferenceEqualityComparer.Instance);
        ExpressionNode GetExpression(string expression)
        {
            if (!expressions.TryGetValue(expression, out ExpressionNode? node))
            {
                node = ExpressionEvaluator.ParseSyntax(expression, budget.CancellationToken);
                expressions.Add(expression, node);
            }

            return node;
        }

        return Render(nodes, template.Length, GetExpression, evaluate, resolveContext, budget);
    }

    internal static string Render(ParsedTemplate template, Func<ExpressionNode, Func<string, object?>, object?> evaluate,
        Func<string, object?> resolveContext, EvaluationBudget budget) =>
        Render(template.Nodes, template.SourceLength, expression => template.Expressions[expression],
            evaluate, resolveContext, budget);

    private static string Render(IReadOnlyList<Node> nodes, int sourceLength, Func<string, ExpressionNode> getExpression,
        Func<ExpressionNode, Func<string, object?>, object?> evaluate, Func<string, object?> resolveContext,
        EvaluationBudget budget)
    {
        var result = new StringBuilder(Math.Min(sourceLength, budget.MaxTemplateOutputLength));
        var locals = new Dictionary<string, object?>(StringComparer.Ordinal);
        object? Resolve(string name) => locals.TryGetValue(name, out object? value) ? value : resolveContext(name);
        Func<string, object?> resolve = Resolve;

        RenderNodes(nodes, result, expression => evaluate(getExpression(expression), resolve), locals, budget);
        budget.CancellationToken.ThrowIfCancellationRequested();
        return result.ToString();
    }

    private static void RenderNodes(IReadOnlyList<Node> nodes, StringBuilder result,
        Func<string, object?> evaluate, Dictionary<string, object?> locals, EvaluationBudget budget)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new InvalidOperationException("The template is too deeply nested to render.");

        foreach (Node node in nodes)
        {
            budget.ChargeSteps();
            switch (node)
            {
                case Text text:
                    Append(result, text.Value, budget);
                    break;
                case Placeholder placeholder:
                    Append(result, Convert.ToString(evaluate(placeholder.Expression), CultureInfo.InvariantCulture), budget);
                    break;
                case Conditional conditional:
                    RenderNodes(SelectBranch(conditional, evaluate), result, evaluate, locals, budget);
                    break;
                case Loop loop:
                    RenderLoop(loop, result, evaluate, locals, budget);
                    break;
            }
        }
    }

    private static void Append(StringBuilder result, string? value, EvaluationBudget budget)
    {
        budget.CheckOutput(result.Length, value?.Length ?? 0);
        result.Append(value);
    }

    private static IReadOnlyList<Node> SelectBranch(Conditional conditional, Func<string, object?> evaluate)
    {
        foreach (ConditionalBranch branch in conditional.Branches)
        {
            Directive directive = branch.Directive;
            if (evaluate(directive.Expression) is not bool matches)
                throw new InvalidOperationException(
                    $"The {directive.Name} condition at position {directive.Position} must return a Boolean.");
            if (matches)
                return branch.Body;
        }

        return conditional.ElseBody;
    }

    private static void RenderLoop(Loop loop, StringBuilder result,
        Func<string, object?> evaluate, Dictionary<string, object?> locals, EvaluationBudget budget)
    {
        if (evaluate(loop.Collection) is not IEnumerable items || items is string)
            throw new InvalidOperationException($"The for expression at position {loop.Position} must return a collection.");

        bool hadPreviousValue = locals.TryGetValue(loop.Variable, out object? previousValue);
        bool hadOuterLoop = locals.TryGetValue(LoopMetadataName, out object? outerLoop);
        budget.CancellationToken.ThrowIfCancellationRequested();
        IEnumerator enumerator = items.GetEnumerator();
        try
        {
            bool hasItem = MoveNext(enumerator, budget.CancellationToken);
            if (!hasItem)
            {
                RenderNodes(loop.EmptyBody, result, evaluate, locals, budget);
                return;
            }

            for (long index = 1; hasItem; index++)
            {
                budget.ChargeIteration();
                locals[loop.Variable] = enumerator.Current;
                hasItem = MoveNext(enumerator, budget.CancellationToken);
                locals[LoopMetadataName] = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["index"] = index,
                    ["first"] = index == 1,
                    ["last"] = !hasItem
                };
                RenderNodes(loop.Body, result, evaluate, locals, budget);
            }
        }
        finally
        {
            RestoreLocal(locals, loop.Variable, hadPreviousValue, previousValue);
            RestoreLocal(locals, LoopMetadataName, hadOuterLoop, outerLoop);
            (enumerator as IDisposable)?.Dispose();
        }
    }

    private static bool MoveNext(IEnumerator enumerator, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool hasItem = enumerator.MoveNext();
        cancellationToken.ThrowIfCancellationRequested();
        return hasItem;
    }

    private static void RestoreLocal(Dictionary<string, object?> locals, string name, bool existed, object? value)
    {
        if (existed)
            locals[name] = value;
        else
            locals.Remove(name);
    }

    internal abstract record Node;
    private sealed record Text(string Value) : Node;
    private sealed record Placeholder(string Expression) : Node;
    private sealed record Conditional(IReadOnlyList<ConditionalBranch> Branches, IReadOnlyList<Node> ElseBody) : Node;
    private sealed record ConditionalBranch(Directive Directive, IReadOnlyList<Node> Body);
    private sealed record Loop(string Variable, string Collection, int Position, IReadOnlyList<Node> Body,
        IReadOnlyList<Node> EmptyBody) : Node;
    private sealed record Directive(string Name, string Expression, SourceSpan Span, int ExpressionStart)
    {
        internal int Position => Span.Start;

        internal SourceSyntaxException Error(string detail) => new(detail, Span.Start, Span.Length);
    }

    private sealed class Parser(string template, CancellationToken cancellationToken,
        Action<string, int>? onExpression = null)
    {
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

                if (opening > _position)
                    nodes.Add(new Text(template[_position..opening]));

                char tag = template[opening + 1];
                int start = opening + 2;
                int end = FindTagEnd(template, start, tag == '{' ? '}' : tag, cancellationToken);
                if (end < 0)
                {
                    string kind = tag switch { '{' => "placeholder", '#' => "comment", _ => "tag" };
                    throw new SourceSyntaxException($"Unclosed template {kind}", opening, 2);
                }

                _position = end + 2;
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
                    new SourceSpan(opening, _position - opening), contentEnd - content.Length);
                switch (directive.Name)
                {
                    case "if":
                        nodes.Add(ReadConditional(directive));
                        break;
                    case "for":
                        nodes.Add(ReadLoop(directive));
                        break;
                    case "elif":
                    case "else" or "endif" or "endfor" when content.IsEmpty:
                        closing = directive;
                        return nodes;
                    default:
                        throw directive.Error("Invalid template directive");
                }
            }

            closing = null;
            return nodes;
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
            else if (character == closingPrefix && template[index + 1] == '}')
            {
                return index;
            }
        }

        return -1;
    }
}
