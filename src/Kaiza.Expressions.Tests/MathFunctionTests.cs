using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class MathFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["val"] = Value.From(-12.346m),
        ["places"] = Value.From(1),
        ["count"] = Value.From(-7),
        ["rate"] = Value.From(3.4)
    };

    [Theory]
    [InlineData("val | abs", "12.346")]
    [InlineData("count | abs()", "7")]
    [InlineData("rate | abs", "3.4")]
    [InlineData("0 | abs", "0")]
    [InlineData("val | round(2)", "-12.35")]
    [InlineData("val | round(places + 1)", "-12.35")]
    [InlineData("val | round", "-12")]
    [InlineData("val | round()", "-12")]
    [InlineData("val | round(0)", "-12")]
    [InlineData("2.5 | round", "2")]
    [InlineData("3.5 | round", "4")]
    [InlineData("-3.5 | round", "-4")]
    [InlineData("1.225 | round(2)", "1.22")]
    [InlineData("0.1234567890123456789012345678 | round(28)", "0.1234567890123456789012345678")]
    [InlineData("12.346 | floor", "12")]
    [InlineData("val | floor()", "-13")]
    [InlineData("12.346 | ceil()", "13")]
    [InlineData("val | ceil", "-12")]
    [InlineData("count | floor | ceil", "-7")]
    [InlineData("val | abs | round(2) | ceil", "13")]
    public void EvaluatesMathFunctionsInPipelines(string expression, string expected)
    {
        decimal result = Assert.IsType<Value.DecimalValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data;

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result);
    }

    [Theory]
    [InlineData("formatNumber(1234.5, 'N2')", "1,234.50")]
    [InlineData("val | formatNumber('F2')", "-12.35")]
    [InlineData("42 | formatNumber('D5')", "00042")]
    [InlineData("formatNumber(255, 'X4')", "00FF")]
    [InlineData("formatNumber(9223372036854775807, 'D')", "9223372036854775807")]
    [InlineData("0.125 | formatNumber('0.0%')", "12.5%")]
    [InlineData("formatNumber(1234.5, '#,##0.00')", "1,234.50")]
    public void FormatsIntegersAndDecimalsInDirectAndPipeCalls(string expression, string expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void UsesInvariantNumberFormattingInTemplates()
    {
        var templates = new TemplateEngine(_evaluator);
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal("Total 1,234.50", templates.Evaluate("Total {{ 1234.5 | formatNumber('N2') }}",
                _context, TestContext.Current.CancellationToken));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("formatNumber(1, 'Q')")]
    [InlineData("1.0 | formatNumber('D3')")]
    public void RejectsUnsupportedNumericFormats(string expression)
    {
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("null | abs")]
    [InlineData("count | abs(1)")]
    [InlineData("'42' | round(2)")]
    [InlineData("val | round('2')")]
    [InlineData("val | round(-1)")]
    [InlineData("val | round(29)")]
    [InlineData("val | round(1.5)")]
    [InlineData("val | round(1, 2)")]
    [InlineData("true | floor")]
    [InlineData("val | floor(1)")]
    [InlineData("'text' | ceil")]
    [InlineData("val | ceil(1)")]
    [InlineData("formatNumber(12)")]
    [InlineData("12 | formatNumber('N2', 'en-US')")]
    [InlineData("formatNumber(12, '')")]
    [InlineData("12 | formatNumber(2)")]
    [InlineData("formatNumber('12', 'N2')")]
    [InlineData("null | formatNumber('N2')")]
    public void RejectsInvalidMathInputsAndArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }
}
