using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ConditionalOperatorTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static readonly IReadOnlyDictionary<string, Value> Context = new Dictionary<string, Value>
    {
        ["aa"] = Value.From(12),
        ["bb"] = Value.From(7)
    };

    private readonly ExpressionEvaluator _evaluator = new();

    [Theory]
    [InlineData(12, 7, 12)]
    [InlineData(7, 12, 12)]
    public void SelectsTheLargerValue(long aa, long bb, long expected)
    {
        var context = new Dictionary<string, Value> { ["aa"] = Value.From(aa), ["bb"] = Value.From(bb) };
        ParsedExpression expression = _evaluator.Parse("aa > bb ? aa : bb", Cancellation);

        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, context, Cancellation));
    }

    [Theory]
    [InlineData("true ? false ? 1 : 2 : 3", 2)]
    [InlineData("true ? 1 : false ? 2 : 3", 1)]
    [InlineData("false ? 1 : true ? 2 : 3", 2)]
    [InlineData("true and false ? 1 : 2", 2)]
    [InlineData("true || false ? 1 : 2", 1)]
    [InlineData("null?.flag ?? true ? 1 : 2", 1)]
    [InlineData("false ?? true ? 1 : 2", 2)]
    [InlineData("false ? 1 : null ?? 2", 2)]
    [InlineData("(true ? 1 : 2) + 3", 4)]
    [InlineData("{result: true ? {item: 2} : {item: 3}}.result.item", 2)]
    [InlineData("first([true ? 1 : 2])", 1)]
    [InlineData("[1, 2][false ? 0 : 1]", 2)]
    public void ComposesWithOtherExpressionSyntax(string expression, long expected)
    {
        Assert.Empty(_evaluator.Validate(expression, Cancellation));
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void EvaluatesTheConditionOnceAndOnlyTheSelectedBranch(bool condition, long expected)
    {
        var calls = new List<Value>();
        _evaluator.RegisterFunction("observe", (input, _) =>
        {
            calls.Add(input);
            return input;
        });
        var context = new Dictionary<string, Value> { ["flag"] = Value.From(condition) };

        Assert.Equal(Value.From(expected), _evaluator.Evaluate(
            "observe(flag) ? observe(1) : observe(2)", context, Cancellation));
        Assert.Equal(new Value[] { Value.From(condition), Value.From(expected) }, calls);
    }

    [Fact]
    public void ReturnsTheSelectedValueWithoutConversion()
    {
        Assert.Same(Value.Null, _evaluator.Evaluate("true ? null : missing", Context, Cancellation));
        Assert.Equal(Value.From("ready"), _evaluator.Evaluate("false ? 1 : 'ready'", Context, Cancellation));
    }

    [Theory]
    [InlineData("0 ? missing : missing")]
    [InlineData("null ? missing : missing")]
    [InlineData("'true' ? missing : missing")]
    public void RejectsNonBooleanConditionsBeforeEvaluatingBranches(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Theory]
    [InlineData("true ? 1", "Expected ':'")]
    [InlineData("true ? : 2", "Expected an operand")]
    [InlineData("false ? 1 :", "Expected an operand")]
    [InlineData("true ? 1 : )", "Expected an operand")]
    [InlineData("false ? ) : 2", "Expected an operand")]
    public void RejectsMalformedBranchesEvenWhenTheyWouldNotRun(string expression, string message)
    {
        Assert.Equal(message, Assert.Single(_evaluator.Validate(expression, Cancellation)).Message);
        Assert.Throws<FormatException>(() => _evaluator.Parse(expression, Cancellation));
    }

    [Fact]
    public void WorksInTemplatePlaceholdersAndDirectives()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "{% if aa > bb ? true : missing %}{{ aa > bb ? aa : bb }}{% endif %}";

        Assert.Empty(templates.Validate(template, Cancellation));
        Assert.Equal("12", templates.Evaluate(template, Context, Cancellation));
    }
}
