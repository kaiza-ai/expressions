using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class EvaluationLimitsTests
{
    private static readonly IReadOnlyDictionary<string, object?> EmptyContext = new Dictionary<string, object?>();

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
            Assert.Equal(1m, evaluator.Evaluate("    1", EmptyContext, TestContext.Current.CancellationToken));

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

        Assert.Equal(3m, evaluator.Evaluate("1 + 2", EmptyContext, TestContext.Current.CancellationToken));
        Assert.Equal(false, evaluator.Evaluate("false && missing", EmptyContext, TestContext.Current.CancellationToken));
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
        var context = new Dictionary<string, object?> { ["items"] = new[] { 1, 2, 3 } };

        AssertLimit(() => evaluator.Evaluate("sum(items)", context, TestContext.Current.CancellationToken), nameof(EvaluationLimits.MaxEvaluationSteps), 4);
        Assert.Equal(3, evaluator.Evaluate("count(items)", context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ChargesStringReplacementForIntermediateGrowth()
    {
        const string expression = "replace('aaa', 'a', 'bb')";
        var exact = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 13 });
        var below = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 12 });

        Assert.Equal("bbbbbb", exact.Evaluate(expression, EmptyContext, TestContext.Current.CancellationToken));
        AssertLimit(() => below.Evaluate(expression, EmptyContext, TestContext.Current.CancellationToken), nameof(EvaluationLimits.MaxEvaluationSteps), 12);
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
    public void DisposesAnEnumeratorWhenCancellationOccursDuringIteration()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator());
        using var cancellation = new CancellationTokenSource();
        bool disposed = false;

        IEnumerable<int> Items()
        {
            try
            {
                yield return 1;
                cancellation.Cancel();
                yield return 2;
            }
            finally
            {
                disposed = true;
            }
        }

        var context = new Dictionary<string, object?> { ["items"] = Items() };
        var error = Assert.Throws<OperationCanceledException>(() => templates.Evaluate(
            "{% for item in items %}{{item}}{% endfor %}", context, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.True(disposed);
    }

    private static void AssertLimit(Func<object?> run, string name, int limit)
    {
        var error = Assert.Throws<EvaluationLimitExceededException>(run);
        Assert.Equal(name, error.LimitName);
        Assert.Equal(limit, error.Limit);
    }
}
