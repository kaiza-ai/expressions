using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ExpressionAccessTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["items"] = Value.From(new[] { new Dictionary<string, object?> { ["name"] = "Notebook", ["price"] = 125 } }),
        ["key"] = Value.From("name")
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("first(items).name", "Notebook")]
    [InlineData("first(items)[key] | lower", "notebook")]
    [InlineData("[items][0][0].name", "Notebook")]
    public void ReadsMembersFromExpressionResults(string expression, string expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("[1, 2][0]", 1)]
    [InlineData("(items | first).price", 125)]
    [InlineData("-[1, 2][1] + 5", 3)]
    [InlineData("first([[1, 2]])[[0][0] + 1]", 2)]
    public void EvaluatesParsedAccessWithExistingPrecedence(string expression, int expected)
    {
        ParsedExpression parsed = _evaluator.ParseExpression(expression, Cancellation);

        Assert.Equal(Value.From(expected), _evaluator.EvaluateParsedExpression(parsed, _context, Cancellation));
    }

    [Fact]
    public void EvaluatesTheReceiverOnceAndSkipsIndexesAfterNullSafeAccess()
    {
        int calls = 0;
        _evaluator.RegisterFunction("observe", (input, _) =>
        {
            calls++;
            return input;
        });

        Assert.Equal(Value.From("Notebook"), _evaluator.Evaluate("observe(items)[0].name", _context, Cancellation));
        Assert.Equal(1, calls);
        Assert.Equal(Value.From("Guest"),
            _evaluator.Evaluate("observe(null)?.items[missing].name ?? 'Guest'", _context, Cancellation));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void PreservesStrictAccessErrors()
    {
        Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate("first(items)?.missing", _context, Cancellation));
        Assert.Throws<ArgumentOutOfRangeException>(() => _evaluator.Evaluate("[1, 2][2]", _context, Cancellation));
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate("(null?.item).name", _context, Cancellation));
    }

    [Fact]
    public void ValidatesAndRendersInlineAndParsedTemplates()
    {
        var templates = new TemplateEngine(_evaluator);
        const string source = "{{ first(items).name }} {{ [1, 2][0] }} {{ (items | first).price }}";

        Assert.Empty(templates.Validate(source, Cancellation));
        Assert.Equal("Notebook 1 125", templates.Evaluate(source, _context, Cancellation));
        Assert.Equal("Notebook 1 125", templates.Evaluate(templates.Parse(source, Cancellation), _context, Cancellation));
    }

    [Fact]
    public void ChargesForTheReceiverAndEachEvaluatedAccessSegment()
    {
        var exact = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 3 });
        var below = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 2 });
        const string expression = "(items)[0].name";

        Assert.Equal(Value.From("Notebook"), exact.Evaluate("first(items).name", _context, Cancellation));
        Assert.Throws<EvaluationLimitExceededException>(() => below.Evaluate("first(items).name", _context, Cancellation));
        Assert.Throws<EvaluationLimitExceededException>(() => exact.Evaluate(expression, _context, Cancellation));
        Assert.Equal(Value.From("Notebook"),
            new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 4 }).Evaluate(expression, _context, Cancellation));
    }
}
