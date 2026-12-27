using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class DurationFunctions
{
    internal static Value ParseDuration(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("parseDuration", arguments, 0);
        string text = FunctionArguments.RequireText("parseDuration", input);
        budget.ChargeSteps(text.Length);

        if (!TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan duration))
            throw new FormatException("parseDuration requires a valid .NET time interval within the supported range.");

        return Value.From(duration);
    }
}
