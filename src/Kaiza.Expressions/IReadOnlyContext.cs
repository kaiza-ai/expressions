namespace Kaiza.Expressions;

/// <summary>Resolves identifiers for expression and template evaluation.</summary>
/// <remarks>Read-only access does not make stored objects immutable.</remarks>
public interface IReadOnlyContext
{
    /// <summary>Looks up an identifier and returns true if it is defined, including when its value is null.</summary>
    bool TryResolve(string name, out object? value);
}
