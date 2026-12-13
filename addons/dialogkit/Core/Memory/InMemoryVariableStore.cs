using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>
/// Dictionary-backed <see cref="IVariableStore"/>. Values are normalized with <see cref="ParamBag.Normalize"/>
/// (integers become doubles); setting <c>null</c> removes the variable.
/// </summary>
public sealed class InMemoryVariableStore : IVariableStore
{
    private readonly Dictionary<VariableKey, object?> _values = new();

    /// <inheritdoc />
    public object? Get(VariableKey key) => _values.GetValueOrDefault(key);

    /// <inheritdoc />
    public void Set(VariableKey key, object? value)
    {
        var normalized = ParamBag.Normalize(value);
        if (normalized is null) _values.Remove(key);
        else _values[key] = normalized;
    }

    /// <summary>A copy of all stored variables, for inspection and save previews.</summary>
    public Dictionary<VariableKey, object?> Snapshot() => new(_values);
}
