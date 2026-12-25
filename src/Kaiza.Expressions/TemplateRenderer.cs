using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Kaiza.Expressions;

internal static class TemplateRenderer
{
    private const string LoopMetadataName = "loop";

    internal static string Render(string template, Func<ExpressionNode, Func<string, object?>, object?> evaluate,
        Func<string, object?> resolveContext, EvaluationBudget budget)
    {
        IReadOnlyList<Node> nodes = new Parser(template, budget.CancellationToken).Parse();
        var result = new StringBuilder(Math.Min(template.Length, budget.MaxTemplateOutputLength));
        var locals = new Dictionary<string, object?>(StringComparer.Ordinal);
        var expressions = new Dictionary<string, ExpressionNode>(ReferenceEqualityComparer.Instance);

        object? Resolve(string name) => locals.TryGetValue(name, out object? value) ? value : resolveContext(name);
        Func<string, object?> resolve = Resolve;
        object? Evaluate(string expression)
        {
            if (!expressions.TryGetValue(expression, out ExpressionNode? node))
            {
                node = new ExpressionParser(expression, budget.CancellationToken).Parse();
                expressions.Add(expression, node);
            }

            return evaluate(node, resolve);
        }

        RenderNodes(nodes, result, Evaluate, locals, budget);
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

    private abstract record Node;
    private sealed record Text(string Value) : Node;
    private sealed record Placeholder(string Expression) : Node;
    private sealed record Conditional(IReadOnlyList<ConditionalBranch> Branches, IReadOnlyList<Node> ElseBody) : Node;
    private sealed record ConditionalBranch(Directive Directive, IReadOnlyList<Node> Body);
    private sealed record Loop(string Variable, string Collection, int Position, IReadOnlyList<Node> Body,
        IReadOnlyList<Node> EmptyBody) : Node;
    private sealed record Directive(string Name, string Expression, int Position);

    private sealed class Parser(string template, CancellationToken cancellationToken)
    {
        private int _position;

        internal IReadOnlyList<Node> Parse()
        {
            IReadOnlyList<Node> nodes = ReadNodes(out Directive? closing);
            if (closing is not null)
                throw new FormatException($"Unexpected {closing.Name} at position {closing.Position}.");

            return nodes;
        }

        private IReadOnlyList<Node> ReadNodes(out Directive? closing)
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new FormatException($"The template is too deeply nested at position {_position}.");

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

                bool isPlaceholder = template[opening + 1] == '{';
                int start = opening + 2;
                int end = FindTagEnd(template, start, isPlaceholder ? '}' : '%', cancellationToken);
                if (end < 0)
                {
                    string kind = isPlaceholder ? "placeholder" : "tag";
                    throw new FormatException($"Unclosed template {kind} at position {opening}.");
                }

                _position = end + 2;
                if (isPlaceholder)
                {
                    nodes.Add(new Placeholder(template[start..end]));
                    continue;
                }

                ReadOnlySpan<char> content = template.AsSpan(start, end - start).Trim();
                string name = ReadWord(ref content);
                var directive = new Directive(name, content.ToString(), opening);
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
                        throw new FormatException($"Invalid template directive at position {opening}.");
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
                    throw new FormatException($"Expected a condition for {directive.Name} at position {directive.Position}.");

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
                throw new FormatException($"Expected a for variable and collection expression at position {opening.Position}.");
            if (variable == LoopMetadataName)
                throw new FormatException($"The name 'loop' is reserved for loop metadata at position {opening.Position}.");

            IReadOnlyList<Node> body = ReadNodes(out Directive? closing);
            IReadOnlyList<Node> emptyBody = ReadElseBody(opening, closing, "endfor");
            return new Loop(variable, expression.ToString(), opening.Position, body, emptyBody);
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
                throw new FormatException($"Missing {expected} for {opening.Name} block at position {opening.Position}.");
            if (closing.Name != expected)
                throw new FormatException($"Unexpected {closing.Name} at position {closing.Position}. Expected {expected}.");
        }
    }

    private static int FindTag(string template, int start, CancellationToken cancellationToken)
    {
        for (int index = start; index < template.Length - 1; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (template[index] == '{' && template[index + 1] is '{' or '%')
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
            else if (character is '\'' or '"')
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
