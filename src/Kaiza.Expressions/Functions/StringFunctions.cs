namespace Kaiza.Expressions.Functions;

internal static class StringFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterFunction("len", GetLength);
        evaluator.RegisterBudgetedFunction("substr", GetSubstring);
        evaluator.RegisterBudgetedFunction("trim", Trim);
        evaluator.RegisterBudgetedFunction("upper", Upper);
        evaluator.RegisterBudgetedFunction("lower", Lower);
        evaluator.RegisterBudgetedFunction("replace", Replace);
        evaluator.RegisterBudgetedFunction("contains", Contains);
    }

    private static Value GetLength(Value input, IReadOnlyList<Value> arguments)
    {
        string text = RequireInput("len", input, arguments, 0);
        return Value.From(text.Length);
    }

    private static Value GetSubstring(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("substr", input, arguments, 2);
        int start = RequireSubstringIndex(arguments[0], "start");
        int length = RequireSubstringIndex(arguments[1], "length");
        if (start <= text.Length - length)
            budget.ChargeSteps(length);

        return Value.From(text.Substring(start, length));
    }

    private static Value Trim(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(RequireStringForScan("trim", input, arguments, budget).Trim());

    private static Value Upper(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(RequireStringForScan("upper", input, arguments, budget).ToUpperInvariant());

    private static Value Lower(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(RequireStringForScan("lower", input, arguments, budget).ToLowerInvariant());

    private static Value Replace(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("replace", input, arguments, 2);
        string oldValue = FunctionArguments.RequireText("replace", arguments[0]);
        string newValue = FunctionArguments.RequireText("replace", arguments[1]);
        if (oldValue.Length == 0)
            throw new InvalidOperationException("replace requires a non-empty search string.");

        budget.ChargeSteps((long)text.Length + oldValue.Length + newValue.Length);
        int growth = newValue.Length - oldValue.Length;
        if (growth > 0)
        {
            int start = 0;
            while (start <= text.Length - oldValue.Length)
            {
                budget.CancellationToken.ThrowIfCancellationRequested();
                int match = text.IndexOf(oldValue, start, StringComparison.Ordinal);
                if (match < 0)
                    break;

                budget.ChargeSteps(growth);
                start = match + oldValue.Length;
            }
        }

        return Value.From(text.Replace(oldValue, newValue, StringComparison.Ordinal));
    }

    private static Value Contains(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("contains", input, arguments, 1);
        string value = FunctionArguments.RequireText("contains", arguments[0]);

        budget.ChargeSteps((long)text.Length + value.Length);
        return Value.From(text.Contains(value, StringComparison.Ordinal));
    }

    private static string RequireStringForScan(string name, Value input, IReadOnlyList<Value> arguments,
        EvaluationBudget budget)
    {
        string text = RequireInput(name, input, arguments, 0);
        budget.ChargeSteps(text.Length);
        return text;
    }

    private static string RequireInput(
        string name, Value input, IReadOnlyList<Value> arguments, int argumentCount)
    {
        FunctionArguments.RequireCount(name, arguments, argumentCount);
        return FunctionArguments.RequireText(name, input);
    }

    private static int RequireSubstringIndex(Value argument, string name)
    {
        decimal number = ValueOperations.RequireNumber(argument);
        if (number < 0 || number > int.MaxValue || decimal.Truncate(number) != number)
            throw new InvalidOperationException($"The substr {name} must be a non-negative 32-bit integer.");

        return (int)number;
    }
}
