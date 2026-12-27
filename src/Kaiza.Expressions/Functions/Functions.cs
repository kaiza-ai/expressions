namespace Kaiza.Expressions.Functions;

internal static class Functions
{
    internal static void Register(ExpressionEvaluator evaluator)
    {
        evaluator.RegisterFunction("len", StringFunctions.GetLength);
        evaluator.RegisterBudgetedFunction("substr", StringFunctions.GetSubstring);
        evaluator.RegisterBudgetedFunction("trim", StringFunctions.Trim);
        evaluator.RegisterBudgetedFunction("upper", StringFunctions.Upper);
        evaluator.RegisterBudgetedFunction("lower", StringFunctions.Lower);
        evaluator.RegisterBudgetedFunction("replace", StringFunctions.Replace);
        evaluator.RegisterBudgetedFunction("split", StringFunctions.Split);
        evaluator.RegisterBudgetedFunction("join", StringFunctions.Join);
        evaluator.RegisterBudgetedFunction("startsWith", StringFunctions.StartsWith);
        evaluator.RegisterBudgetedFunction("endsWith", StringFunctions.EndsWith);

        evaluator.RegisterFunction("abs", MathFunctions.Abs);
        evaluator.RegisterFunction("round", MathFunctions.Round);
        evaluator.RegisterFunction("floor", MathFunctions.Floor);
        evaluator.RegisterFunction("ceil", MathFunctions.Ceil);
        evaluator.RegisterBudgetedFunction("formatNumber", MathFunctions.FormatNumber);

        evaluator.RegisterBudgetedFunction("parseDate", DateFunctions.ParseDate);
        evaluator.RegisterBudgetedFunction("formatDate", DateFunctions.FormatDate);
        evaluator.RegisterFunction("addDays", DateFunctions.AddDays);
        evaluator.RegisterBudgetedFunction("addDuration", DateFunctions.AddDuration);
        evaluator.RegisterBudgetedFunction("parseDuration", DurationFunctions.ParseDuration);
        evaluator.RegisterFunction("totalDays", DurationFunctions.TotalDays);
        evaluator.RegisterFunction("totalHours", DurationFunctions.TotalHours);
        evaluator.RegisterFunction("totalMinutes", DurationFunctions.TotalMinutes);
        evaluator.RegisterFunction("totalSeconds", DurationFunctions.TotalSeconds);

        evaluator.RegisterFunction("count", CollectionFunctions.Count);
        evaluator.RegisterBudgetedFunction("contains", Contains);
        evaluator.RegisterFunction("first", CollectionFunctions.First);
        evaluator.RegisterFunction("last", CollectionFunctions.Last);
        evaluator.RegisterBudgetedFunction("sum", CollectionFunctions.Sum);
        evaluator.RegisterBudgetedFunction("min", CollectionFunctions.Min);
        evaluator.RegisterBudgetedFunction("max", CollectionFunctions.Max);
        evaluator.RegisterBudgetedFunction("average", CollectionFunctions.Average);
        evaluator.RegisterFunction("get", CollectionFunctions.Get);
        evaluator.RegisterFunction("hasKey", CollectionFunctions.HasKey);
        evaluator.RegisterBudgetedFunction("keys", CollectionFunctions.Keys);

        evaluator.RegisterBudgetedFunction("toNumber", ConversionFunctions.ToNumber);
        evaluator.RegisterBudgetedFunction("toString", ConversionFunctions.ToText);
        evaluator.RegisterBudgetedFunction("toBoolean", ConversionFunctions.ToBoolean);
    }

    private static Value Contains(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget)
    {
        FunctionArguments.RequireCount("contains", arguments, 1);
        Value search = arguments[0];
        return input switch
        {
            Value.StringValue text => StringFunctions.StringContains(text.Data, search, budget),
            Value.ArrayValue array => CollectionFunctions.ArrayContains(array.Data, search, budget),
            _ => throw new InvalidOperationException($"contains requires a string or array, got {input.Kind}.")
        };
    }
}
