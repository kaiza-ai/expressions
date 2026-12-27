using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DateFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From(new DateOnly(2024, 2, 23)),
        ["timestamp"] = Value.From(new DateTime(2024, 12, 31, 13, 45, 0, DateTimeKind.Utc)),
        ["offsetTimestamp"] = Value.From(new DateTimeOffset(2024, 12, 31, 23, 45, 0, TimeSpan.FromMinutes(330))),
        ["maxDate"] = Value.From(DateOnly.MaxValue),
        ["days"] = Value.From(6),
        ["duration"] = Value.From(TimeSpan.FromMinutes(90))
    };

    [Theory]
    [InlineData("val | addDays(7) | formatDate('yyyy-MM-dd')", "2024-03-01")]
    [InlineData("val | addDays(days + 1) | formatDate('yyyy-MM-dd')", "2024-03-01")]
    [InlineData("timestamp | addDays(1) | formatDate('yyyy-MM-dd HH:mm')", "2025-01-01 13:45")]
    [InlineData("offsetTimestamp | addDays(-1) | formatDate('yyyy-MM-dd HH:mm zzz')", "2024-12-30 23:45 +05:30")]
    [InlineData("'2024-03-01' | parseDate | addDays(-1) | formatDate('yyyy-MM-dd')", "2024-02-29")]
    [InlineData("'31.12.2024' | parseDate('dd.MM.yyyy') | addDays(1) | formatDate('yyyy-MM-dd')", "2025-01-01")]
    public void AppliesDateFunctionsInPipelines(string expression, string expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.StringValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("'2024-02-29' | parseDate", 0, 0)]
    [InlineData("'2024-02-29T13:45:00+05:30' | parseDate()", 13, 330)]
    public void PreservesExplicitOffsetsAndAssumesUtcOtherwise(string expression, int hour, int offsetMinutes)
    {
        DateTimeOffset date = Assert.IsType<Value.DateTimeValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data;

        Assert.Equal(new DateOnly(2024, 2, 29), DateOnly.FromDateTime(date.DateTime));
        Assert.Equal(hour, date.Hour);
        Assert.Equal(TimeSpan.FromMinutes(offsetMinutes), date.Offset);
    }

    [Fact]
    public void PreservesTheOffsetWhenAddingDays()
    {
        Assert.Equal(Value.From(new DateOnly(2024, 2, 24)),
            _evaluator.Evaluate("val | addDays(1)", _context, TestContext.Current.CancellationToken));
        DateTimeOffset timestamp = Assert.IsType<Value.DateTimeValue>(_evaluator.Evaluate("timestamp | addDays(1)", _context, TestContext.Current.CancellationToken)).Data;
        Assert.Equal(new DateTimeOffset(2025, 1, 1, 13, 45, 0, TimeSpan.Zero), timestamp);
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
        DateTimeOffset offsetTimestamp = Assert.IsType<Value.DateTimeValue>(
            _evaluator.Evaluate("offsetTimestamp | addDays(0)", _context, TestContext.Current.CancellationToken)).Data;
        Assert.Equal(TimeSpan.FromMinutes(330), offsetTimestamp.Offset);
    }

    [Theory]
    [InlineData("addDuration(offsetTimestamp, duration)", "2025-01-01T01:15:00.0000000+05:30")]
    [InlineData("offsetTimestamp | addDuration(duration)", "2025-01-01T01:15:00.0000000+05:30")]
    [InlineData("addDuration(offsetTimestamp, '01:30')", "2025-01-01T01:15:00.0000000+05:30")]
    [InlineData("offsetTimestamp | addDuration('-00:45:00.0000001')", "2024-12-31T22:59:59.9999999+05:30")]
    [InlineData("addDuration(offsetTimestamp, parseDuration('-00:45:00'))", "2024-12-31T23:00:00.0000000+05:30")]
    [InlineData("offsetTimestamp | addDuration(parseDuration('00:00:00.0000001'))", "2024-12-31T23:45:00.0000001+05:30")]
    public void AddsDurationsInDirectAndPipeCallsPreservingTheOffset(string expression, string expected)
    {
        Value result = _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken);

        Assert.Equal(expected, Assert.IsType<Value.DateTimeValue>(result).Data.ToString("O", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void UsesInvariantCultureForParsingAndFormatting()
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal(Value.From("29 February"), _evaluator.Evaluate(
                "'February 29, 2024' | parseDate | formatDate('dd MMMM')", _context, TestContext.Current.CancellationToken));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("'2023-02-29' | parseDate")]
    [InlineData("'2024-12-31' | parseDate('dd.MM.yyyy')")]
    [InlineData("timestamp | formatDate('Q')")]
    [InlineData("addDuration(offsetTimestamp, 'invalid')")]
    [InlineData("offsetTimestamp | addDuration('10675199.02:48:05.4775808')")]
    public void RejectsInvalidDateAndDurationTextAndFormats(string expression)
    {
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("val | parseDate")]
    [InlineData("'2024-01-01' | parseDate(1)")]
    [InlineData("'2024-01-01' | parseDate('yyyy-MM-dd', 'd')")]
    [InlineData("val | formatDate")]
    [InlineData("val | formatDate('')")]
    [InlineData("null | formatDate('yyyy-MM-dd')")]
    [InlineData("val | addDays")]
    [InlineData("val | addDays(1, 2)")]
    [InlineData("val | addDays(0.5)")]
    [InlineData("val | addDays(2147483648)")]
    [InlineData("val | addDays('1')")]
    [InlineData("1 | addDays(1)")]
    [InlineData("addDuration(1, duration)")]
    [InlineData("offsetTimestamp | addDuration(1)")]
    [InlineData("addDuration(offsetTimestamp, null)")]
    [InlineData("offsetTimestamp | addDuration")]
    [InlineData("addDuration(offsetTimestamp, duration, duration)")]
    public void RejectsInvalidDateInputsAndArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("maxDate | addDays(1)")]
    [InlineData("addDuration(maxDate, parseDuration('1'))")]
    [InlineData("maxDate | addDuration(parseDuration('1'))")]
    [InlineData("maxDate | addDuration('1')")]
    public void RejectsDatesOutsideTheSupportedRange(string expression)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ChargesForParsingDurationText()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 7 });

        Assert.Equal(_evaluator.Evaluate("offsetTimestamp + duration", _context, cancellation),
            evaluator.Evaluate("addDuration(offsetTimestamp, duration)", _context, cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => evaluator.Evaluate("addDuration(offsetTimestamp, '01:30')", _context, cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxEvaluationSteps), error.LimitName);
    }
}
