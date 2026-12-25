using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Kaiza.Expressions.Functions;

namespace Kaiza.Expressions;

/// <summary>Evaluates expressions against caller-provided values.</summary>
/// <remarks>
/// Built-in pipe functions are <c>len</c> for string length and <c>substr(start, length)</c>
/// for a substring. Both use UTF-16 code units. The substring start is zero-based.
/// <c>trim</c> removes surrounding whitespace. <c>upper</c> and <c>lower</c> use invariant casing.
/// <c>replace(old, new)</c> and <c>contains(value)</c> use case-sensitive ordinal matching.
/// Numeric pipes include <c>abs</c>, <c>floor</c>, <c>ceil</c>, and <c>round</c>.
/// <c>round</c> accepts 0 through 28 decimal places, defaults to zero places, and rounds midpoints to even.
/// Date pipes include <c>parseDate</c>, <c>formatDate(format)</c>, and <c>addDays(days)</c>.
/// Parsing and formatting use invariant culture. <c>parseDate</c> returns a <see cref="DateTimeOffset"/>,
/// accepts an optional exact format, and assumes UTC when the text has no offset.
/// <c>addDays</c> accepts signed whole days and preserves the input date type.
/// <c>count</c>, <c>first</c>, and <c>last</c> accept one-dimensional arrays and <see cref="IList"/> values.
/// <c>count</c> returns zero for an empty collection. <c>first</c> and <c>last</c> require at least one item.
/// <c>sum</c>, <c>min</c>, <c>max</c>, and <c>average</c> aggregate numeric arrays and lists as decimals.
/// <c>sum</c> returns zero for an empty collection. <c>min</c>, <c>max</c>, and <c>average</c> require at least one item.
/// </remarks>
public sealed class ExpressionEvaluator
{
    private readonly ConcurrentDictionary<string, Func<object?, IReadOnlyList<object?>, object?>> _functions =
        new(StringComparer.Ordinal);

    public ExpressionEvaluator()
    {
        StringFunctions.Register(this);
        MathFunctions.Register(this);
        DateFunctions.Register(this);
        CollectionFunctions.Register(this);
    }

    /// <summary>Registers a function on this evaluator under a case-sensitive name.</summary>
    /// <param name="name">An expression identifier that is not already registered.</param>
    /// <param name="function">
    /// Receives the piped value or the first argument of a direct call, followed by
    /// the evaluated additional arguments in order.
    /// </param>
    /// <exception cref="ArgumentException">The name is invalid or already registered.</exception>
    public void RegisterFunction(string name, Func<object?, IReadOnlyList<object?>, object?> function)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(function);

        if (!ExpressionLexer.IsIdentifier(name))
            throw new ArgumentException("A function name must be an expression identifier.", nameof(name));

