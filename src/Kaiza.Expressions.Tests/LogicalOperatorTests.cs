using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class LogicalOperatorTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From(125),
        ["enabled"] = Value.From(true),
        ["label"] = Value.From("ready"),
        ["aa"] = Value.From(125),
        ["bb"] = Value.From(12),
        ["b"] = Value.From(false),
        ["android"] = Value.From(true),
        ["order_ready"] = Value.From(true),
        ["notify"] = Value.From(false),
        ["AND"] = Value.From(true)
    };

    [Theory]
    [InlineData("aa > 100 && bb < 10", false)]
    [InlineData("aa > 100 and bb < 10", false)]
    [InlineData("aa > 100 || bb < 10", true)]
    [InlineData("aa > 100 or bb < 10", true)]
    [InlineData("aa > 100 && !b", true)]
    [InlineData("aa > 100 and not b", true)]
    [InlineData("android and order_ready && not notify and AND", true)]
    [InlineData("{and: true, or: {not: true}}.and && {or: {not: true}}?.or.not", true)]
    public void AcceptsWordAndSymbolSpellings(string expression, bool expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Assert.Empty(_evaluator.Validate(expression, cancellationToken));
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, cancellationToken));
    }

    [Theory]
    [InlineData("val >= 100 && val < 200", true)]
    [InlineData("val >= 100 && val < 125", false)]
    [InlineData("!enabled", false)]
    [InlineData("!!enabled", true)]
    [InlineData("!true && false", false)]
    [InlineData("!(true && false)", true)]
    [InlineData("!false == 1", false)]
    [InlineData("true || false && false", true)]
    [InlineData("(true || false) && false", false)]
    [InlineData("val != 125 || label | len == 5", true)]
    [InlineData("true or false && false", true)]
    [InlineData("false && false or true", true)]
    [InlineData("not(true and false)", true)]
    [InlineData("not true && false", false)]
    [InlineData("not {not: false}.not", true)]
    public void AppliesLogicalOperatorPrecedence(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("false && missing", false)]
    [InlineData("true || 1 / 0 == 0", true)]
    [InlineData("false && 1 || true", true)]
    [InlineData("false and missing", false)]
    [InlineData("true or 1 / 0 == 0", true)]
    public void SkipsTheRightOperandWhenTheLeftDeterminesTheResult(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("false && enabled | check", false, 0)]
    [InlineData("true || enabled | check", true, 0)]
    [InlineData("true && enabled | check", false, 1)]
    [InlineData("false || enabled | check", false, 1)]
    public void InvokesTheRightOperandOnlyWhenNeeded(string expression, bool expected, int expectedCalls)
    {
        int calls = 0;
        _evaluator.RegisterFunction("check", (input, _) =>
        {
            calls++;
            return Value.From(!Assert.IsType<Value.BooleanValue>(input).Data);
        });

        Assert.Equal(expected, Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
        Assert.Equal(expectedCalls, calls);
    }

    [Theory]
    [InlineData("!null")]
    [InlineData("1 && missing")]
    [InlineData("true && 1")]
    [InlineData("false || label")]
    [InlineData("not null")]
    [InlineData("true and 1")]
    [InlineData("false or label")]
    public void RequiresBooleanValuesForEvaluatedOperands(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("false &&")]
    [InlineData("true || )")]
    [InlineData("true & false")]
    [InlineData("true AND false")]
    [InlineData("true OR false")]
    [InlineData("NOT enabled")]
    [InlineData("and")]
    [InlineData("or")]
    [InlineData("not")]
    [InlineData("enabled | not")]
    [InlineData("{&&: true}")]
    [InlineData("{not: true}.!")]
    public void RejectsInvalidLogicalSyntax(string expression)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Assert.Single(_evaluator.Validate(expression, cancellationToken));
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, cancellationToken));
    }

    [Fact]
    public void EvaluatesBooleanKeywordsInTemplateConditions()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "{% if aa > 100 and (not b or missing) %}ready{% else %}waiting{% endif %}";
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Empty(templates.Validate(template, cancellationToken));
        Assert.Equal("ready", templates.Evaluate(template, _context, cancellationToken));
    }
}
