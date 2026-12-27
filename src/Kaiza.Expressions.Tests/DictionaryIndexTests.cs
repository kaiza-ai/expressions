using System.Collections.ObjectModel;
using System.Dynamic;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DictionaryIndexTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, Value> _context = new Dictionary<string, Value>
    {
        ["headers"] = Value.From(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["content-type"] = "application/json",
            ["response.code"] = 200,
            ["display name"] = "Response",
            [""] = "empty key",
            ["optional"] = null,
            ["items"] = new[] { new Dictionary<string, object?> { ["Name"] = "first" } }
        }),
        ["key"] = Value.From("content-type"),
        ["typed"] = Value.From(new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string> { ["Accept-Type"] = "text/plain" })),
        ["record"] = Value.From("property")
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("headers['content-type']", "application/json")]
    [InlineData("headers[key]", "application/json")]
    [InlineData("headers[' content-type ' | trim]", "application/json")]
    [InlineData("headers['display name']", "Response")]
    [InlineData("headers['']", "empty key")]
    [InlineData("headers['items'][0].Name", "first")]
    [InlineData("typed['Accept-Type']", "text/plain")]
    public void ResolvesLiteralAndComputedStringKeys(string expression, string expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Fact]
    public void IndexesDictionariesThatImplementOnlyTheGenericDictionaryInterface()
    {
        IDictionary<string, object?> headers = new ExpandoObject();
        headers["content-type"] = "application/json";
        var context = new Dictionary<string, Value> { ["headers"] = Value.From(headers) };

        Assert.Equal(Value.From("application/json"), _evaluator.Evaluate("headers['content-type']", context, Cancellation));
    }

    [Fact]
    public void PreservesDictionaryValuesAndSupportsTemplateExpressions()
    {
        var templates = new TemplateEngine(_evaluator);
        Assert.Equal(200, Assert.IsType<Value.IntegerValue>(_evaluator.Evaluate("headers['response.code']", _context, Cancellation)).Data);
        Assert.Same(Value.Null, _evaluator.Evaluate("headers['optional']", _context, Cancellation));
        Assert.Equal("application/json / fallback", templates.Evaluate(
            "{{ headers[key] }} / {{ headers['optional'] ?? 'fallback' }}", _context, Cancellation));
    }

    [Theory]
    [InlineData("get(headers, key)", "application/json")]
    [InlineData("headers | get(key)", "application/json")]
    [InlineData("headers | get('')", "empty key")]
    [InlineData("get(headers, 'missing') ?? 'fallback'", "fallback")]
    [InlineData("headers | get('missing') ?? 'fallback'", "fallback")]
    public void GetsOptionalDictionaryValues(string expression, string expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("get(headers, 'optional')")]
    [InlineData("headers | get('optional')")]
    [InlineData("get(headers, 'missing')")]
    [InlineData("headers | get('CONTENT-TYPE')")]
    public void ReturnsNullForMissingAndExplicitNullValues(string expression)
    {
        Assert.Same(Value.Null, _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("hasKey(headers, 'optional')", true)]
    [InlineData("headers | hasKey('optional')", true)]
    [InlineData("hasKey(headers, 'CONTENT-TYPE')", false)]
    [InlineData("headers | hasKey('missing')", false)]
    [InlineData("headers | hasKey(key)", true)]
    public void DistinguishesPresentKeysFromMissingKeys(string expression, bool expected)
    {
        Assert.Equal(Value.From(expected), _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("get(headers)")]
    [InlineData("headers | hasKey")]
    [InlineData("headers | get('missing', 'fallback')")]
    [InlineData("hasKey(headers, 'missing', 'other')")]
    [InlineData("get(headers, 0)")]
    [InlineData("headers | hasKey(null)")]
    [InlineData("get(null, 'optional')")]
    [InlineData("[] | hasKey('optional')")]
    public void RejectsInvalidOptionalLookupArguments(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Fact]
    public void UsesOptionalLookupsInTemplates()
    {
        var templates = new TemplateEngine(_evaluator);
        const string template = "{% if headers | hasKey('optional') %}Present: {{ get(headers, 'optional') ?? 'unset' }}{% endif %}";

        Assert.Equal("Present: unset", templates.Evaluate(template, _context, Cancellation));
    }

    [Theory]
    [InlineData("headers['missing']")]
    [InlineData("headers['CONTENT-TYPE']")]
    [InlineData("headers['Count']")]
    [InlineData("typed['accept-type']")]
    public void ReportsMissingDictionaryKeys(string expression)
    {
        Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Theory]
    [InlineData("headers[0]")]
    [InlineData("headers[null]")]
    [InlineData("headers[true]")]
    [InlineData("record['Name']")]
    public void RejectsInvalidDictionaryIndexOperands(string expression)
    {
        Assert.Throws<InvalidOperationException>(() => _evaluator.Evaluate(expression, _context, Cancellation));
    }
}
