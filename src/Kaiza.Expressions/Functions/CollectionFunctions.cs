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

    internal static Value ArrayContains(ImmutableArray<Value> items, Value search)
    {
        foreach (Value item in items)
        {
            if (ValueOperations.AreEqual(item, search))
                return Value.From(true);
        }

        return Value.From(false);
    }

    internal static Value First(Value input, IReadOnlyList<Value> arguments) =>
        GetEndpoint("first", input, arguments, fromEnd: false);

    internal static Value Last(Value input, IReadOnlyList<Value> arguments) =>
        GetEndpoint("last", input, arguments, fromEnd: true);

    internal static Value Sum(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(GetNumbers("sum", input, arguments).Sum());

    internal static Value Min(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(GetExtremumNumbers("min", input, arguments).Min());

    internal static Value Max(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(GetExtremumNumbers("max", input, arguments).Max());

    internal static Value Average(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(GetNumbers("average", input, arguments).Average());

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

    internal static Value Keys(Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount("keys", arguments, 0);
        var obj = FunctionArguments.Require<Value.ObjectValue>("keys", input, "an object");

        return Value.Array(obj.Data.Keys.Select(Value.From));
    }

    private static (ImmutableDictionary<string, Value> Properties, string Key) RequireObjectLookup(
        string name, Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount(name, arguments, 1);
        var obj = FunctionArguments.Require<Value.ObjectValue>(name, input, "an object");
        return (obj.Data, FunctionArguments.RequireText(name, arguments[0]));
    }

    private static IEnumerable<decimal> GetNumbers(string name, Value input, IReadOnlyList<Value> arguments) =>
        RequireArray(name, input, arguments).Select(ValueOperations.RequireNumber);

    private static IEnumerable<decimal> GetExtremumNumbers(string name, Value input, IReadOnlyList<Value> arguments)
    {
        if (input is Value.ArrayValue)
            return GetNumbers(name, input, arguments);

        return arguments.Prepend(input).Select(ValueOperations.RequireNumber);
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
