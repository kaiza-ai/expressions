using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ParsedEvaluationTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static readonly IReadOnlyDictionary<string, object?> EmptyContext = new Dictionary<string, object?>();

    [Fact]
    public void ReusesAnExpressionWithDifferentContexts()
    {
        ParsedExpression expression = _evaluator.ParseExpression("val + 1", Cancellation);
        var first = new Dictionary<string, object?> { ["val"] = 4 };
        var second = new Dictionary<string, object?> { ["val"] = 9 };

        Assert.Equal(5m, _evaluator.EvaluateParsedExpression(expression, first, Cancellation));
        Assert.Equal(10m, _evaluator.EvaluateParsedExpression(expression, second, Cancellation));
        Assert.Equal(5m, _evaluator.EvaluateParsedExpression(expression, first, Cancellation));
    }

    [Fact]
    public void ReusesATemplateAcrossContextValuesAndBranches()
    {
        const string source = "{# Example #}{{ name }}: {% if active %}{% for item in items %}" +
            "{{ loop.index }}={{item}}{% if !loop.last %}, {% endif %}{% else %}empty{% endfor %}" +
            "{% elif waiting %}waiting{% else %}inactive{% endif %}.";
        ParsedTemplate template = _evaluator.ParseTemplate(source, Cancellation);
        var first = new Dictionary<string, object?> { ["name"] = "Sam", ["active"] = true, ["items"] = new[] { 4, 5 } };
        var second = new Dictionary<string, object?> { ["name"] = "Lee", ["active"] = true, ["items"] = Array.Empty<int>() };
        var third = new Dictionary<string, object?> { ["name"] = "Jo", ["active"] = false, ["waiting"] = true };

        Assert.Equal("Sam: 1=4, 2=5.", _evaluator.EvaluateParsedTemplate(template, first, Cancellation));
        Assert.Equal("Lee: empty.", _evaluator.EvaluateParsedTemplate(template, second, Cancellation));
        Assert.Equal("Jo: waiting.", _evaluator.EvaluateParsedTemplate(template, third, Cancellation));
        Assert.Equal("Sam: 1=4, 2=5.", _evaluator.EvaluateParsedTemplate(template, first, Cancellation));
    }

    [Fact]
    public void DefersFunctionResolutionAndInvocationUntilEvaluation()
    {
        ParsedExpression expression = _evaluator.ParseExpression("adjust(5)", Cancellation);
        ParsedTemplate template = _evaluator.ParseTemplate("{{ adjust(5) }}", Cancellation);
        int calls = 0;
        _evaluator.RegisterFunction("adjust", (value, _) =>
        {
            calls++;
            return Assert.IsType<decimal>(value) + 1;
        });

        Assert.Equal(0, calls);
        Assert.Equal(6m, _evaluator.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Equal("6", _evaluator.EvaluateParsedTemplate(template, EmptyContext, Cancellation));
        Assert.Equal(2, calls);

        var other = new ExpressionEvaluator();
        other.RegisterFunction("adjust", (value, _) => Assert.IsType<decimal>(value) * 2);
        Assert.Equal(10m, other.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Equal("10", other.EvaluateParsedTemplate(template, EmptyContext, Cancellation));
    }

    [Fact]
    public void CreatesFreshArrayValuesFromReusedSyntax()
    {
        ParsedExpression expression = _evaluator.ParseExpression("[1, 2]", Cancellation);

        object?[] first = Assert.IsType<object?[]>(_evaluator.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        first[0] = 9m;

        object?[] second = Assert.IsType<object?[]>(_evaluator.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Equal(new object?[] { 1m, 2m }, second);
    }

    [Fact]
    public void ReportsInvalidSyntaxDuringParsingIncludingInactiveBranches()
    {
        const string source = "{% if false %}{{ @ }}{% endif %}";

        Assert.Throws<FormatException>(() => _evaluator.ParseExpression("1 +", Cancellation));
        Assert.Throws<FormatException>(() => _evaluator.ParseTemplate("{% for item in items %}", Cancellation));
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.ParseTemplate(source, Cancellation));

        Assert.Contains($"position {source.IndexOf('@')}.", error.Message);
        Assert.Equal("", _evaluator.EvaluateTemplate(source, EmptyContext, Cancellation));
    }

    [Fact]
    public void AppliesFreshBudgetsToEachEvaluation()
    {
        var limited = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 5, MaxLoopIterations = 1 });
        ParsedExpression expression = limited.ParseExpression("val + 1", Cancellation);
        ParsedTemplate template = limited.ParseTemplate("{% for item in items %}{{ item }}{% endfor %}", Cancellation);
        var first = new Dictionary<string, object?> { ["val"] = 1, ["items"] = new[] { 4 } };
        var second = new Dictionary<string, object?> { ["val"] = 2, ["items"] = new[] { 9 } };
        var tooMany = new Dictionary<string, object?> { ["items"] = new[] { 1, 2 } };

        Assert.Equal(2m, limited.EvaluateParsedExpression(expression, first, Cancellation));
        Assert.Equal(3m, limited.EvaluateParsedExpression(expression, second, Cancellation));
        Assert.Equal("4", limited.EvaluateParsedTemplate(template, first, Cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => limited.EvaluateParsedTemplate(template, tooMany, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxLoopIterations), error.LimitName);
        Assert.Equal("9", limited.EvaluateParsedTemplate(template, second, Cancellation));
    }

    [Fact]
    public void AppliesTheEvaluatingInstancesInputAndOutputLimits()
    {
        ParsedExpression expression = _evaluator.ParseExpression("1234", Cancellation);
        ParsedTemplate template = _evaluator.ParseTemplate("{{1234}}", Cancellation);
        var inputLimited = new ExpressionEvaluator(new EvaluationLimits { MaxInputLength = 3 });
        var outputLimited = new ExpressionEvaluator(new EvaluationLimits { MaxTemplateOutputLength = 3 });

        Assert.Throws<EvaluationLimitExceededException>(
            () => inputLimited.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Throws<EvaluationLimitExceededException>(
            () => inputLimited.EvaluateParsedTemplate(template, EmptyContext, Cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => outputLimited.EvaluateParsedTemplate(template, EmptyContext, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxTemplateOutputLength), error.LimitName);
    }

    [Fact]
    public void SupportsCancellationWhenParsingAndEvaluating()
    {
        ParsedExpression expression = _evaluator.ParseExpression("1", Cancellation);
        ParsedTemplate template = _evaluator.ParseTemplate("{{1}}", Cancellation);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => _evaluator.ParseExpression("1", source.Token));
        Assert.Throws<OperationCanceledException>(() => _evaluator.ParseTemplate("{{1}}", source.Token));
        Assert.Throws<OperationCanceledException>(() => _evaluator.EvaluateParsedExpression(expression, EmptyContext, source.Token));
        Assert.Throws<OperationCanceledException>(() => _evaluator.EvaluateParsedTemplate(template, EmptyContext, source.Token));
        Assert.Equal("1", _evaluator.EvaluateParsedTemplate(template, EmptyContext, Cancellation));
    }

    [Fact]
    public void SharesParsedTemplatesAcrossConcurrentRenders()
    {
        ParsedTemplate template = _evaluator.ParseTemplate(
            "{% for item in items %}{{ name }}={{ item }}{% endfor %}", Cancellation);

        Parallel.For(0, 10, new ParallelOptions { CancellationToken = Cancellation }, iteration =>
        {
            var context = new Dictionary<string, object?> { ["name"] = "item", ["items"] = new[] { iteration } };

            Assert.Equal($"item={iteration}", _evaluator.EvaluateParsedTemplate(template, context, Cancellation));
        });
    }
}
