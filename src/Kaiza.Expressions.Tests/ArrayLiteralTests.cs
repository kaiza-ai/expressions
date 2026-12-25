using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ArrayLiteralTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _emptyContext = new Dictionary<string, object?>();

    [Theory]
    [InlineData("sum([1, 2, 3])", 6)]
    [InlineData("[1, 2, 3] | average", 2)]
    [InlineData("sum(first([[1, 2], [3]]))", 3)]
    [InlineData("sum([])", 0)]
    [InlineData("[] | sum", 0)]
    public void AggregatesArrayLiteralsWithoutContextValues(string expression, int expected)
    {
        Assert.Equal((decimal)expected, Assert.IsType<decimal>(_evaluator.Evaluate(expression, _emptyContext, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("count([])")]
    [InlineData("[] | count")]
    public void CountsEmptyArrayLiterals(string expression)
    {
        Assert.Equal(0, Assert.IsType<int>(_evaluator.Evaluate(expression, _emptyContext, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("average([])")]
    [InlineData("[] | average")]
    public void KeepsTheAggregateRulesForEmptyArrayLiterals(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _emptyContext, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EvaluatesArrayElementsAsExpressionsInOrder()
    {
        var context = new Dictionary<string, object?>
        {
            ["val"] = 2,
            ["items"] = new[] { 3 }
        };

        object?[] result = Assert.IsType<object?[]>(
            _evaluator.Evaluate("[val + items[0], 'a,b' | upper, sum([1, 2]), null]", context, TestContext.Current.CancellationToken));

        Assert.Equal(new object?[] { 5m, "A,B", 3m, null }, result);
    }

    [Fact]
    public void ReturnsAnEmptyArrayForAnEmptyLiteral()
    {
        Assert.Empty(Assert.IsType<object?[]>(_evaluator.Evaluate("[]", _emptyContext, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("[1, 2", 5)]
    [InlineData("[1 2]", 3)]
    [InlineData("[1,]", 3)]
    [InlineData("sum([1, 2)", 9)]
    public void ReportsMalformedArrayLiteralPositions(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(
            () => _evaluator.Evaluate(expression, _emptyContext, TestContext.Current.CancellationToken));

        Assert.Contains($"position {position}.", error.Message);
    }
}
