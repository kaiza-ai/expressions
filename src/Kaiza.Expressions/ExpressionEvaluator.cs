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
/// <c>toNumber</c>, <c>toString</c>, and <c>toBoolean</c> explicitly convert values.
/// </remarks>
public sealed class ExpressionEvaluator
{
    internal delegate object? BudgetedFunction(object? input, IReadOnlyList<object?> arguments, EvaluationBudget budget);

    private readonly ConcurrentDictionary<string, BudgetedFunction> _functions =
        new(StringComparer.Ordinal);
    private readonly EvaluationLimits _limits;

    /// <summary>Creates an evaluator with the default resource limits.</summary>
    public ExpressionEvaluator() : this(new EvaluationLimits())
    {
    }

    /// <summary>Creates an evaluator with the supplied resource limits.</summary>
    public ExpressionEvaluator(EvaluationLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxInputLength, nameof(limits.MaxInputLength));
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxEvaluationSteps, nameof(limits.MaxEvaluationSteps));
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxLoopIterations, nameof(limits.MaxLoopIterations));
        ArgumentOutOfRangeException.ThrowIfNegative(limits.MaxTemplateOutputLength, nameof(limits.MaxTemplateOutputLength));
        _limits = limits;

        StringFunctions.Register(this);
        MathFunctions.Register(this);
        DateFunctions.Register(this);
        CollectionFunctions.Register(this);
        ConversionFunctions.Register(this);
    }

    /// <summary>Registers a function on this evaluator under a case-sensitive name.</summary>
    /// <param name="name">An expression identifier that is not already registered.</param>
    /// <param name="function">
    /// Receives the piped value or the first argument of a direct call, followed by
    /// the evaluated additional arguments in order.
    /// </param>
    /// <exception cref="ArgumentException">The name is invalid or already registered.</exception>
    public void RegisterFunction(string name, ExpressionFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        RegisterBudgetedFunction(name, (input, arguments, _) => function(input, arguments));
    }

    internal void RegisterBudgetedFunction(string name, BudgetedFunction function)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!ExpressionLexer.IsIdentifier(name))
            throw new ArgumentException("A function name must be an expression identifier.", nameof(name));

        if (!_functions.TryAdd(name, function))
            throw new ArgumentException($"A function named '{name}' is already registered.", nameof(name));
    }

    /// <summary>Checks expression syntax without resolving names or invoking functions.</summary>
    /// <returns>An empty list when the expression passes validation.</returns>
    public IReadOnlyList<ValidationDiagnostic> ValidateExpression(string expression,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return SourceValidation.Validate(expression, MaxInputLength, cancellationToken);
    }

    /// <summary>Parses expression syntax for repeated evaluation without resolving names or invoking functions.</summary>
    /// <exception cref="FormatException">The expression has invalid syntax.</exception>
    public ParsedExpression ParseExpression(string expression, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);

        CreateBudget(expression.Length, cancellationToken);
        ExpressionNode root = ParseExpressionSyntax(expression, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new ParsedExpression(root, expression.Length);
    }

    /// <summary>Evaluates parsed syntax against a dictionary of bindings.</summary>
    public object? EvaluateParsedExpression(ParsedExpression expression, IReadOnlyDictionary<string, object?> context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return EvaluateParsedExpression(expression, Context.AdaptDictionary(context), cancellationToken);
    }

    /// <summary>Evaluates parsed syntax using this evaluator's functions and limits.</summary>
    public object? EvaluateParsedExpression(ParsedExpression expression, IReadOnlyContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(context);

        EvaluationBudget budget = CreateBudget(expression.SourceLength, cancellationToken);
        return EvaluateExpressionRoot(expression.Root, context, budget);
    }

    /// <summary>
    /// Evaluates an expression using the supplied context for variable lookup.
    /// Numeric literals and arithmetic results are decimals, and comparisons return booleans.
    /// Ordered comparisons support numbers and compatible date values.
    /// A bare variable returns its original context value.
    /// </summary>
    /// <remarks>
    /// String literals are enclosed in single or double quotes and support backslash escapes
    /// for quotes, backslash, newline, carriage return, and tab.
    /// Array literals contain comma-separated expressions in brackets. <c>[]</c> is an empty array.
    /// Dot notation follows dictionary keys and public readable instance properties from a context variable.
    /// Null-safe member access (<c>?.</c>) returns null for the rest of a path if its receiver is null.
    /// Null coalescing (<c>??</c>) evaluates its right operand only when the left operand is null.
    /// Brackets index one-dimensional arrays and <see cref="IList"/> values using zero-based whole numbers.
    /// For dictionaries, the bracket expression must evaluate to a string key.
    /// Pipes chain from left to right and bind more tightly than binary arithmetic and comparisons.
    /// A direct function call passes its input as the first argument.
    /// A pipe call may omit parentheses when it has no additional arguments.
    /// Logical operators require Boolean operands. The <c>&amp;&amp;</c> and <c>||</c> operators short-circuit.
    /// </remarks>
    /// <exception cref="FormatException">The expression has invalid syntax.</exception>
    /// <exception cref="KeyNotFoundException">A variable, member, or function name is unknown.</exception>
    /// <exception cref="InvalidOperationException">An operation has unsupported operands or nesting.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A collection index is out of bounds.</exception>
    /// <exception cref="EvaluationLimitExceededException">Evaluation exceeded a configured limit.</exception>
    public object? Evaluate(string expression, IReadOnlyDictionary<string, object?> context) =>
        Evaluate(expression, context, CancellationToken.None);

    /// <summary>Evaluates an expression against a dictionary of bindings with cooperative cancellation.</summary>
    public object? Evaluate(string expression, IReadOnlyDictionary<string, object?> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return Evaluate(expression, Context.AdaptDictionary(context), cancellationToken);
    }

    /// <summary>Evaluates an expression with cooperative cancellation.</summary>
    /// <exception cref="EvaluationLimitExceededException">Evaluation exceeded a configured limit.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public object? Evaluate(string expression, IReadOnlyContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(context);

        EvaluationBudget budget = CreateBudget(expression.Length, cancellationToken);
        return EvaluateExpressionRoot(ParseExpressionSyntax(expression, cancellationToken), context, budget);
    }

    private static ExpressionNode ParseExpressionSyntax(string expression, CancellationToken cancellationToken)
    {
        try
        {
            return ParseSyntax(expression, cancellationToken);
        }
        catch (SourceSyntaxException error)
        {
            throw new FormatException(error.Message, error);
        }
    }

    private object? EvaluateExpressionRoot(ExpressionNode root, IReadOnlyContext context,
        EvaluationBudget budget)
    {
        object? result = EvaluateNode(root, context, budget);
        budget.CancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    internal int MaxInputLength => _limits.MaxInputLength;

    internal EvaluationBudget CreateBudget(int sourceLength, CancellationToken cancellationToken)
    {
        var budget = new EvaluationBudget(_limits, cancellationToken);
        budget.CheckInput(sourceLength);
        return budget;
    }

    internal static ExpressionNode ParseSyntax(string expression, CancellationToken cancellationToken) =>
        new ExpressionParser(expression, cancellationToken).Parse();

    private static object? GetVariable(string name, IReadOnlyContext context) =>
        context.TryResolve(name, out object? value)
            ? value
            : throw new KeyNotFoundException($"Unknown variable '{name}'.");

    internal object? EvaluateNode(ExpressionNode node, IReadOnlyContext context, EvaluationBudget budget)
    {
        budget.ChargeSteps();
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new InvalidOperationException("The expression is too deeply nested to evaluate.");

        return node switch
        {
            LiteralNode literal => literal.Value,
            ArrayLiteralNode array => EvaluateArrayLiteral(array, context, budget),
            VariableNode variable => EvaluateVariable(variable, context, budget),
            UnaryNode unary => EvaluateUnary(unary.Operator, EvaluateNode(unary.Operand, context, budget)),
            BinaryNode binary => EvaluateBinary(binary, context, budget),
            FunctionCallNode call => EvaluateFunctionCall(call, context, budget),
            _ => throw new InvalidOperationException("Unknown expression node.")
        };
    }

    private object?[] EvaluateArrayLiteral(ArrayLiteralNode array, IReadOnlyContext context, EvaluationBudget budget)
    {
        var values = new object?[array.Elements.Count];
        for (int index = 0; index < values.Length; index++)
            values[index] = EvaluateNode(array.Elements[index], context, budget);

        return values;
    }

    private object? EvaluateVariable(VariableNode variable, IReadOnlyContext context, EvaluationBudget budget)
    {
        object? value = GetVariable(variable.Name, context);

        foreach (ContextAccess access in variable.Path)
        {
            budget.ChargeSteps();
            if (value is null && access is MemberAccess { NullSafe: true })
                return null;

            value = access switch
            {
                MemberAccess member => GetMember(value, member.Name),
                IndexAccess index => GetItem(value, EvaluateNode(index.Index, context, budget)),
                _ => throw new InvalidOperationException("Unknown context access.")
            };
        }

        return value;
    }

    private static object? GetItem(object? target, object? index)
    {
        if (target is IReadOnlyDictionary<string, object?> or IDictionary<string, object?> or IDictionary)
        {
            if (index is not string key)
                throw new InvalidOperationException("A dictionary index must be a string key.");

            return GetMember(target, key);
        }

        int count = target switch
        {
            Array { Rank: 1 } array => array.Length,
            Array => throw new InvalidOperationException("Bracket access requires a one-dimensional array."),
            IList list => list.Count,
            null => throw new InvalidOperationException("Cannot index a null value."),
            _ => throw new InvalidOperationException("Bracket access requires an array, list, or dictionary.")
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

    private object? EvaluateFunctionCall(FunctionCallNode call, IReadOnlyContext context, EvaluationBudget budget)
    {
        if (!_functions.TryGetValue(call.Name, out var function))
            throw new KeyNotFoundException($"Unknown function '{call.Name}'.");

        object? input = EvaluateNode(call.Arguments[0], context, budget);
        object?[] arguments = call.Arguments.Count == 1 ? Array.Empty<object?>() : new object?[call.Arguments.Count - 1];
        for (int index = 0; index < arguments.Length; index++)
            arguments[index] = EvaluateNode(call.Arguments[index + 1], context, budget);

        budget.CancellationToken.ThrowIfCancellationRequested();
        object? result = function(input, arguments, budget);
        budget.CancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static object EvaluateUnary(TokenKind operation, object? operand) => operation switch
    {
        TokenKind.Not => !RequireBoolean(operand),
        TokenKind.Plus => ExpressionNumbers.RequireNumber(operand),
        TokenKind.Minus => -ExpressionNumbers.RequireNumber(operand),
        _ => throw new InvalidOperationException("Unknown unary operator.")
    };

    private object? EvaluateBinary(BinaryNode binary, IReadOnlyContext context, EvaluationBudget budget)
    {
        TokenKind operation = binary.Operator;
        object? left = EvaluateNode(binary.Left, context, budget);
        if (operation == TokenKind.Coalesce)
            return left ?? EvaluateNode(binary.Right, context, budget);

        if (operation == TokenKind.And)
            return RequireBoolean(left) && RequireBoolean(EvaluateNode(binary.Right, context, budget));
        if (operation == TokenKind.Or)
            return RequireBoolean(left) || RequireBoolean(EvaluateNode(binary.Right, context, budget));

        object? right = EvaluateNode(binary.Right, context, budget);
        if (operation is TokenKind.Equal or TokenKind.NotEqual)
        {
            if (left is string leftText && right is string rightText &&
                leftText.Length == rightText.Length && !ReferenceEquals(leftText, rightText))
            {
                budget.ChargeSteps(leftText.Length);
            }

            bool equal;
            if (CompareDates(left, right) is int dateComparison)
                equal = dateComparison == 0;
            else
                equal = ExpressionNumbers.IsNumber(left) && ExpressionNumbers.IsNumber(right)
                    ? Convert.ToDecimal(left) == Convert.ToDecimal(right)
                    : Equals(left, right);
            return operation == TokenKind.Equal ? equal : !equal;
        }

        if (operation is TokenKind.Less or TokenKind.LessOrEqual or TokenKind.Greater or TokenKind.GreaterOrEqual)
        {
            int comparison = CompareOrderedValues(left, right);
            return operation switch
            {
                TokenKind.Less => comparison < 0,
                TokenKind.LessOrEqual => comparison <= 0,
                TokenKind.Greater => comparison > 0,
                _ => comparison >= 0
            };
        }

        decimal leftNumber = ExpressionNumbers.RequireNumber(left);
        decimal rightNumber = ExpressionNumbers.RequireNumber(right);
        return operation switch
        {
            TokenKind.Plus => leftNumber + rightNumber,
            TokenKind.Minus => leftNumber - rightNumber,
            TokenKind.Multiply => leftNumber * rightNumber,
            TokenKind.Divide => leftNumber / rightNumber,
            _ => throw new InvalidOperationException("Unknown binary operator.")
        };
    }

    private static int CompareOrderedValues(object? left, object? right)
    {
        if (CompareDates(left, right) is int comparison)
            return comparison;

        if (left is DateOnly or DateTime or DateTimeOffset || right is DateOnly or DateTime or DateTimeOffset)
        {
            throw new InvalidOperationException(
                "Ordered date comparisons require the same date type or a UTC DateTime paired with a DateTimeOffset.");
        }

        return ExpressionNumbers.RequireNumber(left).CompareTo(ExpressionNumbers.RequireNumber(right));
    }

    private static int? CompareDates(object? left, object? right) => (left, right) switch
    {
        (DateOnly first, DateOnly second) => first.CompareTo(second),
        (DateTime first, DateTime second) => first.CompareTo(second),
        (DateTimeOffset first, DateTimeOffset second) => first.CompareTo(second),
        (DateTime { Kind: DateTimeKind.Utc } first, DateTimeOffset second) => first.CompareTo(second.UtcDateTime),
        (DateTimeOffset first, DateTime { Kind: DateTimeKind.Utc } second) => first.UtcDateTime.CompareTo(second),
        _ => null
    };

    private static bool RequireBoolean(object? value) => value is bool boolean
        ? boolean
        : throw new InvalidOperationException("This operator requires Boolean operands.");
}
