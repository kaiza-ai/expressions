namespace Kaiza.Expressions;

/// <summary>A zero-based range of UTF-16 code units in the original source.</summary>
public readonly record struct SourceSpan(int Start, int Length);

/// <summary>A syntax or input limit error with a one-based line and column.</summary>
public sealed record ValidationDiagnostic(string Message, int Line, int Column, SourceSpan Span);
