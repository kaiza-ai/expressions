using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using static Kaiza.Expressions.TemplateSyntax;

namespace Kaiza.Expressions;

internal static class TemplateRenderer
{
    private const string LoopMetadataName = "loop";

    internal static string Render(ParsedTemplate template, ExpressionEvaluator evaluator,
        IReadOnlyContext context, EvaluationBudget budget) =>
        Render(template.Nodes, template.SourceLength, expression => template.Expressions[expression],
            evaluator, context, budget);

    internal static string Render(IReadOnlyList<Node> nodes, int sourceLength, Func<string, ExpressionNode> getExpression,
        ExpressionEvaluator evaluator, IReadOnlyContext context,
        EvaluationBudget budget)
    {
        var result = new StringBuilder(Math.Min(sourceLength, budget.MaxTemplateOutputLength));
        object? Evaluate(string expression, IReadOnlyContext scope) =>
            evaluator.EvaluateNode(getExpression(expression), scope, budget);

        RenderNodes(nodes, result, Evaluate, context, budget);
        budget.CancellationToken.ThrowIfCancellationRequested();
        return result.ToString();
    }

    private static void RenderNodes(IReadOnlyList<Node> nodes, StringBuilder result,
        Func<string, IReadOnlyContext, object?> evaluate, IReadOnlyContext context, EvaluationBudget budget)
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
                    Append(result, Convert.ToString(evaluate(placeholder.Expression, context), CultureInfo.InvariantCulture), budget);
                    break;
                case Conditional conditional:
                    RenderNodes(SelectBranch(conditional, evaluate, context), result, evaluate, context, budget);
                    break;
                case Loop loop:
                    RenderLoop(loop, result, evaluate, context, budget);
                    break;
            }
        }
    }

    private static void Append(StringBuilder result, string? value, EvaluationBudget budget)
    {
        budget.CheckOutput(result.Length, value?.Length ?? 0);
        result.Append(value);
    }

    private static IReadOnlyList<Node> SelectBranch(Conditional conditional,
        Func<string, IReadOnlyContext, object?> evaluate, IReadOnlyContext context)
    {
        foreach (ConditionalBranch branch in conditional.Branches)
        {
            Directive directive = branch.Directive;
            if (evaluate(directive.Expression, context) is not bool matches)
                throw new InvalidOperationException(
                    $"The {directive.Name} condition at position {directive.Position} must return a Boolean.");
            if (matches)
                return branch.Body;
        }

        return conditional.ElseBody;
    }

    private static void RenderLoop(Loop loop, StringBuilder result,
        Func<string, IReadOnlyContext, object?> evaluate, IReadOnlyContext context, EvaluationBudget budget)
    {
        if (evaluate(loop.Collection, context) is not IEnumerable items || items is string)
            throw new InvalidOperationException($"The for expression at position {loop.Position} must return a collection.");

        budget.CancellationToken.ThrowIfCancellationRequested();
        IEnumerator enumerator = items.GetEnumerator();
        try
        {
            bool hasItem = MoveNext(enumerator, budget.CancellationToken);
            if (!hasItem)
            {
                RenderNodes(loop.EmptyBody, result, evaluate, context, budget);
                return;
            }

            var loopContext = new Context(context);
            for (long index = 1; hasItem; index++)
            {
                budget.ChargeIteration();
                loopContext.Set(loop.Variable, enumerator.Current);
                hasItem = MoveNext(enumerator, budget.CancellationToken);
                loopContext.Set(LoopMetadataName, new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["index"] = index,
                    ["first"] = index == 1,
                    ["last"] = !hasItem
                });
                RenderNodes(loop.Body, result, evaluate, loopContext, budget);
            }
        }
        finally
        {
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
}
