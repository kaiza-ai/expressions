namespace Kaiza.Expressions;

internal static class ExpressionNumbers
{
    internal static decimal RequireNumber(object? value) => IsNumber(value)
        ? Convert.ToDecimal(value)
        : throw new InvalidOperationException("This operator requires numeric operands.");

    internal static bool IsNumber(object? value) =>
        value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;
}
