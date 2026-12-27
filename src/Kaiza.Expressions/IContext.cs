namespace Kaiza.Expressions;

/// <summary>A context with local bindings and independently managed child scopes.</summary>
public interface IContext : IReadOnlyContext
{
    /// <summary>Sets a value in the current scope.</summary>
    void Set(string name, object? value);

    /// <summary>Removes a binding from the current scope and returns true if it existed locally.</summary>
    bool Remove(string name);

    /// <summary>Creates an empty child scope that can resolve identifiers through this context.</summary>
    IContext CreateScope();
}
