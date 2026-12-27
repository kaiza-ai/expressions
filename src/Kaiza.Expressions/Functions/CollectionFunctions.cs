using System.Collections.Immutable;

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
        evaluator.RegisterFunction("get", Get);
        evaluator.RegisterFunction("hasKey", HasKey);
    }

    private static Value Count(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(RequireArray("count", input, arguments).Length);

    private static Value First(Value input, IReadOnlyList<Value> arguments) =>
        GetEndpoint("first", input, arguments, fromEnd: false);

    private static Value Last(Value input, IReadOnlyList<Value> arguments) =>
        GetEndpoint("last", input, arguments, fromEnd: true);

    private static Value Sum(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("sum", input, arguments, budget).Sum());

    private static Value Min(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("min", input, arguments, budget).Min());

    private static Value Max(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("max", input, arguments, budget).Max());

    private static Value Average(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("average", input, arguments, budget).Average());

    private static Value Get(Value input, IReadOnlyList<Value> arguments)
    {
        var (properties, key) = RequireObjectLookup("get", input, arguments);
        return properties.TryGetValue(key, out Value? value) ? value : Value.Null;
    }

    private static Value HasKey(Value input, IReadOnlyList<Value> arguments)
    {
        var (properties, key) = RequireObjectLookup("hasKey", input, arguments);
        return Value.From(properties.ContainsKey(key));
    }

    private static (ImmutableDictionary<string, Value> Properties, string Key) RequireObjectLookup(
        string name, Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount(name, arguments, 1);
        var obj = FunctionArguments.Require<Value.ObjectValue>(name, input, "an object");
        return (obj.Data, FunctionArguments.RequireText(name, arguments[0]));
    }

    private static IEnumerable<decimal> GetNumbers(string name, Value input, IReadOnlyList<Value> arguments,
        EvaluationBudget budget)
    {
        foreach (Value item in RequireArray(name, input, arguments))
        {
            budget.ChargeSteps();
            yield return ValueOperations.RequireNumber(item);
        }
    }

    private static Value GetEndpoint(
        string name, Value input, IReadOnlyList<Value> arguments, bool fromEnd)
    {
        ImmutableArray<Value> items = RequireArray(name, input, arguments);
        if (items.IsEmpty)
            throw new InvalidOperationException($"{name} requires at least one item.");

        return fromEnd ? items[^1] : items[0];
    }

    private static ImmutableArray<Value> RequireArray(string name, Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount(name, arguments, 0);
        return FunctionArguments.Require<Value.ArrayValue>(name, input, "an array").Data;
    }
}
