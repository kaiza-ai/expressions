using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class ScopeCommitTests
{
    [Fact]
    public void CommitsMultipleBindingsAndPreservesUnrelatedParentValues()
    {
        var root = new Context();
        root.Set("currency", Value.From("USD"));
        IContext draft = root.CreateScope();
        var order = Value.Object(new Dictionary<string, Value> { ["total"] = Value.From(150m) });
        var shipping = Value.Object(new Dictionary<string, Value> { ["method"] = Value.From("standard") });
        draft.Set("order", order);
        draft.Set("shipping", shipping);

        Assert.False(root.TryResolve("order", out _));
        Assert.False(root.TryResolve("shipping", out _));

        root.CommitScope(draft);

        Assert.Same(order, Resolve(root, "order"));
        Assert.Same(shipping, Resolve(root, "shipping"));
        Assert.Equal(Value.From("USD"), Resolve(root, "currency"));
    }

    [Fact]
    public void ReplacesAnEntireBindingAndCanRecommitTheSameScope()
    {
        var root = new Context();
        root.Set("order", Value.From(new Dictionary<string, decimal> { ["total"] = 150m, ["discount"] = 10m }));
        IContext draft = root.CreateScope();
        var order = Value.Object(new Dictionary<string, Value> { ["total"] = Value.From(200m) });
        draft.Set("order", order);

        root.CommitScope(draft);
        Assert.Equal(order, Resolve(root, "order"));

        root.CommitScope(draft);
        Assert.Equal(order, Resolve(root, "order"));
    }

    [Fact]
    public void CommitsOnlyCurrentLocalBindings()
    {
        var root = new Context();
        root.Set("inherited", Value.True);
        root.Set("removed", Value.True);
        IContext parent = root.CreateScope();
        IContext child = parent.CreateScope();
        child.Set("removed", Value.False);
        Assert.True(child.Remove("removed"));

        parent.CommitScope(child);
        root.Set("inherited", Value.False);
        root.Set("removed", Value.Null);

        Assert.Same(Value.False, Resolve(parent, "inherited"));
        Assert.Same(Value.Null, Resolve(parent, "removed"));
    }

    [Fact]
    public void PreservesCommittedNestedObjectsAndArraysAfterScopeEdits()
    {
        var root = new Context();
        IContext child = root.CreateScope();
        var items = Value.Array([Value.From(1L), Value.From(2L)]);
        var details = Value.Object(new Dictionary<string, Value>
        {
            ["customer"] = Value.From("Sam"),
            ["items"] = items
        });
        child.Set("details", details);
        child.Set("ready", Value.True);

        root.CommitScope(child);

        child.SetProperty("details", ["customer"], Value.From("Lee"));
        child.SetProperty("details", ["items"], Value.Array(items.Data.SetItem(0, Value.From(3L))));
        child.Remove("ready");
        child.Set("sent", Value.True);

        var committed = Assert.IsType<Value.ObjectValue>(Resolve(root, "details"));
        Assert.Same(details, committed);
        Assert.Equal(Value.From("Sam"), committed.Data["customer"]);
        Assert.Equal([Value.From(1L), Value.From(2L)], Assert.IsType<Value.ArrayValue>(committed.Data["items"]).Data.AsEnumerable());
        Assert.Same(Value.True, Resolve(root, "ready"));
        Assert.False(root.TryResolve("sent", out _));
    }

    [Fact]
    public void RejectsInvalidCommitsWithoutChangingLocalBindings()
    {
        var root = new Context();
        var unrelated = new Context();
        IContext parent = root.CreateScope();
        IContext child = parent.CreateScope();
        child.Set("existing", Value.False);
        child.Set("newBinding", Value.True);
        root.Set("existing", Value.True);
        unrelated.Set("existing", Value.True);

        Assert.Throws<ArgumentException>("scope", () => root.CommitScope(child));
        Assert.Throws<ArgumentException>("scope", () => unrelated.CommitScope(child));
        Assert.Throws<ArgumentException>("scope", () => root.CommitScope(root));
        Assert.Throws<ArgumentNullException>("scope", () => root.CommitScope(null!));

        Assert.Same(Value.True, Resolve(root, "existing"));
        Assert.Same(Value.True, Resolve(unrelated, "existing"));
        Assert.False(root.TryResolve("newBinding", out _));
        Assert.False(unrelated.TryResolve("newBinding", out _));
    }

    [Fact]
    public void CommitsNestedScopesOneLevelAtATime()
    {
        var root = new Context();
        root.Set("order", Value.True);
        IContext parent = root.CreateScope();
        IContext child = parent.CreateScope();
        IContext detail = child.CreateScope();
        detail.Set("order", Value.Object(new Dictionary<string, Value> { ["name"] = Value.From("Example") }));
        parent.Set("ready", Value.True);

        child.CommitScope(detail);
        Assert.Same(Value.True, Resolve(parent, "order"));
        parent.CommitScope(child);
        Assert.Same(Value.True, Resolve(root, "order"));
        Assert.False(root.TryResolve("ready", out _));

        root.CommitScope(parent);

        var evaluator = new ExpressionEvaluator();
        Assert.Equal(Value.From("Example"), evaluator.Evaluate("order.name", root,
            TestContext.Current.CancellationToken));
        Assert.Same(Value.True, Resolve(root, "ready"));
    }

    [Fact]
    public async Task PopulatesIndependentScopesConcurrentlyAndCommitsThemSequentially()
    {
        var root = new Context();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken cancellation = TestContext.Current.CancellationToken;
        var tasks = Enumerable.Range(0, 16).Select(index => Task.Run(async () =>
        {
            await start.Task.WaitAsync(cancellation);
            IContext scope = root.CreateScope();
            scope.Set($"result{index}", Value.From(index));
            return scope;
        }, cancellation)).ToArray();

        start.SetResult();
        var scopes = await Task.WhenAll(tasks);
        for (int index = 0; index < scopes.Length; index++)
        {
            Assert.False(scopes[index].TryResolve($"result{(index + 1) % scopes.Length}", out _));
            Assert.False(root.TryResolve($"result{index}", out _));
        }

        foreach (IContext scope in scopes)
            root.CommitScope(scope);

        for (int index = 0; index < scopes.Length; index++)
            Assert.Equal(Value.From(index), Resolve(root, $"result{index}"));
    }

    [Fact]
    public void EmptyCommitsAndAbandonedScopesLeaveParentBindingsIntact()
    {
        var root = new Context();
        root.Set("order", Value.True);
        PopulateAndAbandonOrder(root);

        root.CommitScope(root.CreateScope());

        Assert.Same(Value.True, Resolve(root, "order"));
        Assert.False(root.TryResolve("total", out _));

        static void PopulateAndAbandonOrder(IContext parent)
        {
            IContext child = parent.CreateScope();
            child.Set("order", Value.False);
            child.Set("total", Value.From(150m));
        }
    }

    private static Value Resolve(IReadOnlyContext context, string name)
    {
        Assert.True(context.TryResolve(name, out Value value), $"Expected a binding for '{name}'.");
        return value;
    }
}
