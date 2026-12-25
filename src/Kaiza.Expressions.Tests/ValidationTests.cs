using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ValidationTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly TemplateEngine _templates;
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    public ValidationTests()
    {
        _templates = new TemplateEngine(_evaluator);
    }

    [Theory]
    [InlineData("1 +\n )", 5, 1, 2, 2)]
    [InlineData("1 +\r\n\t@", 6, 1, 2, 2)]
    [InlineData("name\r  extra", 7, 5, 2, 3)]
    [InlineData("1 +", 3, 0, 1, 4)]
    [InlineData("", 0, 0, 1, 1)]
    [InlineData(" 'a\\q'", 3, 2, 1, 4)]
    [InlineData("'unfinished", 0, 11, 1, 1)]
    public void ReturnsExpressionDiagnosticLocations(string expression, int start, int length, int line, int column)
    {
        ValidationDiagnostic diagnostic = Assert.Single(_evaluator.ValidateExpression(expression, TestCancellation));

        Assert.Equal(new SourceSpan(start, length), diagnostic.Span);
        Assert.Equal(line, diagnostic.Line);
        Assert.Equal(column, diagnostic.Column);
        Assert.False(string.IsNullOrWhiteSpace(diagnostic.Message));
    }

    [Fact]
    public void FindsErrorsInIndependentPlaceholdersIncludingSkippedBranches()
    {
        const string template = "Hello\r\n  {{ 1 + @ }}\r\n{% if false %}{{ 2 + ) }}{% endif %}";

        Assert.Collection(_templates.Validate(template, TestCancellation),
            diagnostic =>
            {
                Assert.Equal(new SourceSpan(template.IndexOf('@'), 1), diagnostic.Span);
                Assert.Equal((2, 10), (diagnostic.Line, diagnostic.Column));
            },
            diagnostic =>
            {
                Assert.Equal(new SourceSpan(template.IndexOf(')'), 1), diagnostic.Span);
                Assert.Equal((3, 22), (diagnostic.Line, diagnostic.Column));
            });
    }

    [Fact]
    public void MapsIfElifAndForDiagnosticsToTheirOriginalSource()
    {
        const string template = "{%  if\n   @   %}{% elif 1 + ) %}{% endif %}\n{% for item \t in   [#] %}{% endfor %}";

        Assert.Collection(_templates.Validate(template, TestCancellation),
            diagnostic =>
            {
                Assert.Equal(new SourceSpan(template.IndexOf('@'), 1), diagnostic.Span);
                Assert.Equal((2, 4), (diagnostic.Line, diagnostic.Column));
            },
            diagnostic =>
            {
                Assert.Equal(new SourceSpan(template.IndexOf(')'), 1), diagnostic.Span);
                Assert.Equal(2, diagnostic.Line);
            },
            diagnostic =>
            {
                Assert.Equal(new SourceSpan(template.IndexOf('#'), 1), diagnostic.Span);
                Assert.Equal(3, diagnostic.Line);
            });
    }

    [Fact]
    public void MapsMissingEmbeddedOperandsToZeroLengthSpans()
    {
        const string template = "{{ value + }}{% if value +   %}{% endif %}";
        int placeholderEnd = template.IndexOf("}}", StringComparison.Ordinal);
        int conditionEnd = template.LastIndexOf('+') + 1;

        Assert.Collection(_templates.Validate(template, TestCancellation),
            diagnostic => Assert.Equal(new SourceSpan(placeholderEnd, 0), diagnostic.Span),
            diagnostic => Assert.Equal(new SourceSpan(conditionEnd, 0), diagnostic.Span));
    }

    [Theory]
    [InlineData("Hello\n  {{ value", "{{", "Unclosed")]
    [InlineData("Hello\n  {% endif %}", "{% endif %}", "Unexpected endif")]
    [InlineData("Hello\n  {% if true %}Hello", "{% if true %}", "Missing endif")]
    [InlineData("Hello\n  {% for item of values %}{% endfor %}", "{% for item of values %}", "Expected a for variable")]
    public void ReturnsTemplateStructureDiagnosticLocations(string template, string highlighted, string message)
    {
        ValidationDiagnostic diagnostic = Assert.Single(_templates.Validate(template, TestCancellation));

        Assert.Equal(new SourceSpan(8, highlighted.Length), diagnostic.Span);
        Assert.Equal((2, 3), (diagnostic.Line, diagnostic.Column));
        Assert.Equal(highlighted, template.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
        Assert.Contains(message, diagnostic.Message);
    }

    [Fact]
    public void OrdersStructuralAndExpressionErrorsBySourcePosition()
    {
        const string template = "{% if false %}{{ @ }}";

        Assert.Collection(_templates.Validate(template, TestCancellation),
            diagnostic => Assert.Equal(new SourceSpan(0, "{% if false %}".Length), diagnostic.Span),
            diagnostic => Assert.Equal(new SourceSpan(template.IndexOf('@'), 1), diagnostic.Span));
    }

    [Fact]
    public void ValidatesSyntaxWithoutInvokingFunctionsOrResolvingNames()
    {
        _evaluator.RegisterFunction("sideEffect", (_, _) => throw new InvalidOperationException("Function was invoked."));
        const string template = "{% if sideEffect(missing) %}{{ 1 / 0 }}" +
            "{% elif unknown(missing) %}{% for item in sideEffect(missing) %}{{ item.name }}{% endfor %}" +
            "{% else %}{{ sideEffect(missing) }}{% endif %}";

        Assert.Empty(_evaluator.ValidateExpression("missing | sideEffect", TestCancellation));
        Assert.Empty(_templates.Validate(template, TestCancellation));
        Assert.Empty(_templates.Validate("", TestCancellation));
    }

    [Fact]
    public void ReturnsADiagnosticForExceedingTheInputLimit()
    {
        var evaluator = new ExpressionEvaluator(new EvaluationLimits { MaxInputLength = 3, MaxEvaluationSteps = 0 });
        var templates = new TemplateEngine(evaluator);

        Assert.Empty(evaluator.ValidateExpression("123", TestCancellation));
        Assert.Empty(templates.Validate("abc", TestCancellation));
        ValidationDiagnostic diagnostic = Assert.Single(templates.Validate("a\nbc", TestCancellation));
        Assert.Equal(new SourceSpan(3, 1), diagnostic.Span);
        Assert.Equal((2, 2), (diagnostic.Line, diagnostic.Column));
        Assert.Contains(nameof(EvaluationLimits.MaxInputLength), diagnostic.Message);
    }

    [Fact]
    public void HonorsCancellation()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestCancellation);
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => _evaluator.ValidateExpression("1", source.Token));
        Assert.Throws<OperationCanceledException>(() => _templates.Validate("{{1}}", source.Token));
    }
}
