using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using static Kaiza.Expressions.TemplateSyntax;

namespace Kaiza.Expressions;

internal static class TemplateRenderer
{
    private const string LoopMetadataName = "loop";

    internal static string Render(ParsedTemplate template, Func<ExpressionNode, Func<string, object?>, object?> evaluate,
        Func<string, object?> resolveContext, EvaluationBudget budget) =>
        Render(template.Nodes, template.SourceLength, expression => template.Expressions[expression],
            evaluate, resolveContext, budget);

    internal static string Render(IReadOnlyList<Node> nodes, int sourceLength, Func<string, ExpressionNode> getExpression,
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

}
