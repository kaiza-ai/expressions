using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class ConversionFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterBudgetedFunction("toNumber", ToNumber);
        evaluator.RegisterBudgetedFunction("toString", ToText);
        evaluator.RegisterBudgetedFunction("toBoolean", ToBoolean);
    }

    private static Value ToNumber(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("toNumber", arguments, 0);
        if (input is Value.StringValue text)
        {
            budget.ChargeSteps(text.Data.Length);
            return Value.From(decimal.Parse(text.Data, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        if (input is Value.BooleanValue boolean)
            return Value.From(boolean.Data ? 1m : 0m);
        if (ValueOperations.IsNumber(input))
            return Value.From(ValueOperations.RequireNumber(input));

        throw new InvalidOperationException("toNumber requires a number, Boolean, or numeric string.");
    }

    private static Value ToText(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("toString", arguments, 0);
        return Value.From(ValueText.Format(input, budget));
    }

    private static Value ToBoolean(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("toBoolean", arguments, 0);
        if (input is Value.BooleanValue)
            return input;
        if (input is Value.StringValue text)
        {
            budget.ChargeSteps(text.Data.Length);
            return Value.From(bool.Parse(text.Data));
        }

        if (ValueOperations.IsNumber(input))
            return Value.From(ValueOperations.RequireNumber(input) != 0);

        throw new InvalidOperationException("toBoolean requires a Boolean, number, or Boolean string.");
    }
}
