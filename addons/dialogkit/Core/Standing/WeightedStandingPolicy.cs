using System;

namespace DialogKit.Core;

/// <summary>
/// Default standing strategy: the effective value is <c>personal * personalWeight + faction * factionWeight</c>,
/// where a missing faction counts as zero.
/// </summary>
public sealed class WeightedStandingPolicy : IStandingPolicy
{
    private readonly double _personalWeight;
    private readonly double _factionWeight;

    /// <param name="personalWeight">Multiplier for the character's personal standing.</param>
    /// <param name="factionWeight">Multiplier for the faction standing.</param>
    public WeightedStandingPolicy(double personalWeight = 1.0, double factionWeight = 0.5)
    {
        _personalWeight = personalWeight;
        _factionWeight = factionWeight;
    }

    /// <inheritdoc />
    public double Effective(double personal, double? faction) =>
        personal * _personalWeight + (faction ?? 0) * _factionWeight;
}
