using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class EvaluationLimitsTests
{
    private static readonly IReadOnlyDictionary<string, Value> EmptyContext = new Dictionary<string, Value>();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AppliesTheInputLimitBeforeParsing(bool template)
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxInputLength = 5 });
        var templates = new TemplateEngine(evaluator);

        if (template)
            Assert.Equal("1", templates.Evaluate("{{1}}", EmptyContext, TestContext.Current.CancellationToken));
        else
            Assert.Equal(Value.From(1), evaluator.Evaluate("    1", EmptyContext, TestContext.Current.CancellationToken));

        AssertLimit(() => template
                ? templates.Evaluate("{{1}} ", EmptyContext, TestContext.Current.CancellationToken)
                : evaluator.Evaluate("    1 ", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxInputLength), 5);
    }

    [Fact]
    public void AppliesFiniteLimitsByDefault()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator());
        int maximum = new EvaluationLimits().MaxInputLength;

        AssertLimit(() => templates.Evaluate(new string(' ', maximum + 1), EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxInputLength), maximum);
    }

    [Fact]
    public void EvaluatesAndRendersBuiltInResultsBeyondTheFormerWorkLimit()
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        var context = new Dictionary<string, Value> { ["text"] = Value.From(new string('a', 100_001)) };
        var expected = new string('A', 100_001);
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(Value.From(expected), evaluator.Evaluate("text | upper", context, cancellation));
        Assert.Equal(expected, templates.Evaluate("{{ text | upper }}", context, cancellation));
    }

    [Fact]
    public void CountsLoopIterationsAcrossNestedAndSequentialLoops()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator(new EvaluationLimits { MaxLoopIterations = 3 }));

        Assert.Equal("12", templates.Evaluate(
            "{% for a in [0] %}{% for b in [1, 2] %}{{b}}{% endfor %}{% endfor %}", EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => templates.Evaluate(
                "{% for a in [1, 2] %}{% for b in [0] %}{% endfor %}{% endfor %}", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxLoopIterations), 3);
        AssertLimit(() => templates.Evaluate(
                "{% for a in [1, 2] %}{% endfor %}{% for b in [3, 4] %}{% endfor %}", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxLoopIterations), 3);
    }

    [Fact]
    public void AllowsAnEmptyLoopWhenTheIterationLimitIsZero()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator(new EvaluationLimits { MaxLoopIterations = 0 }));

        Assert.Equal("empty", templates.Evaluate(
            "{% for a in [] %}{{missing}}{% else %}empty{% endfor %}", EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => templates.Evaluate("{% for a in [1] %}{{missing}}{% endfor %}", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxLoopIterations), 0);
    }

    [Fact]
    public void CountsLiteralTextAndSubstitutionsTowardTheSameOutputLimit()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator(new EvaluationLimits { MaxTemplateOutputLength = 4 }));

        Assert.Equal("A😀B", templates.Evaluate("A{{'😀'}}B", EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => templates.Evaluate("A{{'😀'}}BC", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxTemplateOutputLength), 4);
        AssertLimit(() => templates.Evaluate("ABCDE", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxTemplateOutputLength), 4);
        AssertLimit(() => templates.Evaluate("{% for n in [1, 2, 3] %}{{'ab'}}{% endfor %}", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxTemplateOutputLength), 4);
    }

    [Fact]
    public void AllowsEmptyOutputWhenTheOutputLimitIsZero()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator(new EvaluationLimits { MaxTemplateOutputLength = 0 }));

        Assert.Equal("", templates.Evaluate("{{null}}", EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => templates.Evaluate("{{1}}", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxTemplateOutputLength), 0);
    }

    [Fact]
    public void RejectsNegativeLimits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExpressionEvaluator(new EvaluationLimits { MaxInputLength = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExpressionEvaluator(new EvaluationLimits { MaxLoopIterations = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExpressionEvaluator(new EvaluationLimits { MaxTemplateOutputLength = -1 }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HonorsCancellationBeforeParsing(bool template)
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var error = Assert.Throws<OperationCanceledException>(() => template
            ? templates.Evaluate("{%", EmptyContext, cancellation.Token)
            : evaluator.Evaluate("(", EmptyContext, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObservesCancellationAfterACustomFunctionReturns(bool template)
    {
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        using var cancellation = new CancellationTokenSource();
        evaluator.RegisterFunction("cancel", (value, _) =>
        {
            cancellation.Cancel();
            return value;
        });

        var error = Assert.Throws<OperationCanceledException>(() => template
            ? templates.Evaluate("{{cancel(1)}}", EmptyContext, cancellation.Token)
            : evaluator.Evaluate("cancel(1)", EmptyContext, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    [Fact]
    public void HonorsCancellationBetweenLoopIterations()
    {
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        var evaluator = new ExpressionEvaluator();
        var templates = new TemplateEngine(evaluator);
        evaluator.RegisterFunction("cancel", (input, _) =>
        {
            calls++;
            cancellation.Cancel();
            return input;
        });
        var error = Assert.Throws<OperationCanceledException>(() => templates.Evaluate(
            "{% for item in [1, 2] %}{{cancel(item)}}{% endfor %}", EmptyContext, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, calls);
    }

    private static void AssertLimit(Func<object?> run, string name, int limit)
    {
        var error = Assert.Throws<EvaluationLimitExceededException>(run);
        Assert.Equal(name, error.LimitName);
        Assert.Equal(limit, error.Limit);
    }
}
