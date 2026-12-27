namespace Kaiza.Expressions;

/// <summary>Resolves identifiers for expression and template evaluation.</summary>
public interface IReadOnlyContext
{
    /// <summary>Looks up an identifier and returns true if it is defined, including when its value is <see cref="Value.Null"/>.</summary>
    bool TryResolve(string name, out Value value);
}
