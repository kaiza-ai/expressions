using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ExpressionFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From("abcdefghijklmn"),
        ["offset"] = Value.From(1),
        ["suffix"] = Value.From("!"),
        ["empty"] = Value.Null
    };

    [Theory]
    [InlineData("val | len", 14)]
    [InlineData("val | len()", 14)]
    [InlineData("val | substr(2, 10) | len", 10)]
    [InlineData("val | substr(2, 10) | substr(1, 4) | len()", 4)]
    [InlineData("val | substr(14, 0) | len", 0)]
    public void AppliesBuiltInFunctionsInPipelineOrder(string expression, int expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void EvaluatesArgumentExpressionsBeforeInvokingCustomFunction()
    {
        _evaluator.RegisterFunction("format", (input, arguments) =>
        {
            Assert.Equal("abcdefghijklmn", Assert.IsType<Value.StringValue>(input).Data);
            Assert.Collection(arguments,
                value => Assert.Equal(2, Assert.IsType<Value.IntegerValue>(value).Data),
                value => Assert.Equal("bc", Assert.IsType<Value.StringValue>(value).Data),
                value => Assert.True(Assert.IsType<Value.BooleanValue>(value).Data),
                value => Assert.Equal("!", Assert.IsType<Value.StringValue>(value).Data));
            return arguments[1];
        });

        Value result = _evaluator.Evaluate(
            "val | format(offset + 1, val | substr(offset, (offset + 1)), offset >= 1, suffix)",
            _context, TestContext.Current.CancellationToken);

        Assert.Equal(Value.From("bc"), result);
    }

    [Theory]
    [InlineData("empty | fallback")]
    [InlineData("empty | fallback()")]
    public void PassesNullInputAndNoAdditionalArguments(string expression)
    {
        _evaluator.RegisterFunction("fallback", (input, arguments) =>
        {
            Assert.Same(Value.Null, input);
            Assert.Empty(arguments);
            return Value.From("default");
        });

        Assert.Equal(Value.From("default"), _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("offset + 2 | twice", 5)]
    [InlineData("(offset + 2) | twice", 6)]
    [InlineData("-2 | twice", -4)]
    [InlineData("val | len + 1", 15)]
    public void AppliesPipePrecedence(string expression, int expected)
    {
        _evaluator.RegisterFunction("twice", (input, _) => Value.From(Assert.IsType<Value.IntegerValue>(input).Data * 2));

        Assert.Equal(expected, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void ComparesPipelineResults()
    {
        Assert.True(Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate("val | len >= 14", _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void RegistersFunctionsPerEvaluator()
    {
        _evaluator.RegisterFunction("identity", (input, _) => input);

        Assert.Equal(Value.From("abcdefghijklmn"), _evaluator.Evaluate("val | identity", _context, TestContext.Current.CancellationToken));
        Assert.Throws<KeyNotFoundException>(
            () => new ExpressionEvaluator().Evaluate("val | identity", _context, TestContext.Current.CancellationToken));
        Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate("val | Identity", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("2nd")]
    [InlineData("true")]
    [InlineData("and")]
    [InlineData("or")]
    [InlineData("not")]
    [InlineData("substr")]
    public void RejectsInvalidOrReservedFunctionNames(string name)
    {
        Assert.Throws<ArgumentException>(() => _evaluator.RegisterFunction(name, (input, _) => input));
    }

    [Fact]
    public void RejectsDuplicateCustomRegistration()
    {
        _evaluator.RegisterFunction("identity", (input, _) => input);
        Assert.Throws<ArgumentException>(() => _evaluator.RegisterFunction("identity", (_, _) => Value.Null));
        Assert.Equal(Value.From("abcdefghijklmn"), _evaluator.Evaluate("val | identity", _context, TestContext.Current.CancellationToken));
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
