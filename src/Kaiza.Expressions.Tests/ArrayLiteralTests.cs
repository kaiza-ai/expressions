using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ArrayLiteralTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _emptyContext = new Dictionary<string, Value>();

    [Theory]
    [InlineData("sum([1, 2, 3])", 6)]
    [InlineData("[1, 2, 3] | average", 2)]
    [InlineData("sum(first([[1, 2], [3]]))", 3)]
    [InlineData("sum([])", 0)]
    [InlineData("[] | sum", 0)]
    public void AggregatesArrayLiteralsWithoutContextValues(string expression, int expected)
    {
        Assert.Equal((decimal)expected, Assert.IsType<Value.DecimalValue>(_evaluator.Evaluate(expression, _emptyContext, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("count([])")]
    [InlineData("[] | count")]
    public void CountsEmptyArrayLiterals(string expression)
    {
        Assert.Equal(0, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(expression, _emptyContext, TestContext.Current.CancellationToken)).Data);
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
        var context = new Dictionary<string, Value>
        {
            ["val"] = Value.From(2),
            ["items"] = Value.From(new[] { 3 })
        };

        var result = Assert.IsType<Value.ArrayValue>(
            _evaluator.Evaluate("[val + items[0], 'a,b' | upper, sum([1, 2]), null]", context, TestContext.Current.CancellationToken)).Data;

        Assert.Equal(new[] { Value.From(5), Value.From("A,B"), Value.From(3m), Value.Null }, result);
    }

    [Fact]
    public void ReturnsAnEmptyArrayForAnEmptyLiteral()
    {
        Assert.Empty(Assert.IsType<Value.ArrayValue>(_evaluator.Evaluate("[]", _emptyContext, TestContext.Current.CancellationToken)).Data);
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
