using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DirectFunctionCallTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From("abcdefghijklmn"),
        ["start"] = Value.From(1),
        ["len"] = Value.From(7),
        ["date"] = Value.From("2024-12-30")
    };

    [Theory]
    [InlineData("len(substr(val, 1, 5))", "val | substr(1, 5) | len", 5)]
    [InlineData("len(val | substr(start, 2 + 3))", "val | substr(start, 2 + 3) | len()", 5)]
    [InlineData("substr(val, 1, 5) | len", "val | substr(1, 5) | len", 5)]
    [InlineData("len(val)", "val | len", 14)]
    public void DirectAndPipeCallsAreEquivalent(string direct, string pipe, int expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(direct, _context, TestContext.Current.CancellationToken)).Data);
        Assert.Equal(expected, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(pipe, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void DirectCallsWorkWithOtherBuiltInFunctionGroups()
    {
        Assert.Equal(12.35m, Assert.IsType<Value.DecimalValue>(_evaluator.Evaluate("round(abs(-12.346), 2)", _context, TestContext.Current.CancellationToken)).Data);
        Assert.Equal(Value.From("2025-01-01"), _evaluator.Evaluate(
            "formatDate(addDays(parseDate(date), 2), 'yyyy-MM-dd')", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DirectAndPipeCallsShareCustomFunctions()
    {
        ExpressionFunction combine = (input, arguments) =>
        {
            string text = Assert.IsType<Value.StringValue>(input).Data;
            Assert.Collection(arguments,
                argument => Assert.Equal("bc", Assert.IsType<Value.StringValue>(argument).Data),
                argument => Assert.Equal(3, Assert.IsType<Value.IntegerValue>(argument).Data));
            return Value.From(text + ((Value.StringValue)arguments[0]).Data +
                ((Value.IntegerValue)arguments[1]).Data.ToString(System.Globalization.CultureInfo.InvariantCulture));
        };
        _evaluator.RegisterFunction("combine", combine);

        Assert.Equal(Value.From("prefixbc3"), _evaluator.Evaluate("combine('prefix', substr(val, start, 2), 1 + 2)", _context, TestContext.Current.CancellationToken));
        Assert.Equal(Value.From("prefixbc3"), _evaluator.Evaluate("'prefix' | combine(substr(val, start, 2), 1 + 2)", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void PassesExplicitNullAsTheInput()
    {
        _evaluator.RegisterFunction("fallback", (input, arguments) =>
        {
            Assert.Same(Value.Null, input);
            Assert.Empty(arguments);
            return Value.From("default");
        });

        Assert.Equal(Value.From("default"), _evaluator.Evaluate("fallback(null)", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ResolvesBareIdentifiersAsVariables()
    {
        Assert.Equal(7, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate("len", _context, TestContext.Current.CancellationToken)).Data);
        Assert.Equal(14, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate("len(val)", _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void ReportsUnknownDirectFunctions()
    {
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(
            () => _evaluator.Evaluate("val(val)", _context, TestContext.Current.CancellationToken));

        Assert.Contains("Unknown function 'val'.", error.Message);
    }

    [Theory]
    [InlineData("len()", 4)]
    [InlineData("len(", 4)]
    [InlineData("substr(val,)", 11)]
    [InlineData("substr(val 1)", 11)]
    public void ReportsMalformedDirectCallSyntax(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));

        Assert.Contains($"position {position}.", error.Message);
    }
}
