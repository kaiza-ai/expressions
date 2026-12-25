using System.Collections.ObjectModel;
using System.Dynamic;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class DictionaryIndexTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["headers"] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["content-type"] = "application/json",
            ["response.code"] = 200,
            ["display name"] = "Response",
            [""] = "empty key",
            ["optional"] = null,
            ["items"] = new[] { new { Name = "first" } }
        },
        ["key"] = "CONTENT-TYPE",
        ["typed"] = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string> { ["Accept-Type"] = "text/plain" }),
        ["record"] = new { Name = "property" }
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("headers['content-type']", "application/json")]
    [InlineData("headers[key]", "application/json")]
    [InlineData("headers[' CONTENT-TYPE ' | trim]", "application/json")]
    [InlineData("headers['display name']", "Response")]
    [InlineData("headers['']", "empty key")]
    [InlineData("headers['items'][0].Name", "first")]
    [InlineData("typed['Accept-Type']", "text/plain")]
    public void ResolvesStringKeysThroughTheDictionaryComparer(string expression, string expected)
    {
        Assert.Equal(expected, _evaluator.Evaluate(expression, _context, Cancellation));
    }

    [Fact]
    public void IndexesDictionariesThatImplementOnlyTheGenericDictionaryInterface()
    {
        IDictionary<string, object?> headers = new ExpandoObject();
        headers["content-type"] = "application/json";
        var context = new Dictionary<string, object?> { ["headers"] = headers };

        Assert.Equal("application/json", _evaluator.Evaluate("headers['content-type']", context, Cancellation));
    }

    [Fact]
    public void PreservesDictionaryValuesAndSupportsTemplateExpressions()
    {
        var templates = new TemplateEngine(_evaluator);
        Assert.Equal(200, Assert.IsType<int>(_evaluator.Evaluate("headers['response.code']", _context, Cancellation)));
        Assert.Null(_evaluator.Evaluate("headers['optional']", _context, Cancellation));
        Assert.Equal("application/json / fallback", templates.Evaluate(
            "{{ headers[key] }} / {{ headers['optional'] ?? 'fallback' }}", _context, Cancellation));
    }

    [Theory]
    [InlineData("headers['missing']")]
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
