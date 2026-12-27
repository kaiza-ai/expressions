using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using BuiltInFunctions = Kaiza.Expressions.Functions.Functions;

namespace Kaiza.Expressions;

/// <summary>Evaluates expressions against caller-provided values.</summary>
/// <remarks>
/// Built-in pipe functions are <c>len</c> for string length and <c>substr(start, length)</c>
/// for a substring. Both use UTF-16 code units. The substring start is zero-based.
/// <c>trim</c> removes surrounding whitespace. <c>upper</c> and <c>lower</c> use invariant casing.
/// String matching in <c>replace</c>, <c>contains</c>, <c>split</c>, <c>startsWith</c>, and
/// <c>endsWith</c> is case-sensitive and ordinal. <c>join(separator)</c> joins an array of strings.
/// Numeric pipes include <c>abs</c>, <c>floor</c>, <c>ceil</c>, and <c>round</c>.
/// <c>round</c> accepts 0 through 28 decimal places, defaults to zero places, and rounds midpoints to even.
/// <c>formatNumber(format)</c> formats an integer or decimal using an invariant .NET numeric format.
/// Date pipes include <c>parseDate</c>, <c>formatDate(format)</c>, <c>addDays(days)</c>, and <c>addDuration(duration)</c>.
/// Parsing and formatting use invariant culture. <c>parseDate</c> returns a <see cref="Value.DateTimeValue"/>,
/// accepts an optional exact format, and assumes UTC when the text has no offset.
/// <c>addDays</c> accepts signed whole days and preserves the input offset.
/// <c>addDuration</c> adds a Duration value or invariant duration text to a date and preserves the input offset.
/// <c>parseDuration</c> parses invariant .NET time interval text into a <see cref="Value.DurationValue"/>.
/// <c>totalDays</c>, <c>totalHours</c>, <c>totalMinutes</c>, and <c>totalSeconds</c> convert a duration to decimal units.
/// <c>count</c> accepts arrays and objects. <c>first</c> and <c>last</c> accept arrays.
/// Array <c>contains(value)</c> uses expression equality. <c>keys</c> returns an object's keys in unspecified order.
/// <c>count</c> returns zero for an empty collection. <c>first</c> and <c>last</c> require at least one item.
/// <c>sum</c>, <c>min</c>, <c>max</c>, and <c>average</c> aggregate numeric arrays as decimals.
/// <c>sum</c> returns zero for an empty collection. <c>min</c>, <c>max</c>, and <c>average</c> require at least one item.
/// <c>get(key)</c> returns the object property or null for a missing key.
/// <c>hasKey(key)</c> checks whether the object has the key, including when its value is null.
/// <c>toNumber</c>, <c>toString</c>, and <c>toBoolean</c> explicitly convert values.
/// </remarks>
public sealed class ExpressionEvaluator
{
    internal delegate Value BudgetedFunction(Value input, IReadOnlyList<Value> arguments, EvaluationBudget budget);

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

        BuiltInFunctions.Register(this);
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
    public Value EvaluateParsedExpression(ParsedExpression expression, IReadOnlyDictionary<string, Value> context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return EvaluateParsedExpression(expression, Context.AdaptDictionary(context), cancellationToken);
    }

    /// <summary>Evaluates parsed syntax using this evaluator's functions and limits.</summary>
    public Value EvaluateParsedExpression(ParsedExpression expression, IReadOnlyContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(context);

        EvaluationBudget budget = CreateBudget(expression.SourceLength, cancellationToken);
        return EvaluateExpressionRoot(expression.Root, context, budget);
    }

    /// <summary>
    /// Evaluates an expression using the supplied context for variable lookup.
    /// Whole-number literals use Integer when in range. Comparisons return Boolean values.
    /// Ordered comparisons support numbers, dates, and durations.
    /// A bare variable returns its original context value.
    /// </summary>
    /// <remarks>
    /// String literals are enclosed in single or double quotes and support backslash escapes
    /// for quotes, backslash, newline, carriage return, and tab.
    /// Array literals contain comma-separated expressions in brackets. <c>[]</c> is an empty array.
    /// Object literals contain comma-separated key and expression pairs in braces. <c>{}</c> is an empty object.
    /// Dot notation follows object properties from an expression result.
    /// Null-safe member access (<c>?.</c>) returns null for the rest of a path if its receiver is null.
    /// Null coalescing (<c>??</c>) evaluates its right operand only when the left operand is null.
    /// Brackets index arrays using zero-based whole numbers.
    /// For objects, the bracket expression must evaluate to a string key.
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
    public Value Evaluate(string expression, IReadOnlyDictionary<string, Value> context) =>
        Evaluate(expression, context, CancellationToken.None);

    /// <summary>Evaluates an expression against a dictionary of bindings with cooperative cancellation.</summary>
    public Value Evaluate(string expression, IReadOnlyDictionary<string, Value> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return Evaluate(expression, Context.AdaptDictionary(context), cancellationToken);
    }

