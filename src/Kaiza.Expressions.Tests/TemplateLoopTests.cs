using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class TemplateLoopTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly TemplateEngine _templates;
    private readonly IReadOnlyDictionary<string, Value> _context =
        new Dictionary<string, Value>(StringComparer.OrdinalIgnoreCase)
        {
            ["items"] = Value.From(new List<Dictionary<string, object?>>
            {
                new() { ["name"] = "Sam", ["active"] = true },
                new() { ["name"] = "Lee", ["active"] = false }
            }),
            ["empty"] = Value.From(Array.Empty<object?>()),
            ["item"] = Value.From("outside"),
            ["groups"] = Value.From(new[] { new[] { 1, 2 }, new[] { 3 } })
        };

    public TemplateLoopTests()
    {
        _templates = new TemplateEngine(_evaluator);
    }

    [Theory]
    [InlineData("{% for item in ITEMS %}{{ item.name }};{% endfor %}", "Sam;Lee;")]
    [InlineData("{% for number in [1, 2] %}{{ number + 1 }}{% endfor %}", "23")]
    [InlineData("{% for item in items %}{% if item.active %}{{ item.name }}{% endif %}{% endfor %}", "Sam")]
    [InlineData("before{% for item in empty %}{{ missing }}{% endfor %}after", "beforeafter")]
    [InlineData("before{% for item in [] %}{% if missing %}unreachable{% endif %}{% endfor %}after", "beforeafter")]
    [InlineData("{% if false %}{% for item in missing %}{{ item }}{% endfor %}{% else %}ok{% endif %}", "ok")]
    [InlineData("{% for group in groups %}[{% for number in group %}{{ number }}{% endfor %}]{% endfor %}", "[12][3]")]
    [InlineData("{% for item in [7] %}{% for item in [8] %}{{ item }}{% endfor %}{{ item }}{% endfor %}{{ item }}", "87outside")]
    [InlineData("{{ item }}{% for item in [null, 0] %}({{ item }}){% endfor %}{{ item }}", "outside()(0)outside")]
    public void RendersLoopItemsWithScopedVariables(string template, string expected)
    {
        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("empty", "No items")]
    [InlineData("items", "Sam;Lee;")]
    public void SelectsTheLoopBodyOrElseBranch(string collection, string expected)
    {
        string template = "{% for item in " + collection + " %}{{ item.name }};{% else %}No items{% endfor %}";

        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void SkipsElseWhenTheCollectionHasItemsEvenIfTheBodyRendersNothing()
    {
        const string template =
            "{% for item in [null] %}{{ item }}{% else %}{{ missing }}{% endfor %}";

        Assert.Equal("", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RendersAnEmptyInnerLoopElseBranchInTheOuterScope()
    {
        const string template =
            "{% for item in [7] %}{% for item in [] %}{{ missing }}{% else %}" +
            "{{ loop.index }}:{{ item }}{% endfor %}{% endfor %}";

        Assert.Equal("1:7", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AssociatesElseWithTheInnermostBlock()
    {
        const string template = "{% if true %}{% for item in [] %}item{% else %}empty{% endfor %}" +
            "{% else %}skipped{% endif %}";

        Assert.Equal("empty", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EvaluatesTheCollectionExpressionOnce()
    {
        int calls = 0;
        _evaluator.RegisterFunction("track", (input, _) =>
        {
            calls++;
            return input;
        });

        Assert.Equal("SamLee", _templates.Evaluate(
            "{% for item in track(items) %}{{ item.name }}{% endfor %}", _context, TestContext.Current.CancellationToken));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void RemovesLoopVariablesAfterTheBlock()
    {
        Assert.Throws<KeyNotFoundException>(() => _templates.Evaluate(
            "{% for entry in [1] %}{{ entry }}{% endfor %}{{ entry }}", _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("[10, 20, 30]", "1:10:F;2:20:;3:30:L;")]
    [InlineData("[10]", "1:10:FL;")]
    [InlineData("[]", "")]
    public void ExposesOneBasedIndexAndFirstAndLastFlags(string collection, string expected)
    {
        string template = "{% for number in " + collection + " %}" +
            "{{ loop.index }}:{{ number }}:{% if loop.first %}F{% endif %}{% if loop.last %}L{% endif %};{% endfor %}";

        Assert.Equal(expected, _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void NestedLoopsUseTheirOwnMetadataAndRestoreTheOuterMetadata()
    {
        const string template =
            "{% for group in groups %}{{ loop.index }}[" +
            "{% for number in groups[loop.index - 1] %}{{ loop.index }}:{{ number }}" +
            "{% if loop.first %}F{% endif %}{% if loop.last %}L{% endif %};{% endfor %}" +
            "]{{ loop.index }}{% if loop.first %}F{% endif %}{% if loop.last %}L{% endif %};{% endfor %}";

        Assert.Equal("1[1:1F;2:2L;]1F;2[1:3FL;]2L;", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EmptyNestedLoopsKeepTheOuterMetadata()
    {
        const string template = "{% for item in [1] %}{% for nested in [] %}{{ loop.index }}{% endfor %}" +
            "{{ loop.index }}{% if loop.first && loop.last %}:only{% endif %}{% endfor %}";

        Assert.Equal("1:only", _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void LoopMetadataShadowsTheContextValueOnlyInsideTheLoop()
    {
        var context = new Dictionary<string, Value>
        {
            ["loop"] = Value.From(new Dictionary<string, object?> { ["index"] = "outside" })
        };
        const string template = "{{ loop.index }}{% for entry in [1] %},{{ loop.index }}{% endfor %},{{ loop.index }}";

        Assert.Equal("outside,1,outside", _templates.Evaluate(template, context, TestContext.Current.CancellationToken));
        Assert.Throws<KeyNotFoundException>(() => _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
        Assert.Throws<KeyNotFoundException>(() => _templates.Evaluate(
            "{% for entry in [1] %}{{ loop.index }}{% endfor %}{{ loop.index }}", _context, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RendersASnapshotOfALazyEnumerable()
    {
        int enumerations = 0;
        int disposals = 0;
        IEnumerable<int> Items()
        {
            enumerations++;
            try
            {
                yield return 4;
                yield return 9;
            }
            finally
            {
                disposals++;
            }
        }

        var context = new Dictionary<string, Value> { ["items"] = Value.From(Items()) };
        Assert.Equal(1, disposals);
        const string template = "{% for item in items %}{{ item }}{% if !loop.last %},{% endif %}{% endfor %}";

        Assert.Equal("4,9", _templates.Evaluate(template, context, TestContext.Current.CancellationToken));
        Assert.Equal(1, enumerations);
        Assert.Equal(1, disposals);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("'text'")]
    [InlineData("null")]
    public void RejectsNonCollectionLoopValues(string expression)
    {
        string template = "{% for item in " + expression + " %}{% endfor %}";
        Assert.Throws<InvalidOperationException>(() => _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{% endfor %}")]
    [InlineData("{% for item in items %}")]
    [InlineData("{% for item in %}{% endfor %}")]
    [InlineData("{% for item of items %}{% endfor %}")]
    [InlineData("{% for true in items %}{% endfor %}")]
    [InlineData("{% for and in items %}{% endfor %}")]
    [InlineData("{% for or in items %}{% endfor %}")]
    [InlineData("{% for not in items %}{% endfor %}")]
    [InlineData("{% for loop in items %}{% endfor %}")]
    [InlineData("{% for item in items %}{% endif %}")]
    [InlineData("{% for item in items %}{% else %}{% else %}{% endfor %}")]
    [InlineData("{% for item in empty %}{% else %}missing endfor")]
    [InlineData("{% for item in empty %}{% if true %}{% endfor %}{% endif %}")]
    public void RejectsMalformedLoopBlocks(string template)
    {
        Assert.Throws<FormatException>(() => _templates.Evaluate(template, _context, TestContext.Current.CancellationToken));
    }
}
