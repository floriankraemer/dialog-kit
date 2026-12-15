using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>
/// Dictionary-backed <see cref="IVariableStore"/>. Values are normalized with <see cref="ParamBag.Normalize"/>
/// (integers become doubles); setting <c>null</c> removes the variable.
/// </summary>
public sealed class InMemoryVariableStore : IVariableStore, IExportableState<VariableSaveData>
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

    /// <summary>Exports variables with bool, double or string values. Other values (lists, objects) cannot be saved and are left out.</summary>
    public VariableSaveData ExportState() => new(
        _values.Where(kv => SaveValues.IsSupported(kv.Value))
            .OrderBy(kv => kv.Key.Scope).ThenBy(kv => kv.Key.Owner, StringComparer.Ordinal).ThenBy(kv => kv.Key.Name, StringComparer.Ordinal)
            .Select(kv => new VariableEntry(kv.Key.Scope, kv.Key.Owner, kv.Key.Name, kv.Value)).ToList());

    /// <inheritdoc />
    /// <exception cref="ArgumentException">An entry has a value other than null, bool, long, double or string; nothing is changed.</exception>
    public void ImportState(VariableSaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var staged = data.Entries
            .Select(e => (Key: new VariableKey(e.Scope, e.Owner, e.Name),
                Value: SaveValues.Normalize(e.Value, $"Variable {e.Scope}/{e.Owner}/{e.Name}")))
            .ToList();
        _values.Clear();
        foreach (var (key, value) in staged) Set(key, value);
    }
}
