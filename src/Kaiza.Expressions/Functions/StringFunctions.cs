using System.Collections.Immutable;
using System.Text;

namespace Kaiza.Expressions.Functions;

internal static class StringFunctions
{
    internal static Value GetLength(Value input, IReadOnlyList<Value> arguments)
    {
        string text = RequireInput("len", input, arguments, 0);
        return Value.From(text.Length);
    }

    internal static Value GetSubstring(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("substr", input, arguments, 2);
        int start = RequireSubstringIndex(arguments[0], "start");
        int length = RequireSubstringIndex(arguments[1], "length");
        if (start <= text.Length - length)
            budget.ChargeSteps(length);

        return Value.From(text.Substring(start, length));
    }

    internal static Value Trim(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(RequireStringForScan("trim", input, arguments, budget).Trim());

    internal static Value Upper(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(RequireStringForScan("upper", input, arguments, budget).ToUpperInvariant());

    internal static Value Lower(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        Value.From(RequireStringForScan("lower", input, arguments, budget).ToLowerInvariant());

    internal static Value Replace(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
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

    internal static Value StringContains(string text, Value search, EvaluationBudget budget)
    {
        string substring = FunctionArguments.RequireText("contains", search);
        budget.ChargeSteps((long)text.Length + substring.Length);
        return Value.From(text.Contains(substring, StringComparison.Ordinal));
    }

    internal static Value Split(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        string text = RequireInput("split", input, arguments, 1);
        string separator = FunctionArguments.RequireText("split", arguments[0]);
        if (separator.Length == 0)
            throw new InvalidOperationException("split requires a non-empty separator.");

        budget.ChargeSteps((long)text.Length + separator.Length);
        var parts = ImmutableArray.CreateBuilder<Value>();
        int start = 0;
        while (true)
        {
            int match = text.IndexOf(separator, start, StringComparison.Ordinal);
            int end = match < 0 ? text.Length : match;
            int length = end - start;
            budget.ChargeSteps((long)length + 1);
            parts.Add(Value.From(text.Substring(start, length)));

            if (match < 0)
                return new Value.ArrayValue(parts.ToImmutable());

            start = match + separator.Length;
        }
    }

    internal static Value Join(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("join", arguments, 1);
        var array = FunctionArguments.Require<Value.ArrayValue>("join", input, "an array");
        string separator = FunctionArguments.RequireText("join", arguments[0]);

        var result = new StringBuilder();
        for (int index = 0; index < array.Data.Length; index++)
        {
            string item = FunctionArguments.RequireText("join", array.Data[index]);
            budget.ChargeSteps((long)item.Length + 1 + (index == 0 ? 0 : separator.Length));
            if (index > 0)
                result.Append(separator);
            result.Append(item);
        }

        return Value.From(result.ToString());
    }

    internal static Value StartsWith(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        MatchesBoundary(input, arguments, budget, fromEnd: false);

    internal static Value EndsWith(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget) =>
        MatchesBoundary(input, arguments, budget, fromEnd: true);

    private static Value MatchesBoundary(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget, bool fromEnd)
    {
        string name = fromEnd ? "endsWith" : "startsWith";
        string text = RequireInput(name, input, arguments, 1);
        string value = FunctionArguments.RequireText(name, arguments[0]);
        budget.ChargeSteps(value.Length);
        return Value.From(fromEnd
            ? text.EndsWith(value, StringComparison.Ordinal)
            : text.StartsWith(value, StringComparison.Ordinal));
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
