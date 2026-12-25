namespace Kaiza.Expressions;

internal static class SourceValidation
{
    internal static IReadOnlyList<ValidationDiagnostic> Validate(
        string source, int maxInputLength, bool isTemplate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var errors = new List<(string Message, SourceSpan Span)>();

        void ValidateExpression(string expression, int offset)
        {
            try
            {
                new ExpressionParser(expression, cancellationToken).Parse();
            }
            catch (SourceSyntaxException error)
            {
                errors.Add((error.Detail, new SourceSpan(offset + error.Span.Start, error.Span.Length)));
            }
        }

        if (source.Length > maxInputLength)
        {
            errors.Add(($"Source exceeds MaxInputLength ({maxInputLength})",
                new SourceSpan(maxInputLength, source.Length - maxInputLength)));
        }
        else if (isTemplate)
        {
            try
            {
                TemplateRenderer.ValidateSyntax(source, cancellationToken, ValidateExpression);
            }
            catch (SourceSyntaxException error)
            {
                errors.Add((error.Detail, error.Span));
            }
        }
        else
        {
            ValidateExpression(source, 0);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (errors.Count == 0)
            return Array.Empty<ValidationDiagnostic>();

        var diagnostics = new ValidationDiagnostic[errors.Count];
        int position = 0;
        int line = 1;
        int lineStart = 0;
        int index = 0;
        foreach (var (message, span) in errors.OrderBy(error => error.Span.Start))
        {
            while (position < span.Start)
            {
                cancellationToken.ThrowIfCancellationRequested();
                char character = source[position++];
                if (character == '\n' || (character == '\r' && (position == source.Length || source[position] != '\n')))
                {
                    line++;
                    lineStart = position;
                }
            }

            diagnostics[index++] = new ValidationDiagnostic(message, line, span.Start - lineStart + 1, span);
        }

        return diagnostics;
    }
}
