using System.Globalization;

namespace Kaiza.Expressions.Functions;

internal static class DurationFunctions
{
    internal static Value ParseDuration(Value input, IReadOnlyList<Value> arguments)
    {
        FunctionArguments.RequireCount("parseDuration", arguments, 0);
        string text = FunctionArguments.RequireText("parseDuration", input);
        return Value.From(ParseDurationText("parseDuration", text));
    }

    internal static TimeSpan ParseDurationText(string name, string text)
    {
        if (!TryParseDurationText(text, out TimeSpan duration))
            throw new FormatException($"{name} requires a valid .NET time interval within the supported range.");

        return duration;
    }

    internal static bool TryParseDurationText(string text, out TimeSpan duration) =>
        TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out duration);

    internal static Value TotalDays(Value input, IReadOnlyList<Value> arguments) =>
        Total("totalDays", input, arguments, TimeSpan.TicksPerDay);

    internal static Value TotalHours(Value input, IReadOnlyList<Value> arguments) =>
        Total("totalHours", input, arguments, TimeSpan.TicksPerHour);

    internal static Value TotalMinutes(Value input, IReadOnlyList<Value> arguments) =>
        Total("totalMinutes", input, arguments, TimeSpan.TicksPerMinute);

    internal static Value TotalSeconds(Value input, IReadOnlyList<Value> arguments) =>
        Total("totalSeconds", input, arguments, TimeSpan.TicksPerSecond);

    private static Value Total(string name, Value input, IReadOnlyList<Value> arguments, long ticksPerUnit)
    {
        FunctionArguments.RequireCount(name, arguments, 0);
        TimeSpan duration = FunctionArguments.Require<Value.DurationValue>(name, input, "a duration").Data;
        return Value.From((decimal)duration.Ticks / ticksPerUnit);
    }
}
