namespace Kaiza.Expressions;

/// <summary>Evaluates a built-in or custom expression function.</summary>
/// <param name="input">The piped value or the first argument of a direct call.</param>
/// <param name="arguments">The remaining evaluated arguments in order.</param>
/// <returns>The function result.</returns>
public delegate object? ExpressionFunction(object? input, IReadOnlyList<object?> arguments);
