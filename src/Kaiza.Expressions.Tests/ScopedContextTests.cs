using System.Globalization;
using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ScopedContextTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void AssignsNestedPropertiesByCopyingOnlyTheLocalPath()
    {
        Value order = Value.From(new Dictionary<string, object?>
        {
            ["customer"] = new Dictionary<string, object?> { ["name"] = "Sam", ["address"] = null },
            ["items"] = new[] { 1, 2 }
        });
        var root = new Context(new Dictionary<string, Value> { ["order"] = order, ["marker"] = Value.True });
        IContext child = root.CreateScope();
        IContext sibling = root.CreateScope();

        child.SetProperty("order", ["customer", "name"], Value.From("Gordon"));
        child.SetProperty("order", ["customer", "vip"], Value.True);

        Assert.Equal(Value.From("Gordon"), _evaluator.Evaluate("order.customer.name", child, Cancellation));
        Assert.Same(Value.True, _evaluator.Evaluate("order.customer.vip", child, Cancellation));
        Assert.Same(order, _evaluator.Evaluate("order", sibling, Cancellation));
        Assert.Equal(Value.From("Sam"), _evaluator.Evaluate("order.customer.name", root, Cancellation));
        Assert.Same(_evaluator.Evaluate("order.items", root, Cancellation),
            _evaluator.Evaluate("order.items", child, Cancellation));

        Value updated = _evaluator.Evaluate("order", child, Cancellation);
        Assert.Throws<KeyNotFoundException>(() => child.SetProperty("order", ["missing", "name"], Value.Null));
        Assert.Throws<InvalidOperationException>(() => child.SetProperty("order", ["customer", "address", "city"], Value.Null));
        Assert.Same(updated, _evaluator.Evaluate("order", child, Cancellation));
        Assert.True(child.Remove("order"));
        Assert.Same(order, _evaluator.Evaluate("order", child, Cancellation));
        Assert.Same(Value.True, _evaluator.Evaluate("marker", child, Cancellation));
    }

    [Fact]
    public void ResolvesLocalAndInheritedValuesAcrossManyScopes()
    {
        var root = new Context();
        root.Set("rootValue", Value.From(1));
        IContext child = root.CreateScope();
        child.Set("childValue", Value.From(2));
        IContext descendant = child;
        for (int depth = 0; depth < 1_024; depth++)
            descendant = descendant.CreateScope();
        descendant.Set("localValue", Value.From(3));

        Assert.True(root.TryResolve("rootValue", out Value rootValue));
        Assert.Equal(Value.From(1), rootValue);
        Assert.False(descendant.TryResolve("missing", out _));
        Assert.Equal(Value.From(6), _evaluator.Evaluate("rootValue + childValue + localValue", descendant, Cancellation));
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate("missing", descendant, Cancellation));
        Assert.Equal("Unknown variable 'missing'.", error.Message);
    }

    [Fact]
    public void NullAndNonNullBindingsShadowUntilRemovedLocally()
    {
        var root = new Context();
        root.Set("value", Value.From("root"));
        IContext child = root.CreateScope();
        IContext descendant = child.CreateScope();

        Assert.False(child.Remove("value"));
        child.Set("value", Value.From("child"));
        Assert.Equal(Value.From("child"), _evaluator.Evaluate("value", descendant, Cancellation));
        child.Set("value", Value.Null);
        Assert.True(descendant.TryResolve("value", out Value value));
        Assert.Same(Value.Null, value);
        Assert.Equal(Value.From("fallback"), _evaluator.Evaluate("value ?? 'fallback'", descendant, Cancellation));
        Assert.Equal(Value.From("root"), _evaluator.Evaluate("value", root, Cancellation));

        Assert.True(child.Remove("value"));
        Assert.Equal(Value.From("root"), _evaluator.Evaluate("value", descendant, Cancellation));
        root.Set("value", Value.From("updated"));
        Assert.Equal(Value.From("updated"), _evaluator.Evaluate("value", descendant, Cancellation));
    }

    [Fact]
    public void ParentAndSiblingScopesCannotSeeChildBindings()
    {
        var root = new Context();
        IContext left = root.CreateScope();
        IContext right = root.CreateScope();
        left.Set("value", Value.From("left"));

        Assert.False(root.TryResolve("value", out _));
        Assert.False(right.TryResolve("value", out _));
        right.Set("value", Value.From("right"));

        Assert.Equal(Value.From("left"), _evaluator.Evaluate("value", left, Cancellation));
        Assert.Equal(Value.From("right"), _evaluator.Evaluate("value", right, Cancellation));
    }

    [Fact]
    public void MissingNestedMembersDoNotFallBackToParentBindings()
    {
        var root = new Context();
        root.Set("getOrder", Value.From(new Dictionary<string, object?> { ["order"] = new Dictionary<string, object?> { ["customer"] = new Dictionary<string, object?> { ["name"] = "Sam" } } }));
        IContext child = root.CreateScope();
        const string expression = "getOrder.order.customer.name";
        Assert.Equal(Value.From("Sam"), _evaluator.Evaluate(expression, child, Cancellation));

        child.Set("getOrder", Value.From(new Dictionary<string, object?> { ["order"] = new Dictionary<string, object?> { ["customer"] = new Dictionary<string, object?> { ["id"] = 42 } } }));
        KeyNotFoundException error = Assert.Throws<KeyNotFoundException>(() => _evaluator.Evaluate(expression, child, Cancellation));
        Assert.Equal("Unknown member 'name'.", error.Message);
    }

    [Fact]
    public void ParsedAndInlineEvaluationUseInheritedBindings()
    {
        var root = new Context(new Dictionary<string, Value>
        {
            ["enabled"] = Value.From(true),
            ["names"] = Value.From(new[] { "sam", "lee" }),
            ["name"] = Value.From("outside")
        });
        IContext child = root.CreateScope();
        child.Set("index", Value.From(1));
        IReadOnlyContext context = child;
        const string expression = "upper(names[index])";
        const string template = "{% if enabled %}{{ names[index] | upper }} " +
            "{% for name in names %}{{ name }} {% endfor %}{{ name }}{% endif %}";
        var templates = new TemplateEngine(_evaluator);

        ParsedExpression parsedExpression = _evaluator.ParseExpression(expression, Cancellation);
        ParsedTemplate parsedTemplate = templates.Parse(template, Cancellation);
        Assert.Equal(Value.From("LEE"), _evaluator.EvaluateParsedExpression(parsedExpression, context, Cancellation));
        Assert.Equal("LEE sam lee outside", templates.Evaluate(template, context, Cancellation));
        Assert.Equal("LEE sam lee outside", templates.Evaluate(parsedTemplate, context, Cancellation));
        Assert.False(child.Remove("name"));
    }

    [Fact]
    public async Task EvaluatesIndependentChildScopesConcurrentlyWithAStableParent()
    {
        var root = new Context();
        root.Set("offset", Value.From(100));
        var templates = new TemplateEngine(_evaluator);
        ParsedExpression expression = _evaluator.ParseExpression("offset + localValue", Cancellation);
        ParsedTemplate template = templates.Parse("{{ offset + localValue }}", Cancellation);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken cancellation = Cancellation;
        Task[] evaluations = Enumerable.Range(0, 32).Select(index => Task.Run(async () =>
        {
            await start.Task.WaitAsync(cancellation);
            IContext child = root.CreateScope();
            child.Set("localValue", Value.From(index));
            Assert.Equal(Value.From(100L + index), _evaluator.EvaluateParsedExpression(expression, child, cancellation));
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
        var values = new Dictionary<string, Value>(StringComparer.OrdinalIgnoreCase) { ["Name"] = Value.From("Sam") };
        var root = new Context(values);
        values["Name"] = Value.From("Lee");
        var templates = new TemplateEngine(_evaluator);

        Assert.Equal(Value.From("Lee"), _evaluator.Evaluate("name", values, Cancellation));
        ParsedExpression parsedExpression = _evaluator.ParseExpression("name", Cancellation);
        ParsedTemplate parsedTemplate = templates.Parse("{{ name }}", Cancellation);
        Assert.Equal(Value.From("Lee"), _evaluator.EvaluateParsedExpression(parsedExpression, values, Cancellation));
        Assert.Equal("Lee", templates.Evaluate("{{ name }}", values, Cancellation));
        Assert.Equal("Lee", templates.Evaluate(parsedTemplate, values, Cancellation));
        Assert.Equal(Value.From("Sam"), _evaluator.Evaluate("Name", root, Cancellation));
        Assert.False(root.TryResolve("name", out _));
    }
}
