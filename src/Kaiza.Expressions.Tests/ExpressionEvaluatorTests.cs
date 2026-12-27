using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ExpressionEvaluatorTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From(100),
        ["rate"] = Value.From(2.5),
        ["label"] = Value.From("ready"),
        ["empty"] = Value.Null
    };

    [Theory]
    [InlineData("val + 100", 200)]
    [InlineData("val + 2 * 3", 106)]
    [InlineData("(val + 2) * 3", 306)]
    [InlineData("20 / 5 / 2", 2, true)]
    [InlineData("20 - 5 - 2", 13)]
    [InlineData("-(+2 + 3) * 2", -10)]
    [InlineData(" rate + .5 ", 3, true)]
    public void EvaluatesArithmetic(string expression, int expected, bool decimalResult = false)
    {
        Value expectedValue = decimalResult ? Value.From((decimal)expected) : Value.From(expected);
        Assert.Equal(expectedValue, _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("val >= 100", true)]
    [InlineData("val > 100", false)]
    [InlineData("val <= 100", true)]
    [InlineData("val < 100", false)]
    [InlineData("val + 1 > 100 == true", true)]
    [InlineData("val == 100.0", true)]
    [InlineData("val != 99", true)]
    [InlineData("label == label", true)]
    [InlineData("empty == null", true)]
    [InlineData("true == false", false)]
    public void EvaluatesComparisons(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void ReturnsUnmodifiedContextValues()
    {
        Assert.Equal(100, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate("val", _context, TestContext.Current.CancellationToken)).Data);
        Assert.Equal(Value.From("ready"), _evaluator.Evaluate("label", _context, TestContext.Current.CancellationToken));
        Assert.Same(Value.Null, _evaluator.Evaluate("empty", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("val +", 5)]
    [InlineData("(val + 1", 8)]
    [InlineData("val 100", 4)]
    [InlineData("val @ 100", 4)]
    [InlineData("val = 100", 4)]
    public void ReportsSyntaxErrorPositions(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
        Assert.Contains($"position {position}.", error.Message);
    }

    [Fact]
    public void ReportsMissingVariable()
    {
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(
            () => _evaluator.Evaluate("missing + 100", _context, TestContext.Current.CancellationToken));
        Assert.Contains("missing", error.Message);
    }

    [Theory]
    [InlineData("label + 100")]
    [InlineData("true < val")]
    [InlineData("-empty")]
    public void RejectsNonNumericOperands(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ReportsDivisionByZero()
    {
        Assert.Throws<DivideByZeroException>(() => _evaluator.Evaluate("val / 0", _context, TestContext.Current.CancellationToken));
    }
}
