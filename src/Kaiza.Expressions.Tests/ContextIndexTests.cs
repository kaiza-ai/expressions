using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ContextIndexTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["order"] = new Dictionary<string, object?>
        {
            ["items"] = new List<Item> { new(125m, "approved"), new(75m, "pending") }
        },
        ["prices"] = new[] { 125, 75 },
        ["matrix"] = new[] { new[] { 1, 2 }, new[] { 3, 4 } },
        ["rectangular"] = new int[2, 2],
        ["nullableItems"] = new List<string?> { null },
        ["empty"] = Array.Empty<int>(),
        ["missingItems"] = null,
        ["selected"] = 0
    };

    [Theory]
    [InlineData("order.items[0].Price > 100", true)]
    [InlineData("order.items[1].Price > 100", false)]
    [InlineData("order.items[selected + 1].Status == 'pending'", true)]
    [InlineData("prices[0] - prices[1] == 50", true)]
    [InlineData("matrix[1][0] == 3", true)]
    [InlineData("prices[matrix[0][0]] == 75", true)]
    [InlineData("nullableItems[0] == null", true)]
    [InlineData("order.items[0].Status | upper | contains('APPROVED')", true)]
    [InlineData("'PENDING' | lower | contains(order.items[1].Status)", true)]
    [InlineData("false && prices[2] > 0", false)]
    public void EvaluatesIndexedContextPaths(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<bool>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void ReturnsTheOriginalArrayElementType()
    {
        Assert.Equal(125, Assert.IsType<int>(_evaluator.Evaluate("prices[0]", _context, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("prices[-1]")]
    [InlineData("prices[2]")]
    [InlineData("prices[2147483648]")]
    [InlineData("order.items[2]")]
    [InlineData("empty[0]")]
    public void RejectsIndexesOutsideCollectionBounds(string expression)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("prices[.5]")]
    [InlineData("prices['0']")]
    [InlineData("prices[true]")]
    [InlineData("missingItems[0]")]
    [InlineData("order[0]")]
    [InlineData("rectangular[0]")]
    public void RejectsInvalidIndexOperands(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("prices[]", 7)]
    [InlineData("prices[0", 8)]
    [InlineData("prices[0,1]", 8)]
    public void ReportsMalformedIndexSyntax(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));

        Assert.Contains($"position {position}.", error.Message);
    }

    private sealed record Item(decimal Price, string Status);
}
