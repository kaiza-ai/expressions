namespace Kaiza.Expressions;

/// <summary>A context with case-sensitive local bindings and an optional parent scope.</summary>
/// <remarks>
/// Independent child scopes can be evaluated concurrently while shared ancestors are stable.
/// Coordinate writes to any scope with reads and writes of that scope, including lookups from descendants.
/// Callers are responsible for safe concurrent access to stored objects.
/// </remarks>
public sealed class Context : IContext
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    private readonly IReadOnlyContext? _parent;

    /// <summary>Creates an empty root context.</summary>
    public Context()
    {
    }

    /// <summary>Creates a root context with a shallow copy of the supplied bindings.</summary>
    public Context(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (name, value) in values)
            _values.Add(name, value);
    }

    internal Context(IReadOnlyContext parent) => _parent = parent;

    /// <inheritdoc />
    public bool TryResolve(string name, out object? value)
    {
        IReadOnlyContext? scope = this;
        while (scope is Context current)
        {
            if (current._values.TryGetValue(name, out value))
                return true;

            scope = current._parent;
        }

        if (scope is not null)
            return scope.TryResolve(name, out value);

        value = null;
        return false;
    }

    /// <inheritdoc />
    public void Set(string name, object? value) => _values[name] = value;

    /// <inheritdoc />
    public bool Remove(string name) => _values.Remove(name);

    /// <inheritdoc />
    public IContext CreateScope() => new Context(this);

    internal static IReadOnlyContext AdaptDictionary(IReadOnlyDictionary<string, object?> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new DictionaryContext(context);
    }

    private sealed class DictionaryContext(IReadOnlyDictionary<string, object?> values) : IReadOnlyContext
    {
        public bool TryResolve(string name, out object? value) => values.TryGetValue(name, out value);
    }
}
