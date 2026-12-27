namespace Kaiza.Expressions.Functions;

internal static class MathFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterFunction("abs", Abs);
        evaluator.RegisterFunction("round", Round);
        evaluator.RegisterFunction("floor", Floor);
        evaluator.RegisterFunction("ceil", Ceil);
    }

    private static Value Abs(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(decimal.Abs(RequireInput("abs", input, arguments)));

    private static Value Floor(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(decimal.Floor(RequireInput("floor", input, arguments)));

    private static Value Ceil(Value input, IReadOnlyList<Value> arguments) =>
        Value.From(decimal.Ceiling(RequireInput("ceil", input, arguments)));

    private static Value Round(Value input, IReadOnlyList<Value> arguments)
    {
        if (arguments.Count > 1)
            throw new InvalidOperationException("round accepts at most one additional argument.");

        decimal value = ValueOperations.RequireNumber(input);
        decimal places = arguments.Count == 0 ? 0 : ValueOperations.RequireNumber(arguments[0]);
        if (places < 0 || places > 28 || decimal.Truncate(places) != places)
            throw new InvalidOperationException("round requires a whole number of decimal places from 0 through 28.");

        return Value.From(decimal.Round(value, (int)places, MidpointRounding.ToEven));
    }

    private static decimal RequireInput(string name, Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount(name, arguments, 0);

        return ValueOperations.RequireNumber(input);
    }
}
