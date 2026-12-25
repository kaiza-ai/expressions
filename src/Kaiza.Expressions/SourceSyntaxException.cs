namespace Kaiza.Expressions;

internal sealed class SourceSyntaxException(string detail, int start, int length)
    : FormatException($"{detail} at position {start}.")
{
    internal string Detail { get; } = detail;

    internal SourceSpan Span { get; } = new(start, length);
}
