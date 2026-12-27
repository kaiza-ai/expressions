namespace Kaiza.Expressions;

/// <summary>Validates, parses, and renders templates using an expression evaluator.</summary>
public sealed class TemplateEngine
{
    private readonly ExpressionEvaluator _evaluator;

    /// <summary>Creates a template engine that uses the supplied evaluator's functions and limits.</summary>
    public TemplateEngine(ExpressionEvaluator evaluator)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        _evaluator = evaluator;
    }

    /// <summary>Checks template structure and embedded expressions without rendering or evaluating them.</summary>
    /// <returns>An empty list when the template passes validation.</returns>
    public IReadOnlyList<ValidationDiagnostic> Validate(string template,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        return SourceValidation.Validate(template, _evaluator.MaxInputLength, cancellationToken,
            inspect => TemplateParser.ValidateSyntax(template, cancellationToken, inspect));
    }

    /// <summary>Parses a template and all embedded expressions for repeated rendering.</summary>
    /// <exception cref="FormatException">A block, placeholder, or embedded expression has invalid syntax.</exception>
    public ParsedTemplate Parse(string template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        _evaluator.CreateBudget(template.Length, cancellationToken);

        try
        {
            return TemplateParser.Parse(template, cancellationToken);
        }
        catch (SourceSyntaxException error)
        {
            throw new FormatException(error.Message, error);
        }
    }

    /// <summary>Renders a parsed template against a dictionary of bindings.</summary>
    public string Evaluate(ParsedTemplate template, IReadOnlyDictionary<string, object?> context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        return Evaluate(template, Context.AdaptDictionary(context), cancellationToken);
    }

    /// <summary>Renders a parsed template using the supplied evaluator's functions and limits.</summary>
    public string Evaluate(ParsedTemplate template, IReadOnlyContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(context);

        EvaluationBudget budget = _evaluator.CreateBudget(template.SourceLength, cancellationToken);
        return TemplateRenderer.Render(template, _evaluator, context, budget);
    }

    /// <summary>Renders a template against a dictionary of bindings.</summary>
    public string Evaluate(string template, IReadOnlyDictionary<string, object?> context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        return Evaluate(template, Context.AdaptDictionary(context), cancellationToken);
    }

    /// <summary>Renders placeholders, conditional blocks, and collection loops.</summary>
    /// <remarks>Expressions and template rendering share one evaluation budget per call.</remarks>
    /// <exception cref="FormatException">A block, placeholder, or evaluated expression has invalid syntax.</exception>
    /// <exception cref="EvaluationLimitExceededException">Rendering exceeded a configured limit.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public string Evaluate(string template, IReadOnlyContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(context);

        EvaluationBudget budget = _evaluator.CreateBudget(template.Length, cancellationToken);
        try
        {
            var nodes = TemplateParser.ParseNodes(template, cancellationToken);
            var expressions = new Dictionary<string, ExpressionNode>(ReferenceEqualityComparer.Instance);
            ExpressionNode GetExpression(string expression)
            {
                if (!expressions.TryGetValue(expression, out ExpressionNode? node))
                {
                    node = ExpressionEvaluator.ParseSyntax(expression, cancellationToken);
                    expressions.Add(expression, node);
                }

                return node;
            }

            return TemplateRenderer.Render(nodes, template.Length, GetExpression, _evaluator, context, budget);
        }
        catch (SourceSyntaxException error)
        {
            throw new FormatException(error.Message, error);
        }
    }
}
