using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ParsedEvaluationTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly TemplateEngine _templates;
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static readonly IReadOnlyDictionary<string, Value> EmptyContext = new Dictionary<string, Value>();

    public ParsedEvaluationTests()
    {
        _templates = new TemplateEngine(_evaluator);
    }

    [Fact]
    public void ReusesAnExpressionWithDifferentContexts()
    {
        ParsedExpression expression = _evaluator.ParseExpression("val + 1", Cancellation);
        var first = new Dictionary<string, Value> { ["val"] = Value.From(4) };
        var second = new Dictionary<string, Value> { ["val"] = Value.From(9) };

        Assert.Equal(Value.From(5), _evaluator.EvaluateParsedExpression(expression, first, Cancellation));
        Assert.Equal(Value.From(10), _evaluator.EvaluateParsedExpression(expression, second, Cancellation));
        Assert.Equal(Value.From(5), _evaluator.EvaluateParsedExpression(expression, first, Cancellation));
    }

    [Fact]
    public void ReusesATemplateAcrossContextValuesAndBranches()
    {
        const string source = "{# Example #}{{ name }}: {% if active %}{% for item in items %}" +
            "{{ loop.index }}={{item}}{% if !loop.last %}, {% endif %}{% else %}empty{% endfor %}" +
            "{% elif waiting %}waiting{% else %}inactive{% endif %}.";
        ParsedTemplate template = _templates.Parse(source, Cancellation);
        var first = new Dictionary<string, Value> { ["name"] = Value.From("Sam"), ["active"] = Value.From(true), ["items"] = Value.From(new[] { 4, 5 }) };
        var second = new Dictionary<string, Value> { ["name"] = Value.From("Lee"), ["active"] = Value.From(true), ["items"] = Value.From(Array.Empty<int>()) };
        var third = new Dictionary<string, Value> { ["name"] = Value.From("Jo"), ["active"] = Value.From(false), ["waiting"] = Value.From(true) };

        Assert.Equal("Sam: 1=4, 2=5.", _templates.Evaluate(template, first, Cancellation));
        Assert.Equal("Lee: empty.", _templates.Evaluate(template, second, Cancellation));
        Assert.Equal("Jo: waiting.", _templates.Evaluate(template, third, Cancellation));
        Assert.Equal("Sam: 1=4, 2=5.", _templates.Evaluate(template, first, Cancellation));
    }

    [Fact]
    public void DefersFunctionResolutionAndInvocationUntilEvaluation()
    {
        ParsedExpression expression = _evaluator.ParseExpression("adjust(5)", Cancellation);
        ParsedTemplate template = _templates.Parse("{{ adjust(5) }}", Cancellation);
        int calls = 0;
        _evaluator.RegisterFunction("adjust", (value, _) =>
        {
            calls++;
            return Value.From(Assert.IsType<Value.IntegerValue>(value).Data + 1);
        });

        Assert.Equal(0, calls);
        Assert.Equal(Value.From(6), _evaluator.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Equal("6", _templates.Evaluate(template, EmptyContext, Cancellation));
        Assert.Equal(2, calls);

        var other = new ExpressionEvaluator();
        var otherTemplates = new TemplateEngine(other);
        other.RegisterFunction("adjust", (value, _) => Value.From(Assert.IsType<Value.IntegerValue>(value).Data * 2));
        Assert.Equal(Value.From(10), other.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Equal("10", otherTemplates.Evaluate(template, EmptyContext, Cancellation));
    }

    [Fact]
    public void KeepsPreviousArrayResultsWhenReusingSyntax()
    {
        ParsedExpression expression = _evaluator.ParseExpression("[1, 2]", Cancellation);

        var first = Assert.IsType<Value.ArrayValue>(_evaluator.EvaluateParsedExpression(expression, EmptyContext, Cancellation)).Data;
        var updated = first.SetItem(0, Value.From(9));

        var second = Assert.IsType<Value.ArrayValue>(_evaluator.EvaluateParsedExpression(expression, EmptyContext, Cancellation)).Data;
        Assert.Equal(new Value[] { Value.From(1), Value.From(2) }, second);
        Assert.Equal(Value.From(9), updated[0]);
    }

    [Fact]
    public void ReportsInvalidSyntaxDuringParsingIncludingInactiveBranches()
    {
        const string source = "{% if false %}{{ @ }}{% endif %}";

        Assert.Throws<FormatException>(() => _evaluator.ParseExpression("1 +", Cancellation));
        Assert.Throws<FormatException>(() => _templates.Parse("{% for item in items %}", Cancellation));
        FormatException error = Assert.Throws<FormatException>(() => _templates.Parse(source, Cancellation));

        Assert.Contains($"position {source.IndexOf('@')}.", error.Message);
        Assert.Equal("", _templates.Evaluate(source, EmptyContext, Cancellation));
    }

    [Fact]
    public void AppliesFreshBudgetsToEachEvaluation()
    {
        var limited = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 5, MaxLoopIterations = 1 });
        var limitedTemplates = new TemplateEngine(limited);
        ParsedExpression expression = limited.ParseExpression("val + 1", Cancellation);
        ParsedTemplate template = limitedTemplates.Parse("{% for item in items %}{{ item }}{% endfor %}", Cancellation);
        var first = new Dictionary<string, Value> { ["val"] = Value.From(1), ["items"] = Value.From(new[] { 4 }) };
        var second = new Dictionary<string, Value> { ["val"] = Value.From(2), ["items"] = Value.From(new[] { 9 }) };
        var tooMany = new Dictionary<string, Value> { ["items"] = Value.From(new[] { 1, 2 }) };

        Assert.Equal(Value.From(2), limited.EvaluateParsedExpression(expression, first, Cancellation));
        Assert.Equal(Value.From(3), limited.EvaluateParsedExpression(expression, second, Cancellation));
        Assert.Equal("4", limitedTemplates.Evaluate(template, first, Cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => limitedTemplates.Evaluate(template, tooMany, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxLoopIterations), error.LimitName);
        Assert.Equal("9", limitedTemplates.Evaluate(template, second, Cancellation));
    }

    [Fact]
    public void AppliesTheEvaluatingInstancesInputAndOutputLimits()
    {
        ParsedExpression expression = _evaluator.ParseExpression("1234", Cancellation);
        ParsedTemplate template = _templates.Parse("{{1234}}", Cancellation);
        var inputLimited = new ExpressionEvaluator(new EvaluationLimits { MaxInputLength = 3 });
        var inputLimitedTemplates = new TemplateEngine(inputLimited);
        var outputLimited = new ExpressionEvaluator(new EvaluationLimits { MaxTemplateOutputLength = 3 });
        var outputLimitedTemplates = new TemplateEngine(outputLimited);

        Assert.Throws<EvaluationLimitExceededException>(
            () => inputLimited.EvaluateParsedExpression(expression, EmptyContext, Cancellation));
        Assert.Throws<EvaluationLimitExceededException>(
            () => inputLimitedTemplates.Evaluate(template, EmptyContext, Cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => outputLimitedTemplates.Evaluate(template, EmptyContext, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxTemplateOutputLength), error.LimitName);
    }

    [Fact]
    public void SupportsCancellationWhenParsingAndEvaluating()
    {
        ParsedExpression expression = _evaluator.ParseExpression("1", Cancellation);
        ParsedTemplate template = _templates.Parse("{{1}}", Cancellation);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => _evaluator.ParseExpression("1", source.Token));
        Assert.Throws<OperationCanceledException>(() => _templates.Parse("{{1}}", source.Token));
        Assert.Throws<OperationCanceledException>(() => _evaluator.EvaluateParsedExpression(expression, EmptyContext, source.Token));
        Assert.Throws<OperationCanceledException>(() => _templates.Evaluate(template, EmptyContext, source.Token));
        Assert.Equal("1", _templates.Evaluate(template, EmptyContext, Cancellation));
    }

    [Fact]
    public void SharesParsedTemplatesAcrossConcurrentRenders()
    {
        ParsedTemplate template = _templates.Parse(
            "{% for item in items %}{{ name }}={{ item }}{% endfor %}", Cancellation);

        Parallel.For(0, 10, new ParallelOptions { CancellationToken = Cancellation }, iteration =>
        {
            var context = new Dictionary<string, Value> { ["name"] = Value.From("item"), ["items"] = Value.From(new[] { iteration }) };

            Assert.Equal($"item={iteration}", _templates.Evaluate(template, context, Cancellation));
        });
    }
}
