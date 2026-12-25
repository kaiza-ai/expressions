using System.Collections;

namespace Kaiza.Expressions.Functions;

internal static class CollectionFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterFunction("count", Count);
        evaluator.RegisterFunction("first", First);
        evaluator.RegisterFunction("last", Last);
        evaluator.RegisterFunction("sum", Sum);
        evaluator.RegisterFunction("min", Min);
        evaluator.RegisterFunction("max", Max);
        evaluator.RegisterFunction("average", Average);
    }

    private static object Count(object? input, IReadOnlyList<object?> arguments) =>
        RequireList("count", input, arguments).Count;

    private static object? First(object? input, IReadOnlyList<object?> arguments) =>
        GetEndpoint("first", input, arguments, fromEnd: false);

    private static object? Last(object? input, IReadOnlyList<object?> arguments) =>
        GetEndpoint("last", input, arguments, fromEnd: true);

    private static object Sum(object? input, IReadOnlyList<object?> arguments) =>
        GetNumbers("sum", input, arguments).Sum();

    private static object Min(object? input, IReadOnlyList<object?> arguments) =>
        GetNumbers("min", input, arguments).Min();

    private static object Max(object? input, IReadOnlyList<object?> arguments) =>
        GetNumbers("max", input, arguments).Max();

    private static object Average(object? input, IReadOnlyList<object?> arguments) =>
        GetNumbers("average", input, arguments).Average();

    private static IEnumerable<decimal> GetNumbers(string name, object? input, IReadOnlyList<object?> arguments) =>
        RequireList(name, input, arguments).Cast<object?>().Select(ExpressionNumbers.RequireNumber);

    private static object? GetEndpoint(
        string name, object? input, IReadOnlyList<object?> arguments, bool fromEnd)
    {
        IList list = RequireList(name, input, arguments);
        int count = list.Count;
        if (count == 0)
            throw new InvalidOperationException($"{name} requires at least one item.");

        int index = fromEnd ? count - 1 : 0;
        return list is Array array ? array.GetValue(array.GetLowerBound(0) + index) : list[index];
    }

    private static IList RequireList(string name, object? input, IReadOnlyList<object?> arguments)
    {
        if (arguments.Count != 0)
            throw new InvalidOperationException($"{name} takes no additional arguments.");
        if (input is not IList list || input is Array { Rank: not 1 })
            throw new InvalidOperationException($"{name} requires a one-dimensional array or list.");

        return list;
    }
}
