using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class CollectionFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["numbers"] = Value.From(new[] { 10, 20, 30 }),
        ["amounts"] = Value.From(new List<decimal> { -2.5m, 4m }),
        ["mixedNumbers"] = Value.From(new object[] { 2.5d, 3L, -1.5m }),
        ["mixedValues"] = Value.From(new object[] { 1, true }),
        ["items"] = Value.From(new List<string> { "first item", "last item" }),
        ["nullableItems"] = Value.From(new List<string?> { null, "middle", null }),
        ["emptyArray"] = Value.From(Array.Empty<int>()),
        ["emptyList"] = Value.From(new List<string>()),
        ["emptyNumbers"] = Value.From(new List<decimal>()),
    };

    [Theory]
    [InlineData("numbers | count", 3)]
    [InlineData("count(numbers)", 3)]
    [InlineData("items | count()", 2)]
    [InlineData("count(items)", 2)]
    [InlineData("numbers | first", 10)]
    [InlineData("first(numbers)", 10)]
    [InlineData("numbers | last", 30)]
    [InlineData("last(numbers)", 30)]
    [InlineData("emptyArray | count", 0)]
    [InlineData("count(emptyList)", 0)]
    public void ReturnsCountsAndPreservesNumericElementTypes(string expression, int expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("items | first", "first item")]
    [InlineData("first(items)", "first item")]
    [InlineData("items | last()", "last item")]
    [InlineData("last(items)", "last item")]
    [InlineData("items | first | upper", "FIRST ITEM")]
    [InlineData("upper(last(items))", "LAST ITEM")]
    public void ReturnsListElementsAndSupportsChaining(string expression, string expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.StringValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("first(nullableItems)")]
    [InlineData("nullableItems | last")]
    public void ReturnsNullElements(string expression)
    {
        Assert.Same(Value.Null, _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("emptyArray | first")]
    [InlineData("first(emptyList)")]
    [InlineData("last(emptyArray)")]
    [InlineData("emptyList | last")]
    public void RejectsEmptyCollectionsWhenSelectingAnElement(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("count(null)")]
    [InlineData("'text' | first")]
    [InlineData("last(42)")]
    [InlineData("numbers | count(1)")]
    [InlineData("first(items, 1)")]
    [InlineData("items | last(1)")]
    public void RejectsInvalidInputsAndExtraArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("numbers | sum", "60")]
    [InlineData("sum(amounts)", "1.5")]
    [InlineData("numbers | min", "10")]
    [InlineData("min(amounts)", "-2.5")]
    [InlineData("numbers | max", "30")]
    [InlineData("max(amounts)", "4")]
    [InlineData("numbers | average", "20")]
    [InlineData("average(amounts)", "0.75")]
    [InlineData("sum(mixedNumbers)", "4")]
    [InlineData("mixedNumbers | average | round(2)", "1.33")]
    [InlineData("emptyArray | sum", "0")]
    [InlineData("sum(emptyNumbers)", "0")]
    public void AggregatesNumericCollectionsAsDecimals(string expression, string expected)
    {
        decimal result = Assert.IsType<Value.DecimalValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data;

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result);
    }

    [Theory]
    [InlineData("min(emptyArray)")]
    [InlineData("emptyNumbers | min")]
    [InlineData("max(emptyNumbers)")]
    [InlineData("emptyArray | max")]
    [InlineData("average(emptyArray)")]
    [InlineData("emptyNumbers | average")]
    public void RejectsEmptyCollectionsForAggregatesWithoutAnEmptyResult(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("sum(items)")]
    [InlineData("mixedValues | min")]
    [InlineData("max(nullableItems)")]
    [InlineData("average(mixedValues)")]
    [InlineData("sum(null)")]
    [InlineData("numbers | average(1)")]
    public void RejectsInvalidAggregateInputsAndExtraArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }
}
