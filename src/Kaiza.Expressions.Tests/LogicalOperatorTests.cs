using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class LogicalOperatorTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From(125),
        ["enabled"] = Value.From(true),
        ["label"] = Value.From("ready")
    };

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
    public void AppliesLogicalOperatorPrecedence(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("false && missing", false)]
    [InlineData("true || 1 / 0 == 0", true)]
    [InlineData("false && 1 || true", true)]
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
    public void RequiresBooleanValuesForEvaluatedOperands(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("false &&")]
    [InlineData("true || )")]
    [InlineData("true & false")]
    public void RejectsInvalidLogicalSyntax(string expression)
    {
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }
}
