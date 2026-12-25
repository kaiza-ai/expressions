using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ConversionFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["count"] = 12,
        ["tiny"] = double.Epsilon,
        ["infinity"] = float.PositiveInfinity,
        ["nan"] = double.NaN
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("toNumber('  -12.50  ')", "-12.50")]
    [InlineData("'1.25e2' | toNumber", "125")]
    [InlineData("count | toNumber()", "12")]
    [InlineData("toNumber(true)", "1")]
    [InlineData("false | toNumber", "0")]
    [InlineData("toNumber('2.5') * 2", "5")]
    public void ConvertsToDecimal(string expression, string expected)
    {
        decimal result = Assert.IsType<decimal>(_evaluator.Evaluate(expression, _context, Cancellation));

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result);
    }

    [Theory]
    [InlineData("toString(count)", "12")]
    [InlineData("12.5 | toString", "12.5")]
    [InlineData("toString(true)", "True")]
    [InlineData("'original' | toString()", "original")]
    [InlineData("null | toString", "")]
    public void ConvertsToString(string expression, string expected)
    {
        Assert.Equal(expected, Assert.IsType<string>(_evaluator.Evaluate(expression, _context, Cancellation)));
    }

    [Theory]
    [InlineData("toBoolean(true)", true)]
    [InlineData("' TRUE ' | toBoolean", true)]
    [InlineData("toBoolean('FaLsE')", false)]
    [InlineData("0 | toBoolean()", false)]
    [InlineData("toBoolean(-1)", true)]
    [InlineData("tiny | toBoolean", true)]
    [InlineData("toBoolean('true') && !toBoolean(0)", true)]
    public void ConvertsToBoolean(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<bool>(_evaluator.Evaluate(expression, _context, Cancellation)));
    }

    [Fact]
    public void UsesInvariantCultureInTemplates()
    {
        var templates = new TemplateEngine(_evaluator);
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            const string template = "{% if 'TRUE' | toBoolean %}{{ '12.5' | toNumber | toString }}{% endif %}";

            Assert.Equal("12.5", templates.Evaluate(template, _context, Cancellation));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("toNumber('no')")]
    [InlineData("toNumber('1,5')")]
    [InlineData("'' | toNumber")]
    [InlineData("toBoolean('yes')")]
    [InlineData("'1' | toBoolean")]
    public void RejectsUnparseableText(string expression)
    {
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("toNumber('1e29')")]
    [InlineData("infinity | toNumber")]
    public void RejectsNumbersOutsideTheDecimalRange(string expression)
    {
        Assert.Throws<OverflowException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("null | toNumber")]
    [InlineData("toNumber([])")]
    [InlineData("toBoolean(null)")]
    [InlineData("toBoolean([])")]
    [InlineData("infinity | toBoolean")]
    [InlineData("toBoolean(nan)")]
    [InlineData("toNumber('12', 1)")]
    [InlineData("count | toString('D')")]
    [InlineData("toBoolean(true, false)")]
    public void RejectsUnsupportedInputsAndExtraArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("toNumber('123')")]
    [InlineData("'true' | toBoolean")]
    public void AccountsForParsingTextInTheEvaluationBudget(string expression)
    {
        var limited = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 4 });

        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => limited.Evaluate(expression, _context, Cancellation));

        Assert.Equal(nameof(EvaluationLimits.MaxEvaluationSteps), error.LimitName);
    }
}
