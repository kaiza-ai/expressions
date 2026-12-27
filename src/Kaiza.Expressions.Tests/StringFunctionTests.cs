using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class StringFunctionTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["status"] = Value.From(" \tAPPROVED  "),
        ["name"] = Value.From("old-Old-old"),
        ["replacement"] = Value.From(" New ")
    };

    [Theory]
    [InlineData("status | trim", "APPROVED")]
    [InlineData("status | trim() | lower", "approved")]
    [InlineData("'mixed Case' | upper()", "MIXED CASE")]
    [InlineData("' a b ' | trim", "a b")]
    [InlineData("name | replace('old', 'new')", "new-Old-new")]
    [InlineData("name | replace('old', '')", "-Old-")]
    [InlineData("name | replace('missing', 'new')", "old-Old-old")]
    [InlineData("name | replace('old', replacement | trim | lower)", "new-Old-new")]
    public void TransformsStringsInPipelines(string expression, string expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.StringValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Theory]
    [InlineData("name | contains('Old')", true)]
    [InlineData("name | contains('OLD')", false)]
    [InlineData("name | contains('')", true)]
    [InlineData("status | trim | lower | contains('approved') && name | contains('Old')", true)]
    public void ChecksForAnOrdinalSubstring(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<Value.BooleanValue>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)).Data);
    }

    [Fact]
    public void UsesInvariantCasing()
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal(Value.From("I"), _evaluator.Evaluate("'i' | upper", _context, TestContext.Current.CancellationToken));
            Assert.Equal(Value.From("i"), _evaluator.Evaluate("'I' | lower", _context, TestContext.Current.CancellationToken));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("null | trim")]
    [InlineData("1 | upper")]
    [InlineData("true | lower")]
    [InlineData("name | trim(' ')")]
    [InlineData("name | upper('en-US')")]
    [InlineData("name | lower('en-US')")]
    [InlineData("1 | replace('old', 'new')")]
    [InlineData("name | replace('old')")]
    [InlineData("name | replace('', 'new')")]
    [InlineData("name | replace(1, 'new')")]
    [InlineData("name | replace('old', null)")]
    [InlineData("null | contains('old')")]
    [InlineData("name | contains")]
    [InlineData("name | contains(1)")]
    [InlineData("name | contains('old', 'new')")]
    public void RejectsInvalidStringInputsAndArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
    }
}
