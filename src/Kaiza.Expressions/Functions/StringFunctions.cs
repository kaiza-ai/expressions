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

    private static object GetLength(object? input, IReadOnlyList<object?> arguments)
    {
        if (input is not string text || arguments.Count != 0)
            throw new InvalidOperationException("len requires a string input and no additional arguments.");

        return text.Length;
    }

    private static object GetSubstring(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        if (input is not string text || arguments.Count != 2)
            throw new InvalidOperationException("substr requires a string input, a start index, and a length.");

        int start = RequireSubstringIndex(arguments[0], "start");
        int length = RequireSubstringIndex(arguments[1], "length");
        if (start <= text.Length - length)
            budget.ChargeSteps(length);

        return text.Substring(start, length);
    }

    private static object Trim(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        RequireStringForScan("trim", input, arguments, budget).Trim();

    private static object Upper(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        RequireStringForScan("upper", input, arguments, budget).ToUpperInvariant();

    private static object Lower(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget) =>
        RequireStringForScan("lower", input, arguments, budget).ToLowerInvariant();

    private static object Replace(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("replace", input, arguments, 2);
        if (arguments[0] is not string oldValue || oldValue.Length == 0 || arguments[1] is not string newValue)
            throw new InvalidOperationException("replace requires a non-empty search string and a replacement string.");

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

        return text.Replace(oldValue, newValue, StringComparison.Ordinal);
    }

    private static object Contains(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("contains", input, arguments, 1);
        if (arguments[0] is not string value)
            throw new InvalidOperationException("contains requires a string argument.");

        budget.ChargeSteps((long)text.Length + value.Length);
        return text.Contains(value, StringComparison.Ordinal);
    }

    private static string RequireStringForScan(string name, object? input, IReadOnlyList<object?> arguments,
        EvaluationBudget budget)
    {
        string text = RequireInput(name, input, arguments, 0);
        budget.ChargeSteps(text.Length);
        return text;
    }

    private static string RequireInput(
        string name, object? input, IReadOnlyList<object?> arguments, int argumentCount)
    {
        if (input is not string text || arguments.Count != argumentCount)
        {
            throw new InvalidOperationException(
                $"{name} requires a string input and {argumentCount} additional argument(s).");
        }

        return text;
    }

    private static int RequireSubstringIndex(object? argument, string name)
    {
        decimal number = ExpressionNumbers.RequireNumber(argument);
        if (number < 0 || number > int.MaxValue || decimal.Truncate(number) != number)
            throw new InvalidOperationException($"The substr {name} must be a non-negative 32-bit integer.");

        return (int)number;
    }
}
