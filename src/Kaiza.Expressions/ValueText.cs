using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Kaiza.Expressions;

internal static class ValueText
{
    internal static string Format(Value value, CancellationToken cancellationToken)
    {
        var result = new StringBuilder();
        Append(result, value, cancellationToken);
        return result.ToString();
    }

    internal static void AppendText(StringBuilder result, string text, int? maxOutputLength)
    {
        CheckOutputLength(result.Length, text.Length, maxOutputLength);
        result.Append(text);
    }

    internal static void Append(StringBuilder result, Value value, CancellationToken cancellationToken,
        int? maxOutputLength = null)
    {
        void Write(string text) => AppendText(result, text, maxOutputLength);

        void WriteQuoted(string text)
        {
            CheckOutputLength(result.Length, text.Length, maxOutputLength);
            Write(JsonSerializer.Serialize(text));
        }

        void WriteValue(Value item, bool nested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new InvalidOperationException("The value is too deeply nested to format.");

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

    private static void CheckOutputLength(int currentLength, int additionalLength, int? maxOutputLength)
    {
        if (maxOutputLength is int limit && additionalLength > limit - currentLength)
            throw new EvaluationLimitExceededException(nameof(EvaluationLimits.MaxTemplateOutputLength), limit);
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