    /// <summary>Evaluates an expression with cooperative cancellation.</summary>
    /// <exception cref="EvaluationLimitExceededException">Evaluation exceeded a configured limit.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Value Evaluate(string expression, IReadOnlyContext context,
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

    private Value EvaluateExpressionRoot(ExpressionNode root, IReadOnlyContext context,
        EvaluationBudget budget)
    {
        Value result = EvaluateNode(root, context, budget);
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

    private static Value GetVariable(string name, IReadOnlyContext context) =>
        context.TryResolve(name, out Value value)
            ? Value.RequireValue(value)
            : throw new KeyNotFoundException($"Unknown variable '{name}'.");

    internal Value EvaluateNode(ExpressionNode node, IReadOnlyContext context, EvaluationBudget budget)
    {
        // An access path charges for its receiver and each evaluated segment.
        if (node is not AccessPathNode)
            budget.ChargeSteps();
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new InvalidOperationException("The expression is too deeply nested to evaluate.");

        return node switch
        {
            LiteralNode literal => literal.Value,
            ArrayLiteralNode array => EvaluateArrayLiteral(array, context, budget),
            ObjectLiteralNode obj => EvaluateObjectLiteral(obj, context, budget),
            VariableNode variable => GetVariable(variable.Name, context),
            AccessPathNode path => EvaluateAccessPath(path, context, budget),
            UnaryNode unary => ValueOperations.Unary(unary.Operator, EvaluateNode(unary.Operand, context, budget)),
            BinaryNode binary => EvaluateBinary(binary, context, budget),
            FunctionCallNode call => EvaluateFunctionCall(call, context, budget),
            _ => throw new InvalidOperationException("Unknown expression node.")
        };
    }

    private Value EvaluateArrayLiteral(ArrayLiteralNode array, IReadOnlyContext context, EvaluationBudget budget)
    {
        var values = ImmutableArray.CreateBuilder<Value>(array.Elements.Count);
        foreach (ExpressionNode element in array.Elements)
            values.Add(EvaluateNode(element, context, budget));

        return new Value.ArrayValue(values.MoveToImmutable());
    }

    private Value EvaluateObjectLiteral(ObjectLiteralNode obj, IReadOnlyContext context, EvaluationBudget budget) =>
        Value.Object(obj.Properties.Select(property =>
        {
            budget.ChargeSteps(property.Name.Length);
            return KeyValuePair.Create(property.Name, EvaluateNode(property.Value, context, budget));
        }));

    private Value EvaluateAccessPath(AccessPathNode path, IReadOnlyContext context, EvaluationBudget budget)
    {
        Value value = EvaluateNode(path.Receiver, context, budget);

        foreach (AccessSegment access in path.Segments)
        {
            budget.ChargeSteps();
            if (value.Kind == ValueKind.Null && access is MemberAccess { NullSafe: true })
                return Value.Null;

            value = access switch
            {
                MemberAccess member => ValueOperations.GetMember(value, member.Name),
                IndexAccess index => ValueOperations.GetItem(value, EvaluateNode(index.Index, context, budget)),
                _ => throw new InvalidOperationException("Unknown path access.")
            };
        }

        return value;
    }

    private Value EvaluateFunctionCall(FunctionCallNode call, IReadOnlyContext context, EvaluationBudget budget)
    {
        if (!_functions.TryGetValue(call.Name, out var function))
            throw new KeyNotFoundException($"Unknown function '{call.Name}'.");

        Value input = EvaluateNode(call.Arguments[0], context, budget);
        Value[] arguments = call.Arguments.Count == 1 ? Array.Empty<Value>() : new Value[call.Arguments.Count - 1];
        for (int index = 0; index < arguments.Length; index++)
            arguments[index] = EvaluateNode(call.Arguments[index + 1], context, budget);

        budget.CancellationToken.ThrowIfCancellationRequested();
        Value result = function(input, arguments, budget);
        budget.CancellationToken.ThrowIfCancellationRequested();
        return result ?? throw new InvalidOperationException($"Function '{call.Name}' returned a CLR null. Return Value.Null instead.");
    }

    private Value EvaluateBinary(BinaryNode binary, IReadOnlyContext context, EvaluationBudget budget)
    {
        Value left = EvaluateNode(binary.Left, context, budget);
        return binary.Operator switch
        {
            TokenKind.Coalesce => left.Kind == ValueKind.Null ? EvaluateNode(binary.Right, context, budget) : left,
            TokenKind.And => Value.From(ValueOperations.RequireBoolean(left) &&
                ValueOperations.RequireBoolean(EvaluateNode(binary.Right, context, budget))),
            TokenKind.Or => Value.From(ValueOperations.RequireBoolean(left) ||
                ValueOperations.RequireBoolean(EvaluateNode(binary.Right, context, budget))),
            _ => ValueOperations.Binary(binary.Operator, left, EvaluateNode(binary.Right, context, budget), budget)
        };
    }
}
