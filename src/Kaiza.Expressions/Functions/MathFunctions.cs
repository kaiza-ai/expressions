using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class MathFunctions
{
    internal static Value Abs(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(decimal.Abs(RequireInput("abs", input, arguments)));

    internal static Value Floor(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(decimal.Floor(RequireInput("floor", input, arguments)));

    internal static Value Ceil(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(decimal.Ceiling(RequireInput("ceil", input, arguments)));

    internal static Value Round(Value input, IReadOnlyList<Value> arguments)
    {
        if (arguments.Count > 1)
            throw new InvalidOperationException("round accepts at most one additional argument.");

        decimal value = ValueOperations.RequireNumber(input);
        decimal places = arguments.Count == 0 ? 0 : ValueOperations.RequireNumber(arguments[0]);
        if (places < 0 || places > 28 || decimal.Truncate(places) != places)
            throw new InvalidOperationException("round requires a whole number of decimal places from 0 through 28.");

        return Value.From(decimal.Round(value, (int)places, MidpointRounding.ToEven));
    }

    internal static Value FormatNumber(Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount("formatNumber", arguments, 1);
        string format = FunctionArguments.RequireText("formatNumber", arguments[0]);
        if (format.Length == 0)
            throw new InvalidOperationException("formatNumber requires a non-empty format string.");

        if (!ValueOperations.IsNumber(input))
            throw new InvalidOperationException($"formatNumber requires a number, got {input.Kind}.");

        string result = input is Value.IntegerValue integer
            ? integer.Data.ToString(format, CultureInfo.InvariantCulture)
            : ValueOperations.RequireNumber(input).ToString(format, CultureInfo.InvariantCulture);
        return Value.From(result);
    }

    private static decimal RequireInput(string name, Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount(name, arguments, 0);

        return ValueOperations.RequireNumber(input);
    }
}
