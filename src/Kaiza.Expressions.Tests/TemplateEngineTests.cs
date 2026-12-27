using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class TemplateEngineTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static readonly IReadOnlyDictionary<string, Value> EmptyContext = new Dictionary<string, Value>();

    [Fact]
    public void ChecksAllBranchesWhenParsingAndValidatingButOnlyEvaluatesSelectedBranches()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator());
        const string source = "{% if false %}{{ @ }}{% else %}ready{% endif %}";

        Assert.Single(templates.Validate(source, Cancellation));
        Assert.Throws<FormatException>(() => templates.Parse(source, Cancellation));
        Assert.Equal("ready", templates.Evaluate(source, EmptyContext, Cancellation));
    }

    [Fact]
    public void SharesRegisteredFunctionsWithTheExpressionEvaluator()
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        const string source = "{{ name | greet('Hello') }}";
        var context = new Dictionary<string, Value> { ["name"] = Value.From("Sam") };
        int calls = 0;
        evaluator.RegisterFunction("greet", (input, arguments) =>
        {
            calls++;
            return Value.From($"{((Value.StringValue)arguments[0]).Data} {((Value.StringValue)input).Data}");
        });

        Assert.Equal("Hello Sam", templates.Evaluate(source, context, Cancellation));
        Assert.Equal(Value.From("Hello Sam"), evaluator.Evaluate("greet(name, 'Hello')", context, Cancellation));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void ReusesParsedTemplatesAcrossContextsAndEngines()
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        const string source = "{% for item in items %}{{ loop.index }}:{{ item }};{% else %}empty{% endfor %}";
        ParsedTemplate parsed = templates.Parse(source, Cancellation);
        var first = new Dictionary<string, Value> { ["items"] = Value.From(new[] { "Sam", "Lee" }) };
        var second = new Dictionary<string, Value> { ["items"] = Value.From(Array.Empty<string>()) };

        Assert.Equal("1:Sam;2:Lee;", templates.Evaluate(parsed, first, Cancellation));
        Assert.Equal("empty", templates.Evaluate(parsed, second, Cancellation));
        var other = new TemplateEngine(new ExpressionEvaluator());
        Assert.Equal("1:Sam;2:Lee;", other.Evaluate(parsed, first, Cancellation));
    }

    [Fact]
    public void ValidatesExpressionsInInactiveBranchesWithoutRenderingThem()
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        const string source = "{% if false %}\n{{ @ }}{% endif %}";

        ValidationDiagnostic diagnostic = Assert.Single(templates.Validate(source, Cancellation));
        Assert.Equal((2, 4), (diagnostic.Line, diagnostic.Column));
        Assert.Equal(new SourceSpan(source.IndexOf('@'), 1), diagnostic.Span);
        Assert.Throws<FormatException>(() => templates.Parse(source, Cancellation));
        Assert.Equal("", templates.Evaluate(source, EmptyContext, Cancellation));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharesTheBudgetAcrossTemplateNodesAndEmbeddedExpressions(bool parsed)
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 5 });
        var templates = new TemplateEngine(evaluator);
        const string source = "{% for item in items %}{{item}}{% endfor %}";
        ParsedTemplate template = templates.Parse(source, Cancellation);
        var oneItem = new Dictionary<string, Value> { ["items"] = Value.From(new[] { 7 }) };
        var twoItems = new Dictionary<string, Value> { ["items"] = Value.From(new[] { 7, 8 }) };

        string Render(IReadOnlyDictionary<string, Value> context) => parsed
            ? templates.Evaluate(template, context, Cancellation)
            : templates.Evaluate(source, context, Cancellation);

        Assert.Equal("7", Render(oneItem));
        var error = Assert.Throws<EvaluationLimitExceededException>(() => Render(twoItems));
        Assert.Equal(nameof(EvaluationLimits.MaxEvaluationSteps), error.LimitName);
        Assert.Equal("7", Render(oneItem));
    }

    [Fact]
    public void EnforcesInputOutputAndLoopLimitsFromTheEvaluator()
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits
        {
            MaxInputLength = 40,
            MaxLoopIterations = 1,
            MaxTemplateOutputLength = 1
        });
        var templates = new TemplateEngine(evaluator);
        string longSource = new(' ', 41);
        Assert.Single(templates.Validate(longSource, Cancellation));
        var inputError = Assert.Throws<EvaluationLimitExceededException>(
            () => templates.Parse(longSource, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxInputLength), inputError.LimitName);

        ParsedTemplate prepared = new TemplateEngine(new ExpressionEvaluator()).Parse(longSource, Cancellation);
        var preparedError = Assert.Throws<EvaluationLimitExceededException>(
            () => templates.Evaluate(prepared, EmptyContext, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxInputLength), preparedError.LimitName);

        var outputError = Assert.Throws<EvaluationLimitExceededException>(
            () => templates.Evaluate("{{'ab'}}", EmptyContext, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxTemplateOutputLength), outputError.LimitName);

        var loopError = Assert.Throws<EvaluationLimitExceededException>(
            () => templates.Evaluate("{% for item in [1, 2] %}{% endfor %}", EmptyContext, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxLoopIterations), loopError.LimitName);
    }

    [Fact]
    public void HonorsCancellationOnBothRenderingPaths()
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        const string source = "{{ 1 }}";
        ParsedTemplate parsed = templates.Parse(source, Cancellation);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => templates.Evaluate(source, EmptyContext, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => templates.Evaluate(parsed, EmptyContext, cancellation.Token));
    }
}
