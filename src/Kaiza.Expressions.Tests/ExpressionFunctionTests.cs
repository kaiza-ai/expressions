using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ExpressionFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["val"] = "abcdefghijklmn",
        ["offset"] = 1,
        ["suffix"] = "!",
        ["empty"] = null
    };

    [Theory]
    [InlineData("val | len", 14)]
    [InlineData("val | len()", 14)]
    [InlineData("val | substr(2, 10) | len", 10)]
    [InlineData("val | substr(2, 10) | substr(1, 4) | len()", 4)]
    [InlineData("val | substr(14, 0) | len", 0)]
    public void AppliesBuiltInFunctionsInPipelineOrder(string expression, int expected)
    {
        Assert.Equal(expected, Assert.IsType<int>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void EvaluatesArgumentExpressionsBeforeInvokingCustomFunction()
    {
        _evaluator.RegisterFunction("format", (input, arguments) =>
        {
            Assert.Equal("abcdefghijklmn", Assert.IsType<string>(input));
            Assert.Collection(arguments,
                value => Assert.Equal(2m, Assert.IsType<decimal>(value)),
                value => Assert.Equal("bc", Assert.IsType<string>(value)),
                value => Assert.True(Assert.IsType<bool>(value)),
                value => Assert.Equal("!", Assert.IsType<string>(value)));
            return arguments[1];
        });

        object? result = _evaluator.Evaluate(
            "val | format(offset + 1, val | substr(offset, (offset + 1)), offset >= 1, suffix)",
            _context, TestContext.Current.CancellationToken);

        Assert.Equal("bc", result);
    }

    [Theory]
    [InlineData("empty | fallback")]
    [InlineData("empty | fallback()")]
    public void PassesNullInputAndNoAdditionalArguments(string expression)
    {
        _evaluator.RegisterFunction("fallback", (input, arguments) =>
        {
            Assert.Null(input);
            Assert.Empty(arguments);
            return "default";
        });

        Assert.Equal("default", _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("offset + 2 | twice", 5)]
    [InlineData("(offset + 2) | twice", 6)]
    [InlineData("-2 | twice", -4)]
    [InlineData("val | len + 1", 15)]
    public void AppliesPipePrecedence(string expression, int expected)
    {
        _evaluator.RegisterFunction("twice", (input, _) => Convert.ToDecimal(input) * 2);

        Assert.Equal((decimal)expected, Assert.IsType<decimal>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void ComparesPipelineResults()
    {
        Assert.True(Assert.IsType<bool>(_evaluator.Evaluate("val | len >= 14", _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void RegistersFunctionsPerEvaluator()
    {
        _evaluator.RegisterFunction("identity", (input, _) => input);

        Assert.Equal("abcdefghijklmn", _evaluator.Evaluate("val | identity", _context, TestContext.Current.CancellationToken));
        Assert.Throws<KeyNotFoundException>(
            () => new ExpressionEvaluator().Evaluate("val | identity", _context, TestContext.Current.CancellationToken));
        Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate("val | Identity", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("2nd")]
    [InlineData("true")]
    [InlineData("substr")]
    public void RejectsInvalidOrReservedFunctionNames(string name)
    {
        Assert.Throws<ArgumentException>(() => _evaluator.RegisterFunction(name, (input, _) => input));
    }

    [Fact]
    public void RejectsDuplicateCustomRegistration()
    {
        _evaluator.RegisterFunction("identity", (input, _) => input);
        Assert.Throws<ArgumentException>(() => _evaluator.RegisterFunction("identity", (_, _) => null));
        Assert.Equal("abcdefghijklmn", _evaluator.Evaluate("val | identity", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("val |", 5)]
    [InlineData("val | 2", 6)]
    [InlineData("val | len(", 10)]
    [InlineData("val | substr(1,)", 15)]
    [InlineData("val | substr(1 2)", 15)]
    public void ReportsInvalidPipeSyntax(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
        Assert.Contains($"position {position}.", error.Message);
    }

    [Theory]
    [InlineData("val | len(1)")]
    [InlineData("offset | len")]
    [InlineData("val | substr")]
    [InlineData("val | substr(0, 1, 2)")]
    [InlineData("val | substr(1.5, 2)")]
    [InlineData("val | substr(-1, 2)")]
    [InlineData("val | substr(0, 2147483648)")]
    [InlineData("val | substr(suffix, 2)")]
    public void RejectsInvalidBuiltInArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RejectsSubstringOutsideInputBounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _evaluator.Evaluate("val | substr(13, 2)", _context, TestContext.Current.CancellationToken));
    }
}
