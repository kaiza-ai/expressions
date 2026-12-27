using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DurationFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static readonly IReadOnlyDictionary<string, Value> Context = new Dictionary<string, Value>
    {
        ["interval"] = Value.From(" 01:30 "),
        ["start"] = Value.From(new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero)),
        ["duration"] = Value.From(TimeSpan.FromHours(36))
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("parseDuration('1.02:03:04')",
        TimeSpan.TicksPerDay + 2 * TimeSpan.TicksPerHour + 3 * TimeSpan.TicksPerMinute + 4 * TimeSpan.TicksPerSecond)]
    [InlineData("'-00:30:00' | parseDuration", -30 * TimeSpan.TicksPerMinute)]
    [InlineData("interval | parseDuration()", 90 * TimeSpan.TicksPerMinute)]
    [InlineData("parseDuration('2')", 2 * TimeSpan.TicksPerDay)]
    [InlineData("parseDuration('00:00:00.0000001')", 1)]
    [InlineData("parseDuration('10675199.02:48:05.4775807')", long.MaxValue)]
    [InlineData("'-10675199.02:48:05.4775808' | parseDuration", long.MinValue)]
    public void ParsesDurationValuesInDirectAndPipeCalls(string expression, long expectedTicks)
    {
        Assert.Equal(Value.From(TimeSpan.FromTicks(expectedTicks)), _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Theory]
    [InlineData("totalDays(duration)", "duration | totalDays", "1.5")]
    [InlineData("totalHours(duration)", "duration | totalHours()", "36")]
    [InlineData("totalMinutes(duration)", "duration | totalMinutes", "2160")]
    [InlineData("totalSeconds(duration)", "duration | totalSeconds", "129600")]
    public void ConvertsTheFullDurationInDirectAndPipeCalls(string direct, string pipe, string expected)
    {
        Value total = Value.From(decimal.Parse(expected, CultureInfo.InvariantCulture));

        Assert.Equal(total, _evaluator.Evaluate(direct, Context, Cancellation));
        Assert.Equal(total, _evaluator.Evaluate(pipe, Context, Cancellation));
    }

    [Theory]
    [InlineData("totalHours(parseDuration('00:00:00'))", "0")]
    [InlineData("totalMinutes(parseDuration('-00:01:30'))", "-1.5")]
    [InlineData("'00:01:30.25' | parseDuration | totalSeconds", "90.25")]
    [InlineData("totalMinutes(parseDuration('00:00:01'))", "0.0166666666666666666666666667")]
    [InlineData("totalSeconds(parseDuration('00:00:00.0000001'))", "0.0000001")]
    [InlineData("totalSeconds(parseDuration('10675199.02:48:05.4775807'))", "922337203685.4775807")]
    [InlineData("'-10675199.02:48:05.4775808' | parseDuration | totalSeconds", "-922337203685.4775808")]
    public void PreservesSignAndUsesDecimalPrecisionForDurationTotals(string expression, string expected)
    {
        Assert.Equal(Value.From(decimal.Parse(expected, CultureInfo.InvariantCulture)),
            _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Theory]
    [InlineData("totalDays(1)")]
    [InlineData("null | totalHours")]
    [InlineData("totalMinutes(interval)")]
    [InlineData("start | totalSeconds")]
    [InlineData("totalDays(duration, 1)")]
    [InlineData("duration | totalHours(1)")]
    public void RequiresADurationAndNoAdditionalArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Fact]
    public void UsesInvariantParsingAndSupportsDurationArithmeticInTemplates()
    {
        var templates = new TemplateEngine(_evaluator);
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            const string template =
                "{{ (start + (interval | parseDuration)) | formatDate('HH:mm') }} / {{ parseDuration('00:00:01.5') }}";

            Assert.Equal("01:30 / 00:00:01.5000000", templates.Evaluate(template, Context, Cancellation));
            Assert.Throws<FormatException>(() => _evaluator.Evaluate("parseDuration('1:02:03:04,5')", Context, Cancellation));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("parseDuration('')")]
    [InlineData("'bad' | parseDuration")]
    [InlineData("parseDuration('00:00:60')")]
    [InlineData("parseDuration('10675199.02:48:05.4775808')")]
    public void RejectsInvalidOrOutOfRangeDurationText(string expression)
    {
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Theory]
    [InlineData("parseDuration(1)")]
    [InlineData("null | parseDuration")]
    [InlineData("parseDuration('01:30', 'c')")]
    [InlineData("interval | parseDuration('c')")]
    public void RejectsInvalidInputsAndArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Fact]
    public void ChargesForTheInputText()
    {
        const string expression = "parseDuration('01:30')";
        var exact = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 7 });
        var below = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 6 });

        Assert.Equal(Value.From(TimeSpan.FromMinutes(90)), exact.Evaluate(expression, Context, Cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(() => below.Evaluate(expression, Context, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxEvaluationSteps), error.LimitName);
    }
}
