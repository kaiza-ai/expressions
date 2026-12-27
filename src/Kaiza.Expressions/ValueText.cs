using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Kaiza.Expressions;

internal static class ValueText
{
    internal static string Format(Value value, EvaluationBudget budget)
    {
        var result = new StringBuilder();
        Append(result, value, budget, limitOutput: false);
        return result.ToString();
    }

    internal static void Append(StringBuilder result, Value value, EvaluationBudget budget, bool limitOutput = true)
    {
        void Write(string text)
        {
            if (limitOutput)
                budget.CheckOutput(result.Length, text.Length);
            result.Append(text);
        }

        void WriteQuoted(string text)
        {
            if (limitOutput)
                budget.CheckOutput(result.Length, text.Length);
            budget.ChargeSteps(text.Length);
            Write(JsonSerializer.Serialize(text));
        }

        void WriteValue(Value item, bool nested)
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new InvalidOperationException("The value is too deeply nested to format.");
            if (nested)
                budget.ChargeSteps();

            switch (item)
            {
                case Value.ArrayValue array:
                    Write("[");
                    for (int index = 0; index < array.Data.Length; index++)
                    {
                        if (index > 0)
                            Write(",");
                        WriteValue(array.Data[index], nested: true);
                    }
                    Write("]");
                    break;
                case Value.ObjectValue obj:
                    Write("{");
                    bool first = true;
                    foreach (var (key, child) in obj.Data)
                    {
                        if (!first)
                            Write(",");
                        first = false;
                        WriteQuoted(key);
                        Write(":");
                        WriteValue(child, nested: true);
                    }
                    Write("}");
                    break;
                case Value.StringValue text when nested:
                    WriteQuoted(text.Data);
                    break;
                case Value.DateTimeValue date when nested:
                    WriteQuoted(date.Data.ToString("O", CultureInfo.InvariantCulture));
                    break;
                case Value.DurationValue duration when nested:
                    WriteQuoted(duration.Data.ToString("c", CultureInfo.InvariantCulture));
                    break;
                default:
                    Write(FormatScalar(item, nested));
                    break;
            }
        }

        WriteValue(value, nested: false);
    }

    private static string FormatScalar(Value value, bool nested) => value switch
    {
        Value.BooleanValue boolean => nested ? (boolean.Data ? "true" : "false") : boolean.Data.ToString(),
        Value.IntegerValue integer => integer.Data.ToString(CultureInfo.InvariantCulture),
        Value.DecimalValue number => number.Data.ToString(CultureInfo.InvariantCulture),
        Value.StringValue text => text.Data,
        Value.DateTimeValue date => date.Data.ToString(CultureInfo.InvariantCulture),
        Value.DurationValue duration => duration.Data.ToString("c", CultureInfo.InvariantCulture),
        _ => nested ? "null" : string.Empty
    };
}
