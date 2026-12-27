namespace Kaiza.Expressions.Functions;

internal static class Functions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterFunction("len", StringFunctions.GetLength);
        evaluator.RegisterFunction("substr", StringFunctions.GetSubstring);
        evaluator.RegisterFunction("trim", StringFunctions.Trim);
        evaluator.RegisterFunction("upper", StringFunctions.Upper);
        evaluator.RegisterFunction("lower", StringFunctions.Lower);
        evaluator.RegisterFunction("replace", StringFunctions.Replace);
        evaluator.RegisterCancellableFunction("split", StringFunctions.Split);
        evaluator.RegisterCancellableFunction("join", StringFunctions.Join);
        evaluator.RegisterFunction("startsWith", StringFunctions.StartsWith);
        evaluator.RegisterFunction("endsWith", StringFunctions.EndsWith);

        evaluator.RegisterFunction("abs", MathFunctions.Abs);
        evaluator.RegisterFunction("round", MathFunctions.Round);
        evaluator.RegisterFunction("floor", MathFunctions.Floor);
        evaluator.RegisterFunction("ceil", MathFunctions.Ceil);
        evaluator.RegisterFunction("formatNumber", MathFunctions.FormatNumber);

        evaluator.RegisterFunction("parseDate", DateFunctions.ParseDate);
        evaluator.RegisterFunction("formatDate", DateFunctions.FormatDate);
        evaluator.RegisterFunction("addDays", DateFunctions.AddDays);
        evaluator.RegisterFunction("addDuration", DateFunctions.AddDuration);
        evaluator.RegisterFunction("parseDuration", DurationFunctions.ParseDuration);
        evaluator.RegisterFunction("totalDays", DurationFunctions.TotalDays);
        evaluator.RegisterFunction("totalHours", DurationFunctions.TotalHours);
        evaluator.RegisterFunction("totalMinutes", DurationFunctions.TotalMinutes);
        evaluator.RegisterFunction("totalSeconds", DurationFunctions.TotalSeconds);

        evaluator.RegisterFunction("count", CollectionFunctions.Count);
        evaluator.RegisterCancellableFunction("contains", Contains);
        evaluator.RegisterFunction("first", CollectionFunctions.First);
        evaluator.RegisterFunction("last", CollectionFunctions.Last);
        evaluator.RegisterCancellableFunction("sum", CollectionFunctions.Sum);
        evaluator.RegisterCancellableFunction("min", CollectionFunctions.Min);
        evaluator.RegisterCancellableFunction("max", CollectionFunctions.Max);
        evaluator.RegisterCancellableFunction("average", CollectionFunctions.Average);
        evaluator.RegisterFunction("get", CollectionFunctions.Get);
        evaluator.RegisterFunction("hasKey", CollectionFunctions.HasKey);
        evaluator.RegisterCancellableFunction("keys", CollectionFunctions.Keys);

        evaluator.RegisterFunction("toNumber", ConversionFunctions.ToNumber);
        evaluator.RegisterCancellableFunction("toString", ConversionFunctions.ToText);
        evaluator.RegisterFunction("toBoolean", ConversionFunctions.ToBoolean);
    }

    private static Value Contains(Value input, IReadOnlyList<Value> arguments, CancellationToken cancellationToken)
    {
        FunctionArguments.RequireCount("contains", arguments, 1);
        Value search = arguments[0];
        return input switch
        {
            Value.StringValue text => StringFunctions.StringContains(text.Data, search),
            Value.ArrayValue array => CollectionFunctions.ArrayContains(array.Data, search, cancellationToken),
            _ => throw new InvalidOperationException($"contains requires a string or array, got {input.Kind}.")
        };
    }
}
