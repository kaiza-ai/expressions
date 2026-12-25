using Xunit;

namespace Kaiza.Expressions.Tests;

public sealed class StringLiteralTests
{
    private readonly ExpressionEvaluator _evaluator = new();
    private readonly IReadOnlyDictionary<string, object?> _context = new Dictionary<string, object?>
    {
        ["status"] = "approved"
    };

    [Theory]
    [InlineData("status == 'approved'", true)]
    [InlineData("""status == "approved" && status != 'rejected'""", true)]
    [InlineData("status == 'Approved'", false)]
    [InlineData("status == ' approved '", false)]
    [InlineData("'true' == true", false)]
    [InlineData("'null' == null", false)]
    [InlineData("'' == ''", true)]
    public void ComparesStringLiterals(string expression, bool expected)
    {
        Assert.Equal(expected, Assert.IsType<bool>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void PassesStringLiteralsAsFunctionArguments()
    {
        _evaluator.RegisterFunction("format", (input, arguments) =>
        {
            Assert.Equal("approved", Assert.IsType<string>(input));
            Assert.Collection(arguments,
                value => Assert.Equal("a,b) | &&", Assert.IsType<string>(value)),
                value => Assert.Equal("it's \"done\"", Assert.IsType<string>(value)),
                value => Assert.Equal(string.Empty, Assert.IsType<string>(value)));
            return arguments[1];
        });

        object? result = _evaluator.Evaluate("""status | format('a,b) | &&', "it's \"done\"", '')""", _context, TestContext.Current.CancellationToken);

        Assert.Equal("it's \"done\"", result);
    }

    [Theory]
    [InlineData("""'it\'s done'""", "it's done")]
    [InlineData("""'C:\\reports'""", "C:\\reports")]
    [InlineData("""'line\nnext\r\tend'""", "line\nnext\r\tend")]
    [InlineData("""'東京 café'""", "東京 café")]
    public void EvaluatesStringLiteralValues(string expression, string expected)
    {
        Assert.Equal(expected, Assert.IsType<string>(_evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void PipesAStringLiteralToABuiltInFunction()
    {
        Assert.Equal(3, Assert.IsType<int>(_evaluator.Evaluate("'abc' | len", _context, TestContext.Current.CancellationToken)));
    }

    [Theory]
    [InlineData("status == 'approved", 10)]
    [InlineData(" 'bad\\q'", 5)]
    [InlineData(" 'bad\\", 5)]
    public void ReportsMalformedStringLiteralPositions(string expression, int position)
    {
        FormatException error = Assert.Throws<FormatException>(() => _evaluator.Evaluate(expression, _context, TestContext.Current.CancellationToken));
        Assert.Contains($"position {position}.", error.Message);
    }
}
