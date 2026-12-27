using System.Runtime.CompilerServices;
using System.Text;
using static Kaiza.Expressions.TemplateSyntax;

namespace Kaiza.Expressions;

internal sealed class TemplateRenderer
{
    private const string LoopMetadataName = "loop";
    private readonly StringBuilder _result;
    private readonly Func<string, ExpressionNode> _getExpression;
    private readonly ExpressionEvaluator _evaluator;
    private readonly CancellationToken _cancellationToken;
    private int _remainingIterations;

    private TemplateRenderer(int sourceLength, Func<string, ExpressionNode> getExpression,
        ExpressionEvaluator evaluator, CancellationToken cancellationToken)
    {
        _result = new StringBuilder(Math.Min(sourceLength, evaluator.Limits.MaxTemplateOutputLength));
        _getExpression = getExpression;
        _evaluator = evaluator;
        _cancellationToken = cancellationToken;
        _remainingIterations = evaluator.Limits.MaxLoopIterations;
    }

    internal static string Render(ParsedTemplate template, ExpressionEvaluator evaluator,
        IReadOnlyContext context, CancellationToken cancellationToken) =>
        Render(template.Nodes, template.SourceLength, expression => template.Expressions[expression],
            evaluator, context, cancellationToken);

    internal static string Render(IReadOnlyList<Node> nodes, int sourceLength, Func<string, ExpressionNode> getExpression,
        ExpressionEvaluator evaluator, IReadOnlyContext context,
        CancellationToken cancellationToken)
    {
        var renderer = new TemplateRenderer(sourceLength, getExpression, evaluator, cancellationToken);
        renderer.RenderNodes(nodes, context);
        cancellationToken.ThrowIfCancellationRequested();
        return renderer._result.ToString();
    }

    private Value Evaluate(string expression, IReadOnlyContext context) =>
        _evaluator.EvaluateNode(_getExpression(expression), context, _cancellationToken);

    private void RenderNodes(IReadOnlyList<Node> nodes, IReadOnlyContext context)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new InvalidOperationException("The template is too deeply nested to render.");

        foreach (Node node in nodes)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            switch (node)
            {
                case Text text:
                    ValueText.AppendText(_result, text.Value, _evaluator.Limits.MaxTemplateOutputLength);
                    break;
                case Placeholder placeholder:
                    ValueText.Append(_result, Evaluate(placeholder.Expression, context), _cancellationToken,
                        _evaluator.Limits.MaxTemplateOutputLength);
                    break;
                case Conditional conditional:
                    RenderNodes(SelectBranch(conditional, context), context);
                    break;
                case Loop loop:
                    RenderLoop(loop, context);
                    break;
            }
        }
    }

    private IReadOnlyList<Node> SelectBranch(Conditional conditional, IReadOnlyContext context)
    {
        foreach (ConditionalBranch branch in conditional.Branches)
        {
            Directive directive = branch.Directive;
            if (Evaluate(directive.Expression, context) is not Value.BooleanValue matches)
                throw new InvalidOperationException(
                    $"The {directive.Name} condition at position {directive.Position} must return a Boolean.");
            if (matches.Data)
                return branch.Body;
        }

        return conditional.ElseBody;
    }

    private void RenderLoop(Loop loop, IReadOnlyContext context)
    {
        (IEnumerable<Value> Items, int Count) collection = Evaluate(loop.Collection, context) switch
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
            RenderNodes(loop.EmptyBody, context);
            return;
        }

        var loopContext = new Context(context);
        int index = 0;
        foreach (Value item in collection.Items)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (_remainingIterations == 0)
                throw new EvaluationLimitExceededException(nameof(EvaluationLimits.MaxLoopIterations),
                    _evaluator.Limits.MaxLoopIterations);
            _remainingIterations--;
            loopContext.Set(loop.Variable, item);
            loopContext.Set(LoopMetadataName, Value.Object(new Dictionary<string, Value>
            {
                ["index"] = Value.From(index + 1L),
                ["first"] = Value.From(index == 0),
                ["last"] = Value.From(index == collection.Count - 1)
            }));
            RenderNodes(loop.Body, loopContext);
            index++;
        }
    }
}