        if (!_functions.TryAdd(name, function))
            throw new ArgumentException($"A function named '{name}' is already registered.", nameof(name));
    }

    /// <summary>
    /// Evaluates an expression using the supplied context for variable lookup.
    /// Numeric literals and arithmetic results are decimals, and comparisons return booleans.
    /// A bare variable returns its original context value.
    /// </summary>
    /// <remarks>
    /// String literals are enclosed in single or double quotes and support backslash escapes
    /// for quotes, backslash, newline, carriage return, and tab.
    /// Array literals contain comma-separated expressions in brackets. <c>[]</c> is an empty array.
    /// Dot notation follows dictionary keys and public readable instance properties from a context variable.
    /// Brackets index one-dimensional arrays and <see cref="IList"/> values using zero-based whole numbers.
    /// Pipes chain from left to right and bind more tightly than binary arithmetic and comparisons.
    /// A direct function call passes its input as the first argument.
    /// A pipe call may omit parentheses when it has no additional arguments.
    /// Logical operators require Boolean operands. The <c>&amp;&amp;</c> and <c>||</c> operators short-circuit.
    /// </remarks>
    /// <exception cref="FormatException">The expression has invalid syntax.</exception>
    /// <exception cref="KeyNotFoundException">A variable, member, or function name is unknown.</exception>
    /// <exception cref="InvalidOperationException">An operation has unsupported operands or nesting.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A collection index is out of bounds.</exception>
    public object? Evaluate(string expression, IReadOnlyDictionary<string, object?> context)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(context);

        return EvaluateExpression(expression, name => GetVariable(name, context));
    }

    /// <summary>
    /// Renders <c>{{ expression }}</c> placeholders, conditional blocks, and collection loops.
    /// </summary>
    /// <remarks>
    /// Conditions must return Boolean values. Conditional blocks may nest and include zero or more
    /// <c>{% elif condition %}</c> branches followed by an optional <c>{% else %}</c>.
    /// <c>{% for item in items %}</c> iterates over a non-string enumerable and scopes the item to the loop body.
    /// A loop's optional <c>{% else %}</c> branch renders when the collection is empty, in the enclosing scope.
    /// Inside a loop, <c>loop.index</c> starts at one, and <c>loop.first</c> and <c>loop.last</c>
    /// identify the first and last iterations of the innermost loop. The name <c>loop</c> is reserved as a loop variable.
    /// Values are formatted using invariant culture. A null result renders as empty text.
    /// </remarks>
    /// <exception cref="FormatException">A placeholder, block, or evaluated expression has invalid syntax.</exception>
    /// <exception cref="InvalidOperationException">A condition does not return a Boolean.</exception>
    public string EvaluateTemplate(string template, IReadOnlyDictionary<string, object?> context)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(context);

        return TemplateRenderer.Render(template, EvaluateExpression, name => GetVariable(name, context));
    }

    private object? EvaluateExpression(string expression, Func<string, object?> resolve)
    {
        ExpressionNode root = new ExpressionParser(expression).Parse();
        return EvaluateNode(root, resolve);
    }

    private static object? GetVariable(string name, IReadOnlyDictionary<string, object?> context) =>
        context.TryGetValue(name, out object? value)
            ? value
            : throw new KeyNotFoundException($"Unknown variable '{name}'.");

    private object? EvaluateNode(ExpressionNode node, Func<string, object?> resolve)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new InvalidOperationException("The expression is too deeply nested to evaluate.");

        return node switch
        {
            LiteralNode literal => literal.Value,
            ArrayLiteralNode array => EvaluateArrayLiteral(array, resolve),
            VariableNode variable => EvaluateVariable(variable, resolve),
            UnaryNode unary => EvaluateUnary(unary.Operator, EvaluateNode(unary.Operand, resolve)),
            BinaryNode binary => EvaluateBinary(binary, resolve),
            FunctionCallNode call => EvaluateFunctionCall(call, resolve),
            _ => throw new InvalidOperationException("Unknown expression node.")
        };
    }

    private object?[] EvaluateArrayLiteral(ArrayLiteralNode array, Func<string, object?> resolve)
    {
        var values = new object?[array.Elements.Count];
        for (int index = 0; index < values.Length; index++)
            values[index] = EvaluateNode(array.Elements[index], resolve);

        return values;
    }

    private object? EvaluateVariable(VariableNode variable, Func<string, object?> resolve)
    {
        object? value = resolve(variable.Name);

        foreach (ContextAccess access in variable.Path)
        {
            value = access switch
            {
                MemberAccess member => GetMember(value, member.Name),
                IndexAccess index => GetItem(value, EvaluateNode(index.Index, resolve)),
                _ => throw new InvalidOperationException("Unknown context access.")
            };
        }

        return value;
    }

    private static object? GetItem(object? target, object? index)
    {
        int count = target switch
        {
            Array { Rank: 1 } array => array.Length,
            Array => throw new InvalidOperationException("Bracket access requires a one-dimensional array."),
            IList list => list.Count,
            null => throw new InvalidOperationException("Cannot index a null value."),
            _ => throw new InvalidOperationException("Bracket access requires an array or list.")
        };

        decimal position = ExpressionNumbers.RequireNumber(index);
        if (decimal.Truncate(position) != position)
            throw new InvalidOperationException("A collection index must be a whole number.");
        if (position < 0 || position >= count)
            throw new ArgumentOutOfRangeException(nameof(index), index, "The collection index is out of bounds.");

        int offset = (int)position;
        return target is Array items
            ? items.GetValue(items.GetLowerBound(0) + offset)
            : ((IList)target)[offset];
    }

    private static object? GetMember(object? target, string name)
    {
        switch (target)
        {
            case null:
                throw new InvalidOperationException($"Cannot access member '{name}' on a null value.");
            case IReadOnlyDictionary<string, object?> readOnly:
                if (readOnly.TryGetValue(name, out object? readOnlyValue))
                    return readOnlyValue;
                break;
            case IDictionary<string, object?> dictionary:
                if (dictionary.TryGetValue(name, out object? value))
                    return value;
                break;
            case IDictionary dictionary:
                if (dictionary.Contains(name))
                    return dictionary[name];
                break;
            default:
                PropertyInfo? property = target.GetType().GetProperty(
                    name, BindingFlags.Instance | BindingFlags.Public,
                    binder: null, returnType: null, types: Type.EmptyTypes, modifiers: null);
                if (property?.GetMethod is { IsPublic: true })
                    return property.GetValue(target);
                break;
        }

        throw new KeyNotFoundException($"Unknown member '{name}'.");
    }

    private object? EvaluateFunctionCall(FunctionCallNode call, Func<string, object?> resolve)
    {
        if (!_functions.TryGetValue(call.Name, out var function))
            throw new KeyNotFoundException($"Unknown function '{call.Name}'.");

        object? input = EvaluateNode(call.Arguments[0], resolve);
        if (call.Arguments.Count == 1)
            return function(input, Array.Empty<object?>());

        var arguments = new object?[call.Arguments.Count - 1];
        for (int index = 0; index < arguments.Length; index++)
            arguments[index] = EvaluateNode(call.Arguments[index + 1], resolve);

        return function(input, arguments);
    }

    private static object EvaluateUnary(TokenKind operation, object? operand) => operation switch
    {
        TokenKind.Not => !RequireBoolean(operand),
        TokenKind.Plus => ExpressionNumbers.RequireNumber(operand),
        TokenKind.Minus => -ExpressionNumbers.RequireNumber(operand),
        _ => throw new InvalidOperationException("Unknown unary operator.")
    };

    private object EvaluateBinary(BinaryNode binary, Func<string, object?> resolve)
    {
        TokenKind operation = binary.Operator;
        object? left = EvaluateNode(binary.Left, resolve);
        if (operation == TokenKind.And)
            return RequireBoolean(left) && RequireBoolean(EvaluateNode(binary.Right, resolve));
        if (operation == TokenKind.Or)
            return RequireBoolean(left) || RequireBoolean(EvaluateNode(binary.Right, resolve));

        object? right = EvaluateNode(binary.Right, resolve);
        if (operation is TokenKind.Equal or TokenKind.NotEqual)
        {
            bool equal = ExpressionNumbers.IsNumber(left) && ExpressionNumbers.IsNumber(right)
                ? Convert.ToDecimal(left) == Convert.ToDecimal(right)
                : Equals(left, right);
            return operation == TokenKind.Equal ? equal : !equal;
        }

        decimal leftNumber = ExpressionNumbers.RequireNumber(left);
        decimal rightNumber = ExpressionNumbers.RequireNumber(right);
        return operation switch
        {
            TokenKind.Plus => leftNumber + rightNumber,
            TokenKind.Minus => leftNumber - rightNumber,
            TokenKind.Multiply => leftNumber * rightNumber,
            TokenKind.Divide => leftNumber / rightNumber,
            TokenKind.Less => leftNumber < rightNumber,
            TokenKind.LessOrEqual => leftNumber <= rightNumber,
            TokenKind.Greater => leftNumber > rightNumber,
            TokenKind.GreaterOrEqual => leftNumber >= rightNumber,
            _ => throw new InvalidOperationException("Unknown binary operator.")
        };
    }

    private static bool RequireBoolean(object? value) => value is bool boolean
        ? boolean
        : throw new InvalidOperationException("This operator requires Boolean operands.");
}
