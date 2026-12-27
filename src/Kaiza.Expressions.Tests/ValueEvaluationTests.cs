using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ValueEvaluationTests
{
    private static readonly IReadOnlyDictionary<string, Value> Bindings = new Dictionary<string, Value>
    {
        ["max"] = Value.From(long.MaxValue),
        ["min"] = Value.From(long.MinValue),
        ["decimalMax"] = Value.From(decimal.MaxValue),
        ["date"] = Value.From(new DateTimeOffset(2025, 6, 2, 10, 0, 0, TimeSpan.FromHours(2))),
        ["hour"] = Value.From(TimeSpan.FromHours(1)),
        ["other"] = Value.From(new Dictionary<string, object?> { ["items"] = new object?[] { 1m, null } }),
        ["same"] = Value.From(new Dictionary<string, object?> { ["items"] = new object?[] { 1, null } })
    };

    private readonly ExpressionEvaluator _evaluator = new();

    private Value Evaluate(string expression) =>
        _evaluator.Evaluate(expression, Bindings, TestContext.Current.CancellationToken);

    [Fact]
    public void UsesCheckedIntegerArithmeticAndPreciseDecimalPromotion()
    {
        Assert.Equal(Value.From(9L), Evaluate("6 + 3"));
        Assert.Equal(Value.From(long.MinValue), Evaluate("-9223372036854775808"));
        Assert.Equal(Value.From(9223372036854775808m), Evaluate("9223372036854775808"));
        Assert.Equal(Value.From(9223372036854775807.1m), Evaluate("max + .1"));
        Assert.Equal(Value.From(0.5m), Evaluate("1 / 2"));
        Assert.Equal(Value.From(0.1234567890123456789012345678m), Evaluate("0.1234567890123456789012345677 + .0000000000000000000000000001"));
        Assert.Throws<OverflowException>(() => Evaluate("max + 1"));
        Assert.Throws<OverflowException>(() => Evaluate("max * 2"));
        Assert.Throws<OverflowException>(() => Evaluate("-9223372036854775808 - 1"));
        Assert.Throws<OverflowException>(() => Evaluate("-min"));
        Assert.Throws<OverflowException>(() => Evaluate("decimalMax + 1"));
        Assert.Throws<DivideByZeroException>(() => Evaluate("1 / 0.0"));
    }

    [Theory]
    [InlineData("other == same")]
    [InlineData("same.items == [1.0, null]")]
    [InlineData("date == parseDate('2025-06-02T08:00:00Z')")]
    [InlineData("date + hour > date")]
    [InlineData("date + hour - date == hour")]
    [InlineData("hour + hour > hour")]
    [InlineData("hour - hour == -hour + hour")]
    [InlineData("null != false")]
    public void ComparesNestedNumbersDatesAndDurations(string expression) =>
        Assert.Same(Value.True, Evaluate(expression));

    [Theory]
    [InlineData("hour + 1")]
    [InlineData("date < hour")]
    [InlineData("null + 1")]
    [InlineData("null < 1")]
    [InlineData("'2' < 3")]
    public void RejectsIncompatibleOperands(string expression) =>
        Assert.Throws<InvalidOperationException>(() => Evaluate(expression));

    [Fact]
    public void FormatsScalarAndNestedValuesThroughBothRenderingPaths()
    {
        var templates = new TemplateEngine(_evaluator);
        const string source = "{% if true %}{{ null }}|{{ false }}|{{ max }}|{{ 2.50 }}|{{ 'text' | upper }}|" +
            "{{ date }}|{{ hour }}|{{ same }}|{{ same.items | toString }}{% endif %}";
        const string expected = """|False|9223372036854775807|2.50|TEXT|06/02/2025 10:00:00 +02:00|01:00:00|{"items":[1,null]}|[1,null]""";
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        Assert.Equal(expected, templates.Evaluate(source, Bindings, cancellation));
        Assert.Equal(expected, templates.Evaluate(templates.Parse(source, cancellation), Bindings, cancellation));
    }
}
