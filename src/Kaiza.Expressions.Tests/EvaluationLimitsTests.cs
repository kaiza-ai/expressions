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
    public void CountsOnlyEvaluatedExpressionNodes()
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 3 });

        Assert.Equal(Value.From(3), evaluator.Evaluate("1 + 2", EmptyContext, TestContext.Current.CancellationToken));
        Assert.Equal(Value.From(false), evaluator.Evaluate("false && missing", EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => evaluator.Evaluate("1 + 2 * 3", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxEvaluationSteps), 3);
    }

    [Fact]
    public void SharesStepsAcrossAllTemplateExpressionsAndResetsBetweenCalls()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 4 }));

        Assert.Equal("12", templates.Evaluate("{{1}}{{2}}", EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => templates.Evaluate("{{1}}{{2}}{{3}}", EmptyContext, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxEvaluationSteps), 4);
        Assert.Equal("12", templates.Evaluate("{{1}}{{2}}", EmptyContext, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ChargesCollectionAggregatesForWorkOnContextItems()
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 4 });
        var context = new Dictionary<string, Value> { ["items"] = Value.From(new[] { 1, 2, 3 }) };

        AssertLimit(() => evaluator.Evaluate("sum(items)", context, TestContext.Current.CancellationToken), nameof(EvaluationLimits.MaxEvaluationSteps), 4);
        Assert.Equal(Value.From(3), evaluator.Evaluate("count(items)", context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ChargesStringReplacementForIntermediateGrowth()
    {
        const string expression = "replace('aaa', 'a', 'bb')";
        var exact = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 13 });
        var below = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 12 });

        Assert.Equal(Value.From("bbbbbb"), exact.Evaluate(expression, EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => below.Evaluate(expression, EmptyContext, TestContext.Current.CancellationToken), nameof(EvaluationLimits.MaxEvaluationSteps), 12);
    }

    [Theory]
    [InlineData("contains(nested, [1.0, 2])", 7)]
    [InlineData("keys(record)", 4)]
    [InlineData("split('a,b', ',')", 10)]
    [InlineData("join(items, '----')", 16)]
    [InlineData("startsWith('abcdef', 'abcdef')", 8)]
    [InlineData("endsWith('abcdef', 'abcdef')", 8)]
    public void ChargesCollectionAndTextHelpersForScansAndOutput(string expression, int limit)
    {
        var context = new Dictionary<string, Value>
        {
            ["nested"] = Value.From(new[] { new[] { 1, 2 } }),
            ["record"] = Value.From(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2, ["c"] = 3 }),
            ["items"] = Value.From(new[] { "a", "b", "c" })
        };
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = limit });

        AssertLimit(() => evaluator.Evaluate(expression, context, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxEvaluationSteps), limit);
    }

    [Theory]
    [InlineData("formatNumber(42, 'D5')", 9)]
    [InlineData("formatNumber(1.2, 'F999999999')", 100)]
    [InlineData("42 | formatNumber('X999999999')", 100)]
    [InlineData("formatNumber(1, format)", 100)]
    public void BoundsNumericFormattingWorkAndOutput(string expression, int limit)
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = limit });
        var context = new Dictionary<string, Value> { ["format"] = Value.From("F999999999\0ignored") };

        AssertLimit(() => evaluator.Evaluate(expression, context, TestContext.Current.CancellationToken),
            nameof(EvaluationLimits.MaxEvaluationSteps), limit);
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
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = -1 }));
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
