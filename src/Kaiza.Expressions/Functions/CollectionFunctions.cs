using System.Collections;

namespace Kaiza.Expressions.Functions;

internal static class CollectionFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterFunction("count", Count);
        evaluator.RegisterFunction("first", First);
        evaluator.RegisterFunction("last", Last);
        evaluator.RegisterBudgetedFunction("sum", Sum);
        evaluator.RegisterBudgetedFunction("min", Min);
        evaluator.RegisterBudgetedFunction("max", Max);
        evaluator.RegisterBudgetedFunction("average", Average);
    }

    private static object Count(object? input, IReadOnlyList<object?> arguments) =>
        RequireList("count", input, arguments).Count;

    private static object? First(object? input, IReadOnlyList<object?> arguments) =>
        GetEndpoint("first", input, arguments, fromEnd: false);

    private static object? Last(object? input, IReadOnlyList<object?> arguments) =>
        GetEndpoint("last", input, arguments, fromEnd: true);

    private static object Sum(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        GetNumbers("sum", input, arguments, budget).Sum();

    private static object Min(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        GetNumbers("min", input, arguments, budget).Min();

    private static object Max(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        GetNumbers("max", input, arguments, budget).Max();

    private static object Average(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        GetNumbers("average", input, arguments, budget).Average();

    private static IEnumerable<decimal> GetNumbers(string name, object? input, IReadOnlyList<object?> arguments,
        EvaluationBudget budget)
    {
        foreach (object? item in RequireList(name, input, arguments))
        {
            budget.ChargeSteps();
            yield return ExpressionNumbers.RequireNumber(item);
        }
    }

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
