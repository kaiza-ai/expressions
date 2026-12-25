using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class NestedContextTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["order"] = new Dictionary<string, object?>
        {
            ["customer"] = new Dictionary<string, object?>
            {
                ["status"] = "approved",
                ["name"] = null,
                ["true"] = true
            },
            ["total"] = 125,
            ["shipping"] = null
        },
        ["settings"] = new Dictionary<string, string> { ["status"] = "approved" },
        ["record"] = new Order(new Customer("approved"), 50),
        ["indexed"] = new IndexedValue()
    };

    [Theory]
    [InlineData("order.customer.status == 'approved'")]
    [InlineData("order.customer.name == null")]
    [InlineData("order.customer.true")]
    [InlineData("settings.status == order.customer.status")]
    [InlineData("record.Customer.Status == order.customer.status")]
    [InlineData("order.total + record.Total == 175")]
    [InlineData("order.customer.status | upper | contains('APPROVED')")]
    [InlineData("'APPROVED' | lower | contains(record.Customer.Status)")]
    [InlineData("order.shipping != null && order.shipping.city == 'Paris'", false)]
    public void ResolvesNestedMembersInExpressions(string expression, bool expected = true)
    {
        Assert.Equal(expected, Assert.IsType<bool>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void UsesTheDictionaryComparerForNestedKeys()
    {
        var context = new Dictionary<string, object?>
        {
            ["order"] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["Status"] = "approved"
            }
        };

        Assert.Equal("approved", _evaluator.Evaluate("order.status", context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("missing.customer", "missing")]
    [InlineData("order.customer.missing", "missing")]
    [InlineData("order.Count", "Count")]
    [InlineData("record.Customer.status", "status")]
    [InlineData("record.Customer.Hidden", "Hidden")]
    [InlineData("record.Customer.StaticStatus", "StaticStatus")]
    [InlineData("indexed.Item", "Item")]
    public void ReportsUnknownMembers(string expression, string name)
    {
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(
            () => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));

        Assert.Contains($"'{name}'", error.Message);
    }

    [Fact]
    public void ReportsNullIntermediateMembers()
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => _evaluator.Evaluate("order.shipping.city", _context, TestContext.Current.CancellationToken));

        Assert.Contains("Cannot access member 'city' on a null value.", error.Message);
    }

    [Theory]
    [InlineData("order.", 6)]
    [InlineData("order..customer", 6)]
    [InlineData("order.'customer'", 6)]
    public void ReportsMalformedMemberPaths(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));

        Assert.Contains($"position {position}.", error.Message);
    }

    [Fact]
    public void StillParsesDecimalPoints()
    {
        Assert.Equal(126.5m, _evaluator.Evaluate("order.total + 1. + .5", _context, TestContext.Current.CancellationToken));
    }

    private sealed record Order(Customer Customer, int Total);

    private sealed record Customer(string Status)
    {
        private string Hidden => Status;

        public static string StaticStatus => "approved";
    }

    private sealed class IndexedValue
    {
        public int this[int index] => index;
    }
}
