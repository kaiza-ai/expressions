using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DurationLiteralTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static readonly IReadOnlyDictionary<string, Value> EmptyContext = new Dictionary<string, Value>();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(" 01:30 ", 90 * TimeSpan.TicksPerMinute)]
    [InlineData("2", 2 * TimeSpan.TicksPerDay)]
    [InlineData("1.02:03:04", TimeSpan.TicksPerDay + 2 * TimeSpan.TicksPerHour + 3 * TimeSpan.TicksPerMinute + 4 * TimeSpan.TicksPerSecond)]
    [InlineData("-00:30:00", -30 * TimeSpan.TicksPerMinute)]
    [InlineData("00:00:00.0000001", 1)]
    [InlineData("10675199.02:48:05.4775807", long.MaxValue)]
    [InlineData("-10675199.02:48:05.4775808", long.MinValue)]
    public void EvaluatesDurationLiteralsWithTheSameRulesAsParseDuration(string text, long expectedTicks)
    {
        string expression = $"#'{text}'";
        Value expected = Value.From(TimeSpan.FromTicks(expectedTicks));

        Assert.Empty(_evaluator.ValidateExpression(expression, Cancellation));
        Assert.Equal(expected, _evaluator.Evaluate(expression, EmptyContext, Cancellation));
        Assert.Equal(expected, _evaluator.Evaluate($"parseDuration('{text}')", EmptyContext, Cancellation));
        Assert.Equal(expected,
            _evaluator.EvaluateParsedExpression(_evaluator.ParseExpression(expression, Cancellation), EmptyContext, Cancellation));
    }

    [Theory]
    [InlineData("#'01:30'+#'00:15' == #'01:45'")]
    [InlineData("-#'00:30' == #'-00:30'")]
    [InlineData("@'2026-01-01T09:30Z' + #'01:30:00' == @'2026-01-01T11:00Z'")]
    [InlineData("{timeout: #'00:00:30'}.timeout | totalSeconds == 30")]
    [InlineData("#'01:30' != '01:30'")]
    public void ComposesWithOperatorsAndFunctions(string expression)
    {
        Assert.Equal(Value.From(true), _evaluator.Evaluate(expression, EmptyContext, Cancellation));
    }

    [Fact]
    public void RendersDurationLiteralsNextToTemplateDelimitersAndComments()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "{% if #'00:15' < #'00:30' %}{# #'invalid' #}{{#'00:00:01.5'}}{% endif %}";

        Assert.Empty(templates.Validate(template, Cancellation));
        Assert.Equal("00:00:01.5000000", templates.Evaluate(template, EmptyContext, Cancellation));
        Assert.Equal("00:00:01.5000000", templates.Evaluate(templates.Parse(template, Cancellation), EmptyContext, Cancellation));
    }

    [Theory]
    [InlineData("#''")]
    [InlineData("#'tomorrow'")]
    [InlineData("#'00:00:60'")]
    [InlineData("#'10675199.02:48:05.4775808'")]
    [InlineData("#'01:30")]
    public void RejectsInvalidDurationLiteralsDuringParsing(string expression)
    {
        ValidationDiagnostic error = Assert.Single(_evaluator.ValidateExpression(expression, Cancellation));

        Assert.Equal(new SourceSpan(0, expression.Length), error.Span);
        Assert.Contains("duration literal", error.Message);
        Assert.Throws<FormatException>(() => _evaluator.ParseExpression(expression, Cancellation));
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, EmptyContext, Cancellation));
    }

    [Fact]
    public void MapsInvalidDurationLiteralsToTheirTemplateSourcePosition()
    {
        var templates = new TemplateEngine(_evaluator);
        const string literal = "#'invalid'";
        const string template = "{% if false %}\n{{ " + literal + " }}{% endif %}";

        ValidationDiagnostic error = Assert.Single(templates.Validate(template, Cancellation));

        Assert.Equal(new SourceSpan(template.IndexOf(literal, StringComparison.Ordinal), literal.Length), error.Span);
        Assert.Equal(2, error.Line);
        Assert.Throws<FormatException>(() => templates.Parse(template, Cancellation));
    }
}
