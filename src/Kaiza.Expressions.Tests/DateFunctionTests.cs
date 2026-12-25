using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DateFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["val"] = new DateOnly(2024, 2, 23),
        ["timestamp"] = new DateTime(2024, 12, 31, 13, 45, 0, DateTimeKind.Utc),
        ["offsetTimestamp"] = new DateTimeOffset(2024, 12, 31, 23, 45, 0, TimeSpan.FromMinutes(330)),
        ["maxDate"] = DateOnly.MaxValue,
        ["days"] = 6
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
        Assert.Equal(expected, Assert.IsType<string>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("'2024-02-29' | parseDate", 0, 0)]
    [InlineData("'2024-02-29T13:45:00+05:30' | parseDate()", 13, 330)]
    public void PreservesExplicitOffsetsAndAssumesUtcOtherwise(string expression, int hour, int offsetMinutes)
    {
        DateTimeOffset date = Assert.IsType<DateTimeOffset>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));

        Assert.Equal(new DateOnly(2024, 2, 29), DateOnly.FromDateTime(date.DateTime));
        Assert.Equal(hour, date.Hour);
        Assert.Equal(TimeSpan.FromMinutes(offsetMinutes), date.Offset);
    }

    [Fact]
    public void PreservesTheDateTypeAndKindWhenAddingDays()
    {
        Assert.Equal(new DateOnly(2024, 2, 24),
            Assert.IsType<DateOnly>(_evaluator.Evaluate("val | addDays(1)", _context, TestContext.Current.CancellationToken)));
        DateTime timestamp = Assert.IsType<DateTime>(_evaluator.Evaluate("timestamp | addDays(1)", _context, TestContext.Current.CancellationToken));
        Assert.Equal(new DateTime(2025, 1, 1, 13, 45, 0, DateTimeKind.Utc), timestamp);
        Assert.Equal(DateTimeKind.Utc, timestamp.Kind);
        DateTimeOffset offsetTimestamp = Assert.IsType<DateTimeOffset>(
            _evaluator.Evaluate("offsetTimestamp | addDays(0)", _context, TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.FromMinutes(330), offsetTimestamp.Offset);
    }

    [Fact]
    public void UsesInvariantCultureForParsingAndFormatting()
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal("29 February", _evaluator.Evaluate(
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
    public void RejectsInvalidDateTextAndFormats(string expression)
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
    public void RejectsInvalidDateInputsAndArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RejectsDatesOutsideTheSupportedRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _evaluator.Evaluate("maxDate | addDays(1)", _context, TestContext.Current.CancellationToken));
    }
}
