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
        Value Evaluate(string expression, IReadOnlyContext scope) =>
            evaluator.EvaluateNode(getExpression(expression), scope, budget);

        RenderNodes(nodes, result, Evaluate, context, budget);
        budget.CancellationToken.ThrowIfCancellationRequested();
        return result.ToString();
    }

    private static void RenderNodes(IReadOnlyList<Node> nodes, StringBuilder result,
        Func<string, IReadOnlyContext, Value> evaluate, IReadOnlyContext context, EvaluationBudget budget)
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
                    ValueText.Append(result, evaluate(placeholder.Expression, context), budget);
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
        Func<string, IReadOnlyContext, Value> evaluate, IReadOnlyContext context)
    {
        foreach (ConditionalBranch branch in conditional.Branches)
        {
            Directive directive = branch.Directive;
            if (evaluate(directive.Expression, context) is not Value.BooleanValue matches)
                throw new InvalidOperationException(
                    $"The {directive.Name} condition at position {directive.Position} must return a Boolean.");
            if (matches.Data)
                return branch.Body;
        }

        return conditional.ElseBody;
    }

    private static void RenderLoop(Loop loop, StringBuilder result,
        Func<string, IReadOnlyContext, Value> evaluate, IReadOnlyContext context, EvaluationBudget budget)
    {
        (IEnumerable<Value> Items, int Count) collection = evaluate(loop.Collection, context) switch
        {
            Value.ArrayValue array => (array.Data, array.Data.Length),
            Value.ObjectValue obj => (obj.Data.Select(pair => Value.Object(new Dictionary<string, Value>
            {
                ["Key"] = Value.From(pair.Key),
                ["Value"] = pair.Value
            })), obj.Data.Count),
            _ => throw new InvalidOperationException($"The for expression at position {loop.Position} must return a collection.")
        };

        if (collection.Count == 0)
        {
            RenderNodes(loop.EmptyBody, result, evaluate, context, budget);
            return;
        }

        var loopContext = new Context(context);
        int index = 0;
        foreach (Value item in collection.Items)
        {
            budget.ChargeIteration();
            loopContext.Set(loop.Variable, item);
            loopContext.Set(LoopMetadataName, Value.Object(new Dictionary<string, Value>
            {
                ["index"] = Value.From(index + 1L),
                ["first"] = Value.From(index == 0),
                ["last"] = Value.From(index == collection.Count - 1)
            }));
            RenderNodes(loop.Body, result, evaluate, loopContext, budget);
            index++;
        }
    }
}
