using System;
using System.Collections.Generic;
using System.Linq;

namespace DialogKit.Core;

/// <summary>The built-in standing bands and helpers to resolve a value against any band list.</summary>
public static class StandingTiers
{
    /// <summary>Hostile, unfriendly, neutral, friendly, honored and exalted, ordered by <see cref="StandingTier.MinValue"/>.</summary>
    public static readonly IReadOnlyList<StandingTier> Default = new[]
    {
        Tier("hostile", double.MinValue, "Hostile"),
        Tier("unfriendly", -50, "Unfriendly"),
        Tier("neutral", -10, "Neutral"),
        Tier("friendly", 10, "Friendly"),
        Tier("honored", 50, "Honored"),
        Tier("exalted", 100, "Exalted"),
    };

    /// <summary>
    /// The tier with the highest <see cref="StandingTier.MinValue"/> that is at most <paramref name="value"/>.
    /// Values below every tier resolve to the lowest tier.
    /// </summary>
    /// <exception cref="ArgumentException">The list is empty.</exception>
    public static StandingTier Resolve(IReadOnlyList<StandingTier> tiers, double value)
    {
        if (tiers.Count == 0) throw new ArgumentException("At least one standing tier is required.", nameof(tiers));

        StandingTier? best = null;
        StandingTier? lowest = null;
        foreach (var tier in tiers)
        {
            if (lowest is null || tier.MinValue < lowest.MinValue) lowest = tier;
            if (tier.MinValue <= value && (best is null || tier.MinValue > best.MinValue)) best = tier;
        }
        return best ?? lowest!;
    }

    /// <summary>Index of the tier with <paramref name="tierId"/> in <paramref name="tiers"/>, or -1.</summary>
    public static int IndexOf(IReadOnlyList<StandingTier> tiers, string tierId)
    {
        for (var i = 0; i < tiers.Count; i++)
            if (string.Equals(tiers[i].Id, tierId, StringComparison.Ordinal)) return i;
        return -1;
    }

    /// <summary>Tiers sorted ascending by MinValue, as a fresh list.</summary>
    internal static List<StandingTier> Sorted(IEnumerable<StandingTier> tiers) =>
        tiers.OrderBy(t => t.MinValue).ToList();

    private static StandingTier Tier(string id, double minValue, string english) =>
        new(id, minValue, new LocalizedText($"dialogkit.tier.{id}", english));
}
