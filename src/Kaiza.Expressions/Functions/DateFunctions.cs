using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class DateFunctions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterBudgetedFunction("parseDate", ParseDate);
        evaluator.RegisterBudgetedFunction("formatDate", FormatDate);
        evaluator.RegisterFunction("addDays", AddDays);
    }

    private static object ParseDate(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        if (input is not string text || arguments.Count > 1)
            throw new InvalidOperationException("parseDate requires a string input and accepts one optional format.");

        string? format = arguments.Count == 0 ? null : RequireFormat("parseDate", arguments[0]);
        budget.ChargeSteps((long)text.Length + (format?.Length ?? 0));

        const DateTimeStyles styles = DateTimeStyles.AssumeUniversal;
        DateTimeOffset date;
        bool parsed = format is null
            ? DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, styles, out date)
            : DateTimeOffset.TryParseExact(text, format, CultureInfo.InvariantCulture, styles, out date);

        if (!parsed)
            throw new FormatException("parseDate could not parse the input as a date.");

        return date;
    }

    private static object FormatDate(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget)
    {
        if (arguments.Count != 1)
            throw new InvalidOperationException("formatDate requires one format argument.");

        string format = RequireFormat("formatDate", arguments[0]);
        budget.ChargeSteps(format.Length);
        return input switch
        {
            DateOnly date => date.ToString(format, CultureInfo.InvariantCulture),
            DateTime date => date.ToString(format, CultureInfo.InvariantCulture),
            DateTimeOffset date => date.ToString(format, CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException("formatDate requires a date input.")
        };
    }

    private static object AddDays(object? input, IReadOnlyList<object?> arguments)
    {
        if (arguments.Count != 1)
            throw new InvalidOperationException("addDays requires one day count argument.");

        decimal days = ExpressionNumbers.RequireNumber(arguments[0]);
        if (days < int.MinValue || days > int.MaxValue || decimal.Truncate(days) != days)
            throw new InvalidOperationException("addDays requires a signed 32-bit whole number of days.");

        int count = (int)days;
        return input switch
        {
            DateOnly date => date.AddDays(count),
            DateTime date => date.AddDays(count),
            DateTimeOffset date => date.AddDays(count),
            _ => throw new InvalidOperationException("addDays requires a date input.")
        };
    }

    private static string RequireFormat(string name, object? value) =>
        value is string { Length: > 0 } format
            ? format
            : throw new InvalidOperationException($"{name} requires a non-empty format string.");
}
