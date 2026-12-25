using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class TemplateCommentTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static readonly IReadOnlyDictionary<string, object?> EmptyContext = new Dictionary<string, object?>();

    [Theory]
    [InlineData("A {# note #} B", "A  B")]
    [InlineData("A{##}B", "AB")]
    [InlineData("A{# note\r\n' {{ missing + }} {% endif %} #}B", "AB")]
    [InlineData("A{# note {# inner opener #}B", "AB")]
    [InlineData("A\r\n {#- note -#}\t B", "A\r\n \t B")]
    [InlineData("{{ 'a {# b #}' }}", "a {# b #}")]
    [InlineData("A {{-1}} B", "A -1 B")]
    public void HandlesCommentsAndLiteralWhitespace(string template, string expected)
    {
        Assert.Empty(_evaluator.ValidateTemplate(template, Cancellation));
        Assert.Equal(expected, _evaluator.EvaluateTemplate(template, EmptyContext, Cancellation));
    }

    [Theory]
    [InlineData("{% if true %} {# comment #} {% endif %}", "  ")]
    [InlineData("{% for n in [1, 2] %}{{n}}{# comment #} {% endfor %}", "1 2 ")]
    public void HandlesCommentsInsideBlocks(string template, string expected)
    {
        Assert.Empty(_evaluator.ValidateTemplate(template, Cancellation));
        Assert.Equal(expected, _evaluator.EvaluateTemplate(template, EmptyContext, Cancellation));
    }

    [Theory]
    [InlineData("{{ 'X' -}}")]
    [InlineData("{%- if true %}{% endif %}")]
    [InlineData("{% if true %}{% endif -%}")]
    public void TreatsHyphensAsSyntaxRatherThanTrimMarkers(string template)
    {
        Assert.Single(_evaluator.ValidateTemplate(template, Cancellation));
        Assert.Throws<FormatException>(() => _evaluator.EvaluateTemplate(template, EmptyContext, Cancellation));
    }

    [Fact]
    public void ReportsUnclosedCommentsEvenInInactiveBranches()
    {
        const string template = "{% if false %}\n  {# unclosed {% endif %}";
        int opening = template.IndexOf("{#", StringComparison.Ordinal);

        ValidationDiagnostic error = Assert.Single(_evaluator.ValidateTemplate(template, Cancellation));
        Assert.Equal(new SourceSpan(opening, 2), error.Span);
        Assert.Equal((2, 3), (error.Line, error.Column));
        Assert.Contains("Unclosed template comment", error.Message);
        Assert.Throws<FormatException>(() => _evaluator.EvaluateTemplate(template, EmptyContext, Cancellation));
    }

    [Fact]
    public void PreservesSourceLocationsAfterComments()
    {
        const string template = "{# ignored #}\r\n  {{ 1 + @ }}\n{% endif %}  \n";

        Assert.Collection(_evaluator.ValidateTemplate(template, Cancellation),
            diagnostic =>
            {
                Assert.Equal(new SourceSpan(template.IndexOf('@'), 1), diagnostic.Span);
                Assert.Equal((2, 10), (diagnostic.Line, diagnostic.Column));
            },
            diagnostic =>
            {
                const string tag = "{% endif %}";
                Assert.Equal(new SourceSpan(template.IndexOf(tag, StringComparison.Ordinal), tag.Length), diagnostic.Span);
                Assert.Equal((3, 1), (diagnostic.Line, diagnostic.Column));
            });
    }
}
