using System.Runtime.CompilerServices;

namespace Kaiza.Expressions;

internal static class ValueOperations
{
    internal static decimal RequireNumber(Value value) => value switch
    {
        Value.IntegerValue number => number.Data,
        Value.DecimalValue number => number.Data,
        _ => throw new InvalidOperationException($"Expected a numeric value, got {value.Kind}.")
    };

    internal static bool IsNumber(Value value) => value is Value.IntegerValue or Value.DecimalValue;

    internal static bool RequireBoolean(Value value) => value is Value.BooleanValue boolean
        ? boolean.Data
        : throw new InvalidOperationException("This operator requires Boolean operands.");

    internal static Value GetMember(Value target, string name)
    {
        if (target.Kind == ValueKind.Null)
            throw new InvalidOperationException($"Cannot access member '{name}' on a null value.");

        return target is Value.ObjectValue obj && obj.Data.TryGetValue(name, out Value? value)
            ? value
            : throw new KeyNotFoundException($"Unknown member '{name}'.");
    }

    internal static Value GetItem(Value target, Value index)
    {
        if (target is Value.ObjectValue)
        {
            if (index is not Value.StringValue key)
                throw new InvalidOperationException("An object index must be a string key.");
            return GetMember(target, key.Data);
        }

        if (target is not Value.ArrayValue array)
            throw new InvalidOperationException($"Cannot index a {target.Kind} value. Bracket access requires an array or object.");

        decimal position = RequireNumber(index);
        if (decimal.Truncate(position) != position)
            throw new InvalidOperationException("A collection index must be a whole number.");
        if (position < 0 || position >= array.Data.Length)
            throw new ArgumentOutOfRangeException(nameof(index), position, "The collection index is out of bounds.");

        return array.Data[(int)position];
    }

    internal static Value Unary(TokenKind operation, Value operand) => (operation, operand) switch
    {
        (TokenKind.Not, _) => Value.From(!RequireBoolean(operand)),
        (TokenKind.Plus, Value.DurationValue) => operand,
        (TokenKind.Plus, _) when IsNumber(operand) => operand,
        (TokenKind.Minus, Value.DurationValue duration) => Value.From(-duration.Data),
        (TokenKind.Minus, Value.IntegerValue integer) => Value.From(checked(-integer.Data)),
        (TokenKind.Minus, _) => Value.From(-RequireNumber(operand)),
        _ => throw new InvalidOperationException($"Unsupported unary operator for {operand.Kind}.")
    };

    internal static Value Binary(TokenKind operation, Value left, Value right, EvaluationBudget budget)
    {
        if (operation is TokenKind.Equal or TokenKind.NotEqual)
            return Value.From(AreEqual(left, right, budget) == (operation == TokenKind.Equal));

        return operation switch
        {
            TokenKind.Less => Value.From(Compare(left, right) < 0),
            TokenKind.LessOrEqual => Value.From(Compare(left, right) <= 0),
            TokenKind.Greater => Value.From(Compare(left, right) > 0),
            TokenKind.GreaterOrEqual => Value.From(Compare(left, right) >= 0),
            _ => Arithmetic(operation, left, right)
        };
    }

    private static Value Arithmetic(TokenKind operation, Value left, Value right)
    {
        if (operation is TokenKind.Plus or TokenKind.Minus)
        {
            switch (left, right)
            {
                case (Value.DurationValue first, Value.DurationValue second):
                    return Value.From(operation == TokenKind.Plus ? first.Data + second.Data : first.Data - second.Data);
                case (Value.DateTimeValue date, Value.DurationValue duration):
                    return Value.From(operation == TokenKind.Plus ? date.Data + duration.Data : date.Data - duration.Data);
                case (Value.DurationValue duration, Value.DateTimeValue date) when operation == TokenKind.Plus:
                    return Value.From(date.Data + duration.Data);
                case (Value.DateTimeValue first, Value.DateTimeValue second) when operation == TokenKind.Minus:
                    return Value.From(first.Data - second.Data);
            }
        }

        if (operation != TokenKind.Divide && left is Value.IntegerValue x && right is Value.IntegerValue y)
        {
            return Value.From(operation switch
            {
                TokenKind.Plus => checked(x.Data + y.Data),
                TokenKind.Minus => checked(x.Data - y.Data),
                TokenKind.Multiply => checked(x.Data * y.Data),
                _ => throw new InvalidOperationException("Unknown arithmetic operator.")
            });
        }

        decimal a = RequireNumber(left);
        decimal b = RequireNumber(right);
        return Value.From(operation switch
        {
            TokenKind.Plus => a + b,
            TokenKind.Minus => a - b,
            TokenKind.Multiply => a * b,
            TokenKind.Divide => a / b,
            _ => throw new InvalidOperationException("Unknown arithmetic operator.")
        });
    }

    private static int Compare(Value left, Value right) => (left, right) switch
    {
        (Value.DateTimeValue a, Value.DateTimeValue b) => a.Data.CompareTo(b.Data),
        (Value.DurationValue a, Value.DurationValue b) => a.Data.CompareTo(b.Data),
        _ when IsNumber(left) && IsNumber(right) => RequireNumber(left).CompareTo(RequireNumber(right)),
        _ => throw new InvalidOperationException($"Cannot order {left.Kind} and {right.Kind} values.")
    };

    internal static bool AreEqual(Value left, Value right, EvaluationBudget budget)
    {
        if (ReferenceEquals(left, right))
            return true;
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new InvalidOperationException("The values are too deeply nested to compare.");

        switch (left, right)
        {
            case (Value.StringValue a, Value.StringValue b):
                if (a.Data.Length == b.Data.Length && !ReferenceEquals(a.Data, b.Data))
                    budget.ChargeSteps(a.Data.Length);
                return a.Data == b.Data;
            case (Value.ArrayValue a, Value.ArrayValue b):
                if (a.Data.Length != b.Data.Length)
                    return false;
                for (int index = 0; index < a.Data.Length; index++)
                {
                    budget.ChargeSteps();
                    if (!AreEqual(a.Data[index], b.Data[index], budget))
                        return false;
                }
                return true;
            case (Value.ObjectValue a, Value.ObjectValue b):
                if (a.Data.Count != b.Data.Count)
                    return false;
                foreach (var (key, value) in a.Data)
                {
                    budget.ChargeSteps((long)key.Length + 1);
                    if (!b.Data.TryGetValue(key, out Value? other) || !AreEqual(value, other, budget))
                        return false;
                }
                return true;
            default:
                return IsNumber(left) && IsNumber(right)
                    ? RequireNumber(left) == RequireNumber(right)
                    : left == right;
        }
    }
}
