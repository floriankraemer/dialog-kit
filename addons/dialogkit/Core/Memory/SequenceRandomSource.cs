using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>
/// <see cref="IRandomSource"/> that replays a fixed sequence of values in a loop.
/// Intended for tests and deterministic previews.
/// </summary>
public sealed class SequenceRandomSource : IRandomSource
{
    private readonly double[] _values;
    private int _next;

    /// <param name="values">Values in [0, 1), returned in order and then repeated from the start.</param>
    /// <exception cref="ArgumentException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside [0, 1).</exception>
    public SequenceRandomSource(IEnumerable<double> values)
    {
        _values = values?.ToArray() ?? throw new ArgumentNullException(nameof(values));
        if (_values.Length == 0) throw new ArgumentException("At least one value is required.", nameof(values));
        foreach (var v in _values)
            if (!(v >= 0 && v < 1)) throw new ArgumentOutOfRangeException(nameof(values), v, "Values must be in [0, 1).");
    }

    /// <inheritdoc />
    public double NextDouble()
    {
        var value = _values[_next];
        _next = (_next + 1) % _values.Length;
        return value;
    }
}
