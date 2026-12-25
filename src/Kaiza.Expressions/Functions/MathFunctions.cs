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

    private static object Abs(object? input, IReadOnlyList<object?> arguments) =>
        decimal.Abs(RequireInput("abs", input, arguments));

    private static object Floor(object? input, IReadOnlyList<object?> arguments) =>
        decimal.Floor(RequireInput("floor", input, arguments));

    private static object Ceil(object? input, IReadOnlyList<object?> arguments) =>
        decimal.Ceiling(RequireInput("ceil", input, arguments));

    private static object Round(object? input, IReadOnlyList<object?> arguments)
    {
        if (arguments.Count > 1)
            throw new InvalidOperationException("round accepts at most one additional argument.");

        decimal value = ExpressionNumbers.RequireNumber(input);
        decimal places = arguments.Count == 0 ? 0 : ExpressionNumbers.RequireNumber(arguments[0]);
        if (places < 0 || places > 28 || decimal.Truncate(places) != places)
            throw new InvalidOperationException("round requires a whole number of decimal places from 0 through 28.");

        return decimal.Round(value, (int)places, MidpointRounding.ToEven);
    }

    private static decimal RequireInput(string name, object? input, IReadOnlyList<object?> arguments)
    {
        if (arguments.Count != 0)
            throw new InvalidOperationException($"{name} takes no additional arguments.");

        return ExpressionNumbers.RequireNumber(input);
    }
}
