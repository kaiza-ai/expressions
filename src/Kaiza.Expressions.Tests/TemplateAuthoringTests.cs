using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class TemplateAuthoringTests
{
    private readonly TemplateEngine _templates = new(new ExpressionEvaluator());
    private static readonly IReadOnlyDictionary<string, Value> EmptyContext = new Dictionary<string, Value>();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("A{% raw %} {{ missing + }} {% if nonsense %} {# unclosed {% endraw %}B",
        "A {{ missing + }} {% if nonsense %} {# unclosed B")]
    [InlineData("{% raw %}{% endraw %}", "")]
    [InlineData("{% raw %}{% endraw extra %}{% raw %}{%endraw%}{{2}}", "{% endraw extra %}{% raw %}2")]
    [InlineData("{% raw %}{% 'unclosed {{ {% endraw %}{{3}}", "{% 'unclosed {{ 3")]
    [InlineData("{% for n in [1, 2] %}{% raw %}{{ n }}{% endraw %}={{ n }};{% endfor %}", "{{ n }}=1;{{ n }}=2;")]
    [InlineData("{% if false %}{% raw %}{% endif %}{{ @ }}{% endraw %}{% else %}ok{% endif %}", "ok")]
    public void RendersRawContentLiterally(string source, string expected)
    {
        AssertRenders(source, expected);
    }

    [Theory]
    [InlineData("A \r\n\t{{~ 'X' }} B", "AX B")]
    [InlineData("A {{ 'X' ~}}\r\n\t B", "A XB")]
    [InlineData("A \r\n {#~ note ~#}\t B", "AB")]
    [InlineData("A \n {%~ if false ~%} skip {%~ elif true ~%} yes {%~ else ~%} no {%~ endif ~%}\r\n B", "AyesB")]
    [InlineData("{% for n in [1, 2] ~%}\n  {{ n }}  \r\n{%~ else ~%} empty {%~ endfor %}", "12")]
    [InlineData("{% for n in [] ~%} {{n}} {%~ else ~%} empty {%~ endfor %}", "empty")]
    [InlineData("A \n {%~ raw ~%}\r\n {{~ n ~}} \n {%~ endraw ~%}\t B", "A{{~ n ~}}B")]
    [InlineData("{{ ' A ' }} \r\n{{~ ' B ' ~}}  {{ ' C ' }}", " A  B  C ")]
    [InlineData("A {# comment #} \n{{~ 'B' }}", "A B")]
    [InlineData("A {{-1}}/{{ - 2 }}/{{~ -3 ~}} B", "A -1/-2/-3B")]
    [InlineData("{{ '~}}' }}", "~}}")]
    public void TrimsAdjacentSourceWhitespace(string source, string expected)
    {
        AssertRenders(source, expected);
    }

    [Theory]
    [InlineData("{% if false %}\n  {%~ raw ~%}\n  {{ @ }}{% endif %}", "{%~ raw ~%}", "Missing endraw")]
    [InlineData("{%~ endraw ~%}\n  text", "{%~ endraw ~%}", "Unexpected endraw")]
    [InlineData("{% raw extra %}", "{% raw extra %}", "Invalid template directive")]
    [InlineData("{%~ if true ~%}\r\n  {{~ 1 + @ ~}}{%~ endif ~%}", "@", "Unexpected character")]
    [InlineData("{%~ for n in [@] ~%}{{ n }}{%~ endfor ~%}", "@", "Unexpected character")]
    public void ReportsSyntaxErrorsAtTheirOriginalSourcePositions(string source, string offendingText, string message)
    {
        ValidationDiagnostic error = Assert.Single(_templates.Validate(source, Cancellation));

        Assert.Equal(new SourceSpan(source.IndexOf(offendingText, StringComparison.Ordinal), offendingText.Length), error.Span);
        Assert.Contains(message, error.Message);
        Assert.Throws<FormatException>(() => _templates.Parse(source, Cancellation));
        Assert.Throws<FormatException>(() => _templates.Evaluate(source, EmptyContext, Cancellation));
    }

    [Fact]
    public void CountsTrimmedRawTextTowardTheOutputLimit()
    {
        var templates = new TemplateEngine(new ExpressionEvaluator(new EvaluationLimits { MaxTemplateOutputLength = 3 }));

        Assert.Equal("abc", templates.Evaluate("{% raw ~%} abc {%~ endraw %}", EmptyContext, Cancellation));
        var error = Assert.Throws<EvaluationLimitExceededException>(
            () => templates.Evaluate("{% raw %}abcd{% endraw %}", EmptyContext, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxTemplateOutputLength), error.LimitName);
    }

    private void AssertRenders(string source, string expected)
    {
        Assert.Empty(_templates.Validate(source, Cancellation));
        Assert.Equal(expected, _templates.Evaluate(source, EmptyContext, Cancellation));
        ParsedTemplate parsed = _templates.Parse(source, Cancellation);
        Assert.Equal(expected, _templates.Evaluate(parsed, EmptyContext, Cancellation));
    }
}
