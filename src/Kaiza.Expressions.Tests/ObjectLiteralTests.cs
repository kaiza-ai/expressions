using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ObjectLiteralTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static readonly IReadOnlyDictionary<string, Value> Context = new Dictionary<string, Value>
    {
        ["name"] = Value.From("Sam"),
        ["quantity"] = Value.From(4)
    };
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void ConstructsAnObjectFromExpressionsAndNestedLiterals()
    {
        const string expression = """{name: name | upper, "order items": [{quantity: quantity + 1}], note: null}""";
        Value expected = Value.From(new Dictionary<string, object?>
        {
            ["name"] = "SAM",
            ["order items"] = new[] { new Dictionary<string, int> { ["quantity"] = 5 } },
            ["note"] = null
        });
        ParsedExpression parsed = _evaluator.ParseExpression(expression, Cancellation);

        Assert.Equal(expected, _evaluator.Evaluate(expression, Context, Cancellation));
        Assert.Equal(expected, _evaluator.EvaluateParsedExpression(parsed, Context, Cancellation));
    }

    [Fact]
    public void EvaluatesPropertyValuesInSourceOrder()
    {
        var observed = new List<Value>();
        _evaluator.RegisterFunction("observe", (input, _) =>
        {
            observed.Add(input);
            return input;
        });

        _evaluator.Evaluate("{z: observe(1), a: observe(2), b: observe(3)}", Context, Cancellation);

        Assert.Equal(new Value[] { Value.From(1), Value.From(2), Value.From(3) }, observed);
    }

    [Theory]
    [InlineData("{} | count", 0)]
    [InlineData("{Name: 1, name: 2}.name", 2)]
    [InlineData("{true: 3}.true", 3)]
    [InlineData("{'': 4}['']", 4)]
    [InlineData("{item: {price: 5}}.item.price", 5)]
    [InlineData("get({'x-y': [6]}, 'x-y')[0]", 6)]
    [InlineData("{'a\\'b': 7}[\"a'b\"]", 7)]
    [InlineData("{price: 4}.price * 2", 8)]
    public void SupportsAccessAndCollectionFunctions(string expression, int expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Theory]
    [InlineData("{{{}}}", "{}")]
    [InlineData("{{{outer: {inner: 1}}}}", "{\"outer\":{\"inner\":1}}")]
    [InlineData("A {{~ {'}}': '{'}['}}'] ~}} B", "A{B")]
    [InlineData("{% if {ready: true}.ready %}yes{% endif %}", "yes")]
    [InlineData("{% for entry in {name: name} %}{{ entry.Key }}={{ entry.Value }}{% endfor %}", "name=Sam")]
    public void SupportsObjectsInInlineAndParsedTemplates(string template, string expected)
    {
        var templates = new TemplateEngine(_evaluator);

        Assert.Empty(templates.Validate(template, Cancellation));
        Assert.Equal(expected, templates.Evaluate(template, Context, Cancellation));
        Assert.Equal(expected, templates.Evaluate(templates.Parse(template, Cancellation), Context, Cancellation));
    }

    [Theory]
    [InlineData("{1: 2}", 1, 1)]
    [InlineData("{name 1}", 6, 1)]
    [InlineData("{name:}", 6, 1)]
    [InlineData("{name: 1 other: 2}", 9, 5)]
    [InlineData("{name: 1,}", 9, 1)]
    [InlineData("{name: 1", 8, 0)]
    [InlineData("{a: 1, 'a': 2}", 7, 3)]
    [InlineData("{\"a'b\": 1, 'a\\'b': 2}", 11, 6)]
    public void ReportsMalformedObjectLiteralSpans(string expression, int start, int length)
    {
        ValidationDiagnostic diagnostic = Assert.Single(_evaluator.ValidateExpression(expression, Cancellation));

        Assert.Equal(new SourceSpan(start, length), diagnostic.Span);
        Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, Context, Cancellation));
    }

    [Fact]
    public void MapsDuplicateKeyDiagnosticsToTheTemplateSource()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "Hello\n{{~ {a: 1, 'a': 2} ~}}";

        ValidationDiagnostic diagnostic = Assert.Single(templates.Validate(template, Cancellation));

        Assert.Equal(new SourceSpan(template.IndexOf("'a'", StringComparison.Ordinal), 3), diagnostic.Span);
        Assert.Contains("Duplicate object key", diagnostic.Message);
    }

    [Fact]
    public void ChargesForEachKeyAndValue()
    {
        const string expression = "{abc: 1}";
        var exact = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 5 });
        var below = new ExpressionEvaluator(new EvaluationLimits { MaxEvaluationSteps = 4 });

        Assert.Equal(Value.From(1), Assert.IsType<Value.ObjectValue>(exact.Evaluate(expression, Context, Cancellation)).Data["abc"]);
        var error = Assert.Throws<EvaluationLimitExceededException>(() => below.Evaluate(expression, Context, Cancellation));
        Assert.Equal(nameof(EvaluationLimits.MaxEvaluationSteps), error.LimitName);
    }
}
