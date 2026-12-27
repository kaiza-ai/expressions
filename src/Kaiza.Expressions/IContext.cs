namespace Kaiza.Expressions;

/// <summary>A context with local bindings and independently managed child scopes.</summary>
public interface IContext : IReadOnlyContext
{
    /// <summary>Sets a value in the current scope.</summary>
    void Set(string name, Value value);

    /// <summary>Adds or replaces a nested property in the current scope. All intermediate objects must exist.</summary>
    void SetProperty(string name, IReadOnlyList<string> path, Value value);

    /// <summary>Removes a binding from the current scope and returns true if it existed locally.</summary>
    bool Remove(string name);

    /// <summary>Creates an empty child scope that can resolve identifiers through this context.</summary>
    IContext CreateScope();
}
