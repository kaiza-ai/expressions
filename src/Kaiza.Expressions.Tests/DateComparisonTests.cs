using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DateComparisonTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["order"] = new { dueDate = new DateOnly(2024, 2, 29) },
        ["cutoff"] = new DateOnly(2024, 3, 1),
        ["timestamp"] = new DateTime(2024, 2, 29, 10, 0, 0, DateTimeKind.Utc),
        ["unspecified"] = new DateTime(2024, 2, 29, 10, 0, 0, DateTimeKind.Unspecified),
        ["later"] = new DateTime(2024, 2, 29, 11, 0, 0, DateTimeKind.Utc),
        ["offset"] = new DateTimeOffset(2024, 2, 29, 12, 0, 0, TimeSpan.FromHours(2)),
        ["sameInstant"] = new DateTimeOffset(2024, 2, 29, 10, 0, 0, TimeSpan.Zero),
        ["earlierInstant"] = new DateTimeOffset(2024, 2, 29, 13, 0, 0, TimeSpan.FromHours(4))
    };

    [Theory]
    [InlineData("order.dueDate < cutoff", true)]
    [InlineData("cutoff <= order.dueDate", false)]
    [InlineData("order.dueDate | addDays(1) == cutoff", true)]
    [InlineData("order.dueDate != cutoff", true)]
    [InlineData("later > timestamp", true)]
    [InlineData("timestamp >= later", false)]
    [InlineData("timestamp == unspecified", true)]
    [InlineData("timestamp <= unspecified", true)]
    [InlineData("offset == sameInstant", true)]
    [InlineData("offset != sameInstant", false)]
    [InlineData("offset >= sameInstant", true)]
    [InlineData("offset > sameInstant", false)]
    [InlineData("earlierInstant < offset", true)]
    [InlineData("timestamp == offset", true)]
    [InlineData("offset <= timestamp", true)]
    [InlineData("offset < later", true)]
    [InlineData("timestamp < parseDate('2024-02-29T11:00:00Z')", true)]
    [InlineData("order.dueDate == timestamp", false)]
    [InlineData("unspecified == sameInstant", false)]
    [InlineData("order.dueDate == null", false)]
    [InlineData("order.dueDate != '2024-02-29'", true)]
    public void ComparesDates(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<bool>(
            _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("order.dueDate < timestamp")]
    [InlineData("offset > cutoff")]
    [InlineData("unspecified < offset")]
    [InlineData("cutoff <= null")]
    [InlineData("timestamp > '2024-02-28'")]
    [InlineData("100 > cutoff")]
    [InlineData("order.dueDate + 1")]
    public void RejectsIncompatibleDateOperands(string expression)
    {
        Assert.Throws<InvalidOperationException>(
            () => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ComparesDatesInTemplateConditions()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "{% if order.dueDate < cutoff && offset == timestamp %}Due soon{% else %}Later{% endif %}";

        Assert.Equal("Due soon", templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }
}
