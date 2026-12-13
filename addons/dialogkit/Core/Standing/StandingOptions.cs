using System;

namespace DialogKit.Core;

/// <summary>Bounds for standing values. Every change is clamped into [Min, Max].</summary>
public sealed record StandingOptions
{
    public double Min { get; init; } = double.MinValue;
    public double Max { get; init; } = double.MaxValue;
}
