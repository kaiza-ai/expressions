using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class NullHandlingTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["order"] = Value.From(new Dictionary<string, object?>
        {
            ["customer"] = new Dictionary<string, object?> { ["name"] = "Sam", ["nickname"] = null },
            ["shipping"] = null
        }),
        ["emptyOrder"] = Value.From(new Dictionary<string, object?> { ["customer"] = null }),
        ["empty"] = Value.Null
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("order.customer?.name ?? 'Guest'", "Sam")]
    [InlineData("emptyOrder.customer?.name ?? 'Guest'", "Guest")]
    [InlineData("order.customer?.nickname ?? 'Guest'", "Guest")]
    [InlineData("order?.shipping?.city ?? 'unknown'", "unknown")]
    [InlineData("empty?.customer.name ?? 'Guest'", "Guest")]
    [InlineData("empty?.items[missing].name ?? 'Guest'", "Guest")]
    [InlineData("null ?? order.customer?.nickname ?? 'Guest'", "Guest")]
    [InlineData("'' ?? missing", "")]
    public void ResolvesNullSafePathsAndFallbacks(string expression, string expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Fact]
    public void ReturnsNullFromAShortCircuitedPath()
    {
        Assert.Same(Value.Null, _evaluator.Evaluate("emptyOrder.customer?.name", _context, Cancellation));
        Assert.Same(Value.Null, _evaluator.Evaluate("emptyOrder.customer?.name ?? null", _context, Cancellation));
    }

    [Theory]
    [InlineData("order.customer?.unknown ?? 'Guest'")]
    [InlineData("order?.unknown ?? 'Guest'")]
    [InlineData("unknown?.customer ?? 'Guest'")]
    public void ReportsMissingNamesOnNonNullReceivers(string expression)
    {
        Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("emptyOrder.customer.name ?? 'Guest'")]
    [InlineData("emptyOrder?.customer.name ?? 'Guest'")]
    public void KeepsOrdinaryMemberAccessStrict(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Fact]
    public void EvaluatesFallbacksOnlyForNullValues()
    {
        int calls = 0;
        _evaluator.RegisterFunction("fallback", (input, _) =>
        {
            calls++;
            return input;
        });

        Assert.Equal(Value.From(0), _evaluator.Evaluate("0 ?? fallback(8)", _context, Cancellation));
        Assert.Equal(Value.From(false), _evaluator.Evaluate("false ?? fallback(true)", _context, Cancellation));
        Assert.Equal(0, calls);
        Assert.Equal(Value.From(8), _evaluator.Evaluate("null ?? fallback(8) ?? fallback(9)", _context, Cancellation));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void BindsCoalescingAfterPipesArithmeticComparisonsAndBooleanOperators()
    {
        Assert.Equal(Value.From(7), _evaluator.Evaluate("7 ?? 'abc' | len", _context, Cancellation));
        Assert.Equal(Value.From(7), _evaluator.Evaluate("7 ?? 2 + 3", _context, Cancellation));
        Assert.Equal(Value.From(7), _evaluator.Evaluate("7 ?? 1 == 1", _context, Cancellation));
        Assert.Equal(Value.From(false), _evaluator.Evaluate("false ?? true || true", _context, Cancellation));
        Assert.Equal(Value.From(true), _evaluator.Evaluate("(false ?? true) || true", _context, Cancellation));
    }

    [Fact]
    public void SupportsNullHandlingInTemplateExpressions()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template =
            "{% if empty?.active ?? false %}Active{% else %}Hello {{ empty?.name ?? 'Guest' }}{% endif %}";

        Assert.Empty(templates.Validate(template, Cancellation));
        Assert.Equal("Hello Guest", templates.Evaluate(template, _context, Cancellation));
    }

    [Theory]
    [InlineData("order?.", 7, 0)]
    [InlineData("null ??", 7, 0)]
    [InlineData("order? .customer", 5, 1)]
    public void ReportsInvalidNullHandlingSyntax(string expression, int start, int length)
    {
        ValidationDiagnostic error = Assert.Single(_evaluator.ValidateExpression(expression, Cancellation));
        Assert.Equal(new SourceSpan(start, length), error.Span);
    }
}
