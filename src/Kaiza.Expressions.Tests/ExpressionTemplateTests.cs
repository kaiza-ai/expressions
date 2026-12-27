using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ExpressionTemplateTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly TemplateEngine _templates;
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["name"] = Value.From("Sam"),
        ["val"] = Value.From(4),
        ["optional"] = Value.Null,
        ["placeholderText"] = Value.From("{{ name }}")
    };

    public ExpressionTemplateTests()
    {
        _templates = new TemplateEngine(_evaluator);
    }

    [Fact]
    public void EvaluatesPlaceholdersAndPreservesMultilineText()
    {
        const string template = "Hello {{ name }}\r\n\r\nYou are number {{ val + 1 }} in the queue ";

        Assert.Equal("Hello Sam\r\n\r\nYou are number 5 in the queue ",
            _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("plain {text} and }}", "plain {text} and }}")]
    [InlineData("{{name}}{{val}}", "Sam4")]
    [InlineData("{{\n val + 1\n}}", "5")]
    [InlineData("{{ optional }}{{ null }}end", "end")]
    [InlineData("{{ val >= 4 }}", "True")]
    [InlineData("{{ placeholderText }}", "{{ name }}")]
    [InlineData("{{ sum([1, 2]) }} {{ name | upper }}", "3 SAM")]
    public void RendersTextAndExpressionResults(string template, string expected)
    {
        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{{ 'a }} b' }}", "a }} b")]
    [InlineData("""{{ "a {{ b }}" }}""", "a {{ b }}")]
    [InlineData("""{{ 'it\'s }}' }}""", "it's }}")]
    [InlineData("""{{ "ends with \\" }}""", "ends with \\")]
    public void IgnoresPlaceholderDelimitersInsideQuotedStrings(string template, string expected)
    {
        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void UsesFunctionsRegisteredOnTheSameEvaluator()
    {
        _evaluator.RegisterFunction("greet", (input, arguments) =>
            Value.From($"{((Value.StringValue)arguments[0]).Data} {((Value.StringValue)input).Data}"));

        Assert.Equal("Welcome Sam!", _templates.Evaluate("{{ greet(name, 'Welcome') }}!", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void FormatsResultsUsingInvariantCulture()
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal("4.5", _templates.Evaluate("{{ val + .5 }}", _context, TestContext.Current.CancellationToken));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("before {{ name")]
    [InlineData("{{ }}")]
    [InlineData("{{ val + }}")]
    public void RejectsMalformedPlaceholders(string template)
    {
        Assert.Throws<FormatException>(() => _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ReportsUnknownVariables()
    {
        Assert.Throws<KeyNotFoundException>(() => _templates.Evaluate("{{ missing }}", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{% if val >= 4 %}Hello {{ name }}{% else %}Wait{% endif %}", "Hello Sam")]
    [InlineData("{% if val < 4 %}Hello {{ name }}{% else %}Wait{% endif %}", "Wait")]
    [InlineData("A{% if true %}B{% endif %}C", "ABC")]
    [InlineData("A{% if false %}B{% endif %}C", "AC")]
    [InlineData("{% if false %}{% else %}{% endif %}", "")]
    [InlineData("{% if name | upper == 'SAM' %}yes{% endif %}", "yes")]
    [InlineData("{% if '%}' == \"%}\" %}yes{% endif %}", "yes")]
    [InlineData("{% if true %}\r\nHi {{ name }}\r\n{% endif %}", "\r\nHi Sam\r\n")]
    [InlineData("{% if true %}{% if false %}A{% else %}B{% endif %}C{% else %}D{% endif %}", "BC")]
    [InlineData("{% if false %}A{% else %}{% if true %}B{% endif %}C{% endif %}", "BC")]
    [InlineData("{% if false %}A{% endif %}{% if true %}B{% endif %}", "B")]
    public void RendersTheSelectedConditionalBranch(string template, string expected)
    {
        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{% if val >= 4 %}first{% elif missing %}second{% endif %}", "first")]
    [InlineData("{% if val < 4 %}first{% elif val == 4 %}Hello {{ name }}{% else %}fallback{% endif %}", "Hello Sam")]
    [InlineData("{% if false %}first{% elif false %}second{% elif true %}third{% endif %}", "third")]
    [InlineData("{% if false %}first{% elif false %}second{% else %}fallback{% endif %}", "fallback")]
    [InlineData("A{% if false %}first{% elif false %}second{% endif %}B", "AB")]
    [InlineData("{% if false %}A{% elif '%}' == \"%}\" %}{% if false %}B{% elif true %}C{% endif %}{% endif %}", "C")]
    [InlineData("{% for n in [1, 2, 3] %}{% if n == 1 %}A{% elif n == 2 %}B{% else %}C{% endif %}{% endfor %}", "ABC")]
    public void RendersTheFirstMatchingElifBranchOrFallback(string template, string expected)
    {
        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EvaluatesElifConditionsInOrderAndStopsAfterTheFirstMatch()
    {
        var checkedValues = new List<long>();
        _evaluator.RegisterFunction("check", (input, _) =>
        {
            long value = Assert.IsType<Value.IntegerValue>(input).Data;
            checkedValues.Add(value);
            return Value.From(value >= 2);
        });
        const string template =
            "{% if check(1) %}{{ missing }}{% elif check(2) %}matched" +
            "{% elif check(3) %}{{ missing }}{% else %}{{ missing }}{% endif %}";

        Assert.Equal("matched", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
        Assert.Equal(new[] { 1L, 2L }, checkedValues);
    }

    [Fact]
    public void EvaluatesConditionsOnceAndSkipsExpressionsInInactiveBranches()
    {
        int calls = 0;
        _evaluator.RegisterFunction("check", (input, _) =>
        {
            calls++;
            return Assert.IsType<Value.BooleanValue>(input);
        });
        const string template =
            "{% if check(false) %}{{ missing }}{% if check(true) %}A{% else %}B{% endif %}" +
            "{% else %}{{ name }}{% endif %}";

        Assert.Equal("Sam", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
        Assert.Equal(1, calls);
        Assert.Equal("Sam", _templates.Evaluate("{% if true %}{{ name }}{% else %}{{ missing }}{% endif %}", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{% if val %}yes{% endif %}")]
    [InlineData("{% if null %}yes{% endif %}")]
    [InlineData("{% if false %}{% elif val %}yes{% endif %}")]
    [InlineData("{% if false %}{% elif null %}yes{% endif %}")]
    public void RejectsNonBooleanConditions(string template)
    {
        Assert.Throws<InvalidOperationException>(() => _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{% else %}")]
    [InlineData("{% endif %}")]
    [InlineData("{% if %}{% endif %}")]
    [InlineData("{% if val + %}{% endif %}")]
    [InlineData("{% if true")]
    [InlineData("{% if true %}missing endif")]
    [InlineData("{% if true %}{% else %}{% else %}{% endif %}")]
    [InlineData("{% if false %}{% else false %}{% endif %}")]
    [InlineData("{% if true %}{% endif true %}")]
    [InlineData("{% if false %}{% unknown %}{% endif %}")]
    [InlineData("{% elif true %}")]
    [InlineData("{% if false %}{% elif %}{% endif %}")]
    [InlineData("{% if false %}{% elif val + %}{% endif %}")]
    [InlineData("{% if false %}{% elif true %}")]
    [InlineData("{% if false %}{% else %}{% elif true %}{% endif %}")]
    [InlineData("{% for item in [] %}{% elif true %}{% endfor %}")]
    public void RejectsMalformedConditionalBlocks(string template)
    {
        Assert.Throws<FormatException>(() => _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }
}
