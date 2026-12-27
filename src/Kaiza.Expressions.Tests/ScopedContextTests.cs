using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ScopedContextTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void ResolvesLocalAndInheritedValuesAcrossManyScopes()
    {
        var root = new Context();
        root.Set("rootValue", 1);
        IContext child = root.CreateScope();
        child.Set("childValue", 2);
        IContext descendant = child;
        for (int depth = 0; depth < 1_024; depth++)
            descendant = descendant.CreateScope();
        descendant.Set("localValue", 3);

        Assert.True(root.TryResolve("rootValue", out object? rootValue));
        Assert.Equal(1, rootValue);
        Assert.False(descendant.TryResolve("missing", out _));
        Assert.Equal(6m, _evaluator.Evaluate("rootValue + childValue + localValue", descendant, Cancellation));
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate("missing", descendant, Cancellation));
        Assert.Equal("Unknown variable 'missing'.", error.Message);
    }

    [Fact]
    public void NullAndNonNullBindingsShadowUntilRemovedLocally()
    {
        var root = new Context();
        root.Set("value", "root");
        IContext child = root.CreateScope();
        IContext descendant = child.CreateScope();

        Assert.False(child.Remove("value"));
        child.Set("value", "child");
        Assert.Equal("child", _evaluator.Evaluate("value", descendant, Cancellation));
        child.Set("value", null);
        Assert.True(descendant.TryResolve("value", out object? value));
        Assert.Null(value);
        Assert.Equal("fallback", _evaluator.Evaluate("value ?? 'fallback'", descendant, Cancellation));
        Assert.Equal("root", _evaluator.Evaluate("value", root, Cancellation));

        Assert.True(child.Remove("value"));
        Assert.Equal("root", _evaluator.Evaluate("value", descendant, Cancellation));
        root.Set("value", "updated");
        Assert.Equal("updated", _evaluator.Evaluate("value", descendant, Cancellation));
    }

    [Fact]
    public void ParentAndSiblingScopesCannotSeeChildBindings()
    {
        var root = new Context();
        IContext left = root.CreateScope();
        IContext right = root.CreateScope();
        left.Set("value", "left");

        Assert.False(root.TryResolve("value", out _));
        Assert.False(right.TryResolve("value", out _));
        right.Set("value", "right");

        Assert.Equal("left", _evaluator.Evaluate("value", left, Cancellation));
        Assert.Equal("right", _evaluator.Evaluate("value", right, Cancellation));
    }

    [Fact]
    public void MissingNestedMembersDoNotFallBackToParentBindings()
    {
        var root = new Context();
        root.Set("getOrder", new { order = new { customer = new { name = "Sam" } } });
        IContext child = root.CreateScope();
        const string expression = "getOrder.order.customer.name";
        Assert.Equal("Sam", _evaluator.Evaluate(expression, child, Cancellation));

        child.Set("getOrder", new { order = new { customer = new { id = 42 } } });
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate(expression, child, Cancellation));
        Assert.Equal("Unknown member 'name'.", error.Message);
    }

    [Fact]
    public void ParsedAndInlineEvaluationUseInheritedBindings()
    {
        var root = new Context(new Dictionary<string, object?>
        {
            ["enabled"] = true,
            ["names"] = new[] { "sam", "lee" },
            ["name"] = "outside"
        });
        IContext child = root.CreateScope();
        child.Set("index", 1);
        IReadOnlyContext context = child;
        const string expression = "upper(names[index])";
        const string template = "{% if enabled %}{{ names[index] | upper }} " +
            "{% for name in names %}{{ name }} {% endfor %}{{ name }}{% endif %}";
        var templates = new TemplateEngine(_evaluator);

        ParsedExpression parsedExpression = _evaluator.ParseExpression(expression, Cancellation);
        ParsedTemplate parsedTemplate = templates.Parse(template, Cancellation);
        Assert.Equal("LEE", _evaluator.EvaluateParsedExpression(parsedExpression, context, Cancellation));
        Assert.Equal("LEE sam lee outside", templates.Evaluate(template, context, Cancellation));
        Assert.Equal("LEE sam lee outside", templates.Evaluate(parsedTemplate, context, Cancellation));
        Assert.False(child.Remove("name"));
    }

    [Fact]
    public async Task EvaluatesIndependentChildScopesConcurrentlyWithAStableParent()
    {
        var root = new Context();
        root.Set("offset", 100);
        var templates = new TemplateEngine(_evaluator);
        ParsedExpression expression = _evaluator.ParseExpression("offset + localValue", Cancellation);
        ParsedTemplate template = templates.Parse("{{ offset + localValue }}", Cancellation);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken cancellation = Cancellation;
        Task[] evaluations = Enumerable.Range(0, 32).Select(index => Task.Run(async () =>
        {
            await start.Task.WaitAsync(cancellation);
            IContext child = root.CreateScope();
            child.Set("localValue", index);
            Assert.Equal(100m + index, _evaluator.EvaluateParsedExpression(expression, child, cancellation));
            Assert.Equal((100 + index).ToString(CultureInfo.InvariantCulture),
                templates.Evaluate(template, child, cancellation));
        }, cancellation)).ToArray();

        start.SetResult();
        await Task.WhenAll(evaluations);
        Assert.False(root.TryResolve("localValue", out _));
    }

    [Fact]
    public void DictionaryOverloadsPreserveLookupSemanticsAndRootConstructionCopiesBindings()
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Name"] = "Sam" };
        var root = new Context(values);
        values["Name"] = "Lee";
        var templates = new TemplateEngine(_evaluator);

        Assert.Equal("Lee", _evaluator.Evaluate("name", values, Cancellation));
        ParsedExpression parsedExpression = _evaluator.ParseExpression("name", Cancellation);
        ParsedTemplate parsedTemplate = templates.Parse("{{ name }}", Cancellation);
        Assert.Equal("Lee", _evaluator.EvaluateParsedExpression(parsedExpression, values, Cancellation));
        Assert.Equal("Lee", templates.Evaluate("{{ name }}", values, Cancellation));
        Assert.Equal("Lee", templates.Evaluate(parsedTemplate, values, Cancellation));
        Assert.Equal("Sam", _evaluator.Evaluate("Name", root, Cancellation));
        Assert.False(root.TryResolve("name", out _));
    }
}
