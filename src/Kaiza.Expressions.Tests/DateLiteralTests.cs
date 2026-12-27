using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DateLiteralTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static readonly IReadOnlyDictionary<string, Value> Context = new Dictionary<string, Value>();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("@'2024-02-29'", "2024-02-29T00:00:00.0000000+00:00")]
    [InlineData("@'2024-02-29T09:30Z'", "2024-02-29T09:30:00.0000000+00:00")]
    [InlineData("@'2024-02-29T09:30:45Z'", "2024-02-29T09:30:45.0000000+00:00")]
    [InlineData("@'2024-02-29T09:30:45.1234567+05:30'", "2024-02-29T09:30:45.1234567+05:30")]
    [InlineData("@'2024-02-29T09:30-04:00'", "2024-02-29T09:30:00.0000000-04:00")]
    public void EvaluatesDatesAndPreservesExplicitOffsets(string expression, string expected)
    {
        Assert.Empty(_evaluator.ValidateExpression(expression, Cancellation));
        ParsedExpression parsed = _evaluator.ParseExpression(expression, Cancellation);

        AssertDate(expected, _evaluator.Evaluate(expression, Context, Cancellation));
        AssertDate(expected, _evaluator.EvaluateParsedExpression(parsed, Context, Cancellation));
    }

    [Theory]
    [InlineData("@'2024-02-29'<@'2024-03-01'", true)]
    [InlineData("@'2024-02-29T12:00:00+02:00' == @'2024-02-29T10:00:00Z'", true)]
    [InlineData("@'2024-02-29' == '2024-02-29'", false)]
    [InlineData("@'2024-03-01'-@'2024-02-29' == parseDuration('1')", true)]
    public void ComposesWithExistingOperators(string expression, bool expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Fact]
    public void ComposesWithPipesAndTemplateConditions()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "{% if @'2024-02-29' < @'2024-03-01' %}" +
            "{{ @'2024-02-29T23:30:00+05:30' | addDuration(#'01:30') | formatDate('yyyy-MM-dd HH:mm zzz') }}{% endif %}";

        Assert.Empty(templates.Validate(template, Cancellation));
        Assert.Equal("2024-03-01 01:00 +05:30", templates.Evaluate(template, Context, Cancellation));
        Assert.Equal("2024-03-01 01:00 +05:30", templates.Evaluate(templates.Parse(template, Cancellation), Context, Cancellation));
    }

    [Theory]
    [InlineData("@''")]
    [InlineData("@'2023-02-29'")]
    [InlineData("@'29/02/2024'")]
    [InlineData("@'2024-02-29T09:30:00'")]
    [InlineData("@'2024-02-29T09:30:00+0530'")]
    [InlineData("@'2024-02-29T09:30:00+5:30'")]
    [InlineData("@'2024-02-29T09:30:00+15:00'")]
    [InlineData("@'2024-02-29T09:30:00+05:60'")]
    [InlineData("@'2024-02-29T09:30:00.Z'")]
    [InlineData("@'2024-02-29T09:30:00.12345678Z'")]
    [InlineData("@'2024-02-29 09:30:00Z'")]
    [InlineData("@' 2024-02-29 '")]
    [InlineData("@'2024-02-29")]
    public void RejectsInvalidDateLiteralsDuringParsing(string expression)
    {
        ValidationDiagnostic error = Assert.Single(_evaluator.ValidateExpression(expression, Cancellation));

        Assert.Equal(new SourceSpan(0, expression.Length), error.Span);
        Assert.Contains("date literal", error.Message);
        Assert.Throws<FormatException>(() => _evaluator.ParseExpression(expression, Cancellation));
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Fact]
    public void MapsInvalidDateLiteralsToTheOriginalTemplateSource()
    {
        var templates = new TemplateEngine(_evaluator);
        const string literal = "@'2024-02-29T09:30:00'";
        const string template = "{% if false %}\n{{ " + literal + " }}{% endif %}";

        ValidationDiagnostic error = Assert.Single(templates.Validate(template, Cancellation));

        Assert.Equal(new SourceSpan(template.IndexOf(literal, StringComparison.Ordinal), literal.Length), error.Span);
        Assert.Equal(2, error.Line);
        Assert.Throws<FormatException>(() => templates.Parse(template, Cancellation));
    }

    private static void AssertDate(string expected, Value result) =>
        Assert.Equal(expected, Assert.IsType<Value.DateTimeValue>(result).Data.ToString("O", CultureInfo.InvariantCulture));
}
