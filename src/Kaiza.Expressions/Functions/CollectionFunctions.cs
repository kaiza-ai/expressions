using System.Collections.Immutable;

namespace Kaiza.Expressions.Functions;

internal static class CollectionFunctions
{
    internal static Value Count(Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount("count", arguments, 0);
        return input switch
        {
            Value.ArrayValue array => Value.From(array.Data.Length),
            Value.ObjectValue obj => Value.From(obj.Data.Count),
            _ => throw new InvalidOperationException($"count requires an array or object, got {input.Kind}.")
        };
    }

    internal static Value ArrayContains(ImmutableArray<Value> items, Value search, EvaluationBudget budget)
    {
        foreach (Value item in items)
        {
            budget.ChargeSteps();
            if (ValueOperations.AreEqual(item, search, budget))
                return Value.From(true);
        }

        return Value.From(false);
    }

    internal static Value First(Value input, IReadOnlyList<Value> arguments) =>
        GetEndpoint("first", input, arguments, fromEnd: false);

    internal static Value Last(Value input, IReadOnlyList<Value> arguments) =>
        GetEndpoint("last", input, arguments, fromEnd: true);

    internal static Value Sum(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("sum", input, arguments, budget).Sum());

    internal static Value Min(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("min", input, arguments, budget).Min());

    internal static Value Max(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("max", input, arguments, budget).Max());

    internal static Value Average(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(GetNumbers("average", input, arguments, budget).Average());

    internal static Value Get(Value input, IReadOnlyList<Value> arguments)
    {
        var (properties, key) = RequireObjectLookup("get", input, arguments);
        return properties.TryGetValue(key, out Value? value) ? value : Value.Null;
    }

    internal static Value HasKey(Value input, IReadOnlyList<Value> arguments)
    {
        var (properties, key) = RequireObjectLookup("hasKey", input, arguments);
        return Value.From(properties.ContainsKey(key));
    }

    internal static Value Keys(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("keys", arguments, 0);
        var obj = FunctionArguments.Require<Value.ObjectValue>("keys", input, "an object");
        budget.ChargeSteps(obj.Data.Count);

        var keys = ImmutableArray.CreateBuilder<Value>(obj.Data.Count);
        foreach (string key in obj.Data.Keys)
        {
            budget.CancellationToken.ThrowIfCancellationRequested();
            keys.Add(Value.From(key));
        }

        return new Value.ArrayValue(keys.MoveToImmutable());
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
