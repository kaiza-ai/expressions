using System.Collections.Immutable;

namespace Kaiza.Expressions;

/// <summary>A context with case-sensitive local bindings and an optional parent scope.</summary>
/// <remarks>
/// Independent child scopes can be evaluated concurrently while shared ancestors are stable.
/// Coordinate writes to a scope with reads and writes of that scope, including lookups from descendants.
/// </remarks>
public sealed class Context : IContext
{
    private ImmutableDictionary<string, Value> _values =
        ImmutableDictionary.Create<string, Value>(StringComparer.Ordinal, ReferenceEqualityComparer.Instance);
    private readonly IReadOnlyContext? _parent;

    public Context() { }

    /// <summary>Creates a root context with a snapshot of the supplied bindings.</summary>
    public Context(IReadOnlyDictionary<string, Value> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (name, value) in values)
            Set(name, value);
    }

    internal Context(IReadOnlyContext parent) => _parent = parent;

    /// <inheritdoc />
    public bool TryResolve(string name, out Value value)
    {
        IReadOnlyContext? scope = this;
        while (scope is Context current)
        {
            if (current._values.TryGetValue(name, out Value? local))
            {
                value = local;
                return true;
            }
            scope = current._parent;
        }

        if (scope is not null)
            return scope.TryResolve(name, out value);

        value = Value.Null;
        return false;
    }

    /// <inheritdoc />
    public void Set(string name, Value value) => _values = _values.SetItem(name, Value.RequireValue(value));

    /// <inheritdoc />
    public bool Remove(string name)
    {
        var updated = _values.Remove(name);
        if (ReferenceEquals(updated, _values))
            return false;
        _values = updated;
        return true;
    }

    /// <inheritdoc />
    public IContext CreateScope() => new Context(this);

    /// <inheritdoc />
    public void CommitScope(IContext scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (scope is not Context child || !ReferenceEquals(child._parent, this))
            throw new ArgumentException("The scope must be an immediate child of this context.", nameof(scope));

        _values = _values.SetItems(child._values);
    }

    /// <summary>Adds or replaces a property by storing an updated object in this scope.</summary>
    /// <remarks>The root binding and intermediate properties must exist and contain objects.</remarks>
    public void SetProperty(string name, IReadOnlyList<string> path, Value value)
    {
        ArgumentNullException.ThrowIfNull(path);
        Value.RequireValue(value);
        if (path.Count == 0)
            throw new ArgumentException("At least one property is required.", nameof(path));
        if (!TryResolve(name, out Value root))
            throw new KeyNotFoundException($"Unknown variable '{name}'.");

        var ancestors = new Value.ObjectValue[path.Count];
        Value current = root;
        for (int index = 0; index < path.Count; index++)
        {
            if (current is not Value.ObjectValue obj)
                throw new InvalidOperationException($"Cannot set property '{path[index]}' on a {current.Kind} value.");

            ancestors[index] = obj;
            if (index < path.Count - 1)
                current = ValueOperations.GetMember(obj, path[index]);
        }

        for (int index = path.Count - 1; index >= 0; index--)
            value = ancestors[index].Set(path[index], value);
        Set(name, value);
    }

    internal static IReadOnlyContext AdaptDictionary(IReadOnlyDictionary<string, Value> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new DictionaryContext(context);
    }

    private sealed class DictionaryContext(IReadOnlyDictionary<string, Value> values) : IReadOnlyContext
    {
        public bool TryResolve(string name, out Value value)
        {
            bool found = values.TryGetValue(name, out Value? result);
            value = found ? Value.RequireValue(result!) : Value.Null;
            return found;
        }
    }
}
