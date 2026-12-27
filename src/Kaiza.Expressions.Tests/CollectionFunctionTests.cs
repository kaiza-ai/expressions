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
        ["record"] = Value.From(new Dictionary<string, object?> { ["Name"] = "Notebook", ["name"] = null }),
        ["copy"] = Value.From(new Dictionary<string, object?> { ["name"] = null, ["Name"] = "Notebook" }),
        ["emptyObject"] = Value.Object([]),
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
    [InlineData("count(record)", 2)]
    [InlineData("record | count", 2)]
    [InlineData("count(emptyObject)", 0)]
    public void ReturnsCountsAndPreservesNumericElementTypes(string expression, int expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("contains([1, 2], 2.0)", true)]
    [InlineData("nullableItems | contains(null)", true)]
    [InlineData("contains([[1, 2], [3]], [1.0, 2])", true)]
    [InlineData("[record] | contains(copy)", true)]
    [InlineData("contains([], null)", false)]
    [InlineData("['Notebook'] | contains('notebook')", false)]
    public void ChecksArrayMembershipUsingExpressionEquality(string expression, bool expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("keys(record)")]
    [InlineData("record | keys")]
    public void ReturnsAllObjectKeysRegardlessOfTheirValues(string expression)
    {
        var keys = Assert.IsType<Value.ArrayValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));

        Assert.Equal(2, keys.Data.Length);
        Assert.Contains(Value.From("Name"), keys.Data);
        Assert.Contains(Value.From("name"), keys.Data);
    }

    [Fact]
    public void ReturnsAnEmptyArrayForAnEmptyObject()
    {
        var keys = Assert.IsType<Value.ArrayValue>(_evaluator.Evaluate("keys(emptyObject)", _context, TestContext.Current.CancellationToken));

        Assert.Empty(keys.Data);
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
    [InlineData("record | count(1)")]
    [InlineData("keys(items)")]
    [InlineData("record | keys('Name')")]
    [InlineData("contains(record, 'Name')")]
    [InlineData("items | contains")]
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
    [InlineData("min(100)", "100")]
    [InlineData("max(100)", "100")]
    [InlineData("-2.5 | min", "-2.5")]
    [InlineData("2.5 | max", "2.5")]
    [InlineData("min(100, 200)", "100")]
    [InlineData("max(100, 200)", "200")]
    [InlineData("min(100, 200, -2.5, 300)", "-2.5")]
    [InlineData("max(100, 200, 300.5, 50)", "300.5")]
    [InlineData("200 | min(-2.5)", "-2.5")]
    [InlineData("1 | max(2.5)", "2.5")]
    [InlineData("-10 | min(-2.5, 2, 3)", "-10")]
    [InlineData("1 | max(2.5, 3, 4)", "4")]
    public void ComparesNumericArgumentsAsDecimals(string expression, string expected)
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
    [InlineData("min('100')")]
    [InlineData("max(null)")]
    [InlineData("max(100, 200, '300')")]
    [InlineData("max(numbers, 200)")]
    [InlineData("min(100, numbers)")]
    [InlineData("min('100', 200)")]
    [InlineData("max(100, null)")]
    public void RejectsInvalidAggregateInputsAndExtraArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }
}
