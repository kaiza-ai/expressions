using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class DateFunctions
{
    internal static Value ParseDate(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        if (arguments.Count > 1)
            throw new InvalidOperationException("parseDate requires a string input and accepts one optional format.");

        string text = FunctionArguments.RequireText("parseDate", input);
        string? format = arguments.Count == 0 ? null : RequireFormat("parseDate", arguments[0]);
        budget.ChargeSteps((long)text.Length + (format?.Length ?? 0));

        const DateTimeStyles styles = DateTimeStyles.AssumeUniversal;
        DateTimeOffset date;
        bool parsed = format is null
            ? DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, styles, out date)
            : DateTimeOffset.TryParseExact(text, format, CultureInfo.InvariantCulture, styles, out date);

        if (!parsed)
            throw new FormatException("parseDate could not parse the input as a date.");

        return Value.From(date);
    }

    internal static Value FormatDate(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("formatDate", arguments, 1);
        string format = RequireFormat("formatDate", arguments[0]);
        budget.ChargeSteps(format.Length);
        DateTimeOffset date = FunctionArguments.Require<Value.DateTimeValue>("formatDate", input, "a date").Data;
        return Value.From(date.ToString(format, CultureInfo.InvariantCulture));
    }

    internal static Value AddDays(Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount("addDays", arguments, 1);

        decimal days = ValueOperations.RequireNumber(arguments[0]);
        if (days < int.MinValue || days > int.MaxValue || decimal.Truncate(days) != days)
            throw new InvalidOperationException("addDays requires a signed 32-bit whole number of days.");

        DateTimeOffset date = FunctionArguments.Require<Value.DateTimeValue>("addDays", input, "a date").Data;
        return Value.From(date.AddDays((int)days));
    }

    internal static Value AddDuration(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("addDuration", arguments, 1);
        DateTimeOffset date = FunctionArguments.Require<Value.DateTimeValue>("addDuration", input, "a date").Data;
        TimeSpan duration = arguments[0] switch
        {
            Value.DurationValue value => value.Data,
            Value.StringValue text => DurationFunctions.ParseDurationText("addDuration", text.Data, budget),
            Value value => throw new InvalidOperationException($"addDuration requires a duration or string, got {value.Kind}.")
        };
        return Value.From(date + duration);
    }

    private static string RequireFormat(string name, Value value)
    {
        string format = FunctionArguments.RequireText(name, value);
        return format.Length > 0
            ? format
            : throw new InvalidOperationException($"{name} requires a non-empty format string.");
    }
}
