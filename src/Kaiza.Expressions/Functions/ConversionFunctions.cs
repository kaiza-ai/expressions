using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class ConversionFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterBudgetedFunction("toNumber", ToNumber);
        evaluator.RegisterFunction("toString", ToText);
        evaluator.RegisterBudgetedFunction("toBoolean", ToBoolean);
    }

    private static object ToNumber(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        RequireNoArguments("toNumber", arguments);
        if (input is string text)
        {
            budget.ChargeSteps(text.Length);
            return decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        if (input is bool boolean)
            return boolean ? 1m : 0m;
        if (ExpressionNumbers.IsNumber(input))
            return ExpressionNumbers.RequireNumber(input);

        throw new InvalidOperationException("toNumber requires a number, Boolean, or numeric string.");
    }

    private static object ToText(object? input, IReadOnlyList<object?> arguments)
    {
        RequireNoArguments("toString", arguments);
        return Convert.ToString(input, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static object ToBoolean(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        RequireNoArguments("toBoolean", arguments);
        if (input is bool boolean)
            return boolean;
        if (input is string text)
        {
            budget.ChargeSteps(text.Length);
            return bool.Parse(text);
        }

        if (input is double doubleValue && !double.IsFinite(doubleValue) ||
            input is float floatValue && !float.IsFinite(floatValue))
        {
            throw new InvalidOperationException("toBoolean requires finite numeric values.");
        }

        if (ExpressionNumbers.IsNumber(input))
            return Convert.ToBoolean(input, CultureInfo.InvariantCulture);

        throw new InvalidOperationException("toBoolean requires a Boolean, number, or Boolean string.");
    }

    private static void RequireNoArguments(string name, IReadOnlyList<object?> arguments)
    {
        if (arguments.Count != 0)
            throw new InvalidOperationException($"{name} takes no additional arguments.");
    }
}
