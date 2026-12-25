using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DirectFunctionCallTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["val"] = "abcdefghijklmn",
        ["start"] = 1,
        ["len"] = 7,
        ["date"] = "2024-12-30"
    };

    [Theory]
    [InlineData("len(substr(val, 1, 5))", "val | substr(1, 5) | len", 5)]
    [InlineData("len(val | substr(start, 2 + 3))", "val | substr(start, 2 + 3) | len()", 5)]
    [InlineData("substr(val, 1, 5) | len", "val | substr(1, 5) | len", 5)]
    [InlineData("len(val)", "val | len", 14)]
    public void DirectAndPipeCallsAreEquivalent(string direct, string pipe, int expected)
    {
        Assert.Equal(expected, Assert.IsType<int>(_evaluator.Evaluate(direct, _context, TestContext.Current.CancellationToken)));
        Assert.Equal(expected, Assert.IsType<int>(_evaluator.Evaluate(pipe, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void DirectCallsWorkWithOtherBuiltInFunctionGroups()
    {
        Assert.Equal(12.35m, Assert.IsType<decimal>(_evaluator.Evaluate("round(abs(-12.346), 2)", _context, TestContext.Current.CancellationToken)));
        Assert.Equal("2025-01-01", _evaluator.Evaluate(
            "formatDate(addDays(parseDate(date), 2), 'yyyy-MM-dd')", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DirectAndPipeCallsShareCustomFunctions()
    {
        ExpressionFunction join = (input, arguments) =>
        {
            string text = Assert.IsType<string>(input);
            Assert.Collection(arguments,
                argument => Assert.Equal("bc", Assert.IsType<string>(argument)),
                argument => Assert.Equal(3m, Assert.IsType<decimal>(argument)));
            return text + arguments[0] + arguments[1];
        };
        _evaluator.RegisterFunction("join", join);

        Assert.Equal("prefixbc3", _evaluator.Evaluate("join('prefix', substr(val, start, 2), 1 + 2)", _context, TestContext.Current.CancellationToken));
        Assert.Equal("prefixbc3", _evaluator.Evaluate("'prefix' | join(substr(val, start, 2), 1 + 2)", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void PassesExplicitNullAsTheInput()
    {
        _evaluator.RegisterFunction("fallback", (input, arguments) =>
        {
            Assert.Null(input);
            Assert.Empty(arguments);
            return "default";
        });

        Assert.Equal("default", _evaluator.Evaluate("fallback(null)", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ResolvesBareIdentifiersAsVariables()
    {
        Assert.Equal(7, Assert.IsType<int>(_evaluator.Evaluate("len", _context, TestContext.Current.CancellationToken)));
        Assert.Equal(14, Assert.IsType<int>(_evaluator.Evaluate("len(val)", _context, TestContext.Current.CancellationToken)));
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
