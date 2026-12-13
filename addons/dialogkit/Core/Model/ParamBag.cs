using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DialogKit.Core;

/// <summary>
/// Immutable bag of named parameters used by conditions, effects, events, custom nodes and attributes.
/// Allowed values: <c>null</c>, <see cref="string"/>, <see cref="double"/>, <see cref="bool"/>,
/// <see cref="IReadOnlyList{T}"/> of values and <see cref="IReadOnlyDictionary{TKey,TValue}"/> of values.
/// Integers are normalized to <see cref="double"/> on construction so equality is stable after JSON round trips.
/// </summary>
public sealed class ParamBag : IReadOnlyDictionary<string, object?>, IEquatable<ParamBag>
{
    public static readonly ParamBag Empty = new(new Dictionary<string, object?>());

    private readonly IReadOnlyDictionary<string, object?> _values;

    public ParamBag(IEnumerable<KeyValuePair<string, object?>> values)
    {
        var d = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kv in values) d[kv.Key] = Normalize(kv.Value);
        _values = d;
    }

    public static ParamBag Of(params (string Key, object? Value)[] values) =>
        new(values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value)));

    /// <summary>Returns a copy with <paramref name="key"/> set to <paramref name="value"/>.</summary>
    public ParamBag With(string key, object? value)
    {
        var d = _values.ToDictionary(k => k.Key, k => k.Value);
        d[key] = value;
        return new ParamBag(d);
    }

    public string GetString(string key, string fallback = "") =>
        _values.TryGetValue(key, out var v) && v is not null ? Convert.ToString(v, CultureInfo.InvariantCulture) ?? fallback : fallback;

    public string? GetStringOrNull(string key) =>
        _values.TryGetValue(key, out var v) && v is not null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;

    public double GetDouble(string key, double fallback = 0) => _values.TryGetValue(key, out var v) ? v switch
    {
        double d => d,
        bool b => b ? 1 : 0,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) => p,
        _ => fallback,
    } : fallback;

    public int GetInt(string key, int fallback = 0) => (int)Math.Round(GetDouble(key, fallback));

    public bool GetBool(string key, bool fallback = false) => _values.TryGetValue(key, out var v) ? v switch
    {
        bool b => b,
        double d => d != 0,
        string s when bool.TryParse(s, out var p) => p,
        _ => fallback,
    } : fallback;

    public IReadOnlyList<object?> GetList(string key) =>
        _values.TryGetValue(key, out var v) && v is IReadOnlyList<object?> l ? l : Array.Empty<object?>();

    /// <summary>Normalizes a raw value into the allowed value set (numbers to double, collections to read-only copies).</summary>
    public static object? Normalize(object? v) => v switch
    {
        null => null,
        string or bool or double => v,
        ParamBag pb => pb,
        float or int or long or short or byte or sbyte or uint or ulong or ushort or decimal =>
            Convert.ToDouble(v, CultureInfo.InvariantCulture),
        IReadOnlyDictionary<string, object?> map => new ParamBag(map),
        IDictionary<string, object?> map => new ParamBag(map),
        IEnumerable e and not string => e.Cast<object?>().Select(Normalize).ToList().AsReadOnly(),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture),
    };

    public object? this[string key] => _values[key];
    public IEnumerable<string> Keys => _values.Keys;
    public IEnumerable<object?> Values => _values.Values;
    public int Count => _values.Count;
    public bool ContainsKey(string key) => _values.ContainsKey(key);
    public bool TryGetValue(string key, out object? value) => _values.TryGetValue(key, out value);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => _values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(ParamBag? other)
    {
        if (other is null || other.Count != Count) return false;
        foreach (var kv in _values)
            if (!other.TryGetValue(kv.Key, out var ov) || !ValueEquals(kv.Value, ov)) return false;
        return true;
    }

    private static bool ValueEquals(object? a, object? b) => (a, b) switch
    {
        (null, null) => true,
        (IReadOnlyList<object?> la, IReadOnlyList<object?> lb) => la.Count == lb.Count && la.Zip(lb).All(p => ValueEquals(p.First, p.Second)),
        _ => Equals(a, b),
    };

    public override bool Equals(object? obj) => obj is ParamBag pb && Equals(pb);
    public override int GetHashCode() => _values.Aggregate(Count, (h, kv) => HashCode.Combine(h, kv.Key));
    public override string ToString() => "{" + string.Join(", ", _values.Select(kv => $"{kv.Key}={kv.Value}")) + "}";
}
