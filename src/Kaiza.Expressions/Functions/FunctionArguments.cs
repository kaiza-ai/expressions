namespace Kaiza.Expressions.Functions;

internal static class FunctionArguments
{
    internal static void RequireCount(string name, IReadOnlyList<Value> arguments, int count)
    {
        if (arguments.Count != count)
            throw new InvalidOperationException($"{name} requires {count} additional argument(s).");
    }

    internal static T Require<T>(string name, Value value, string expected) where T : Value =>
        value as T ?? throw new InvalidOperationException($"{name} requires {expected}, got {value.Kind}.");

    internal static string RequireText(string name, Value value) => Require<Value.StringValue>(name, value, "a string").Data;
}
