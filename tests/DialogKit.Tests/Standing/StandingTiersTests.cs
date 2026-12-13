using System;
using System.Collections.Generic;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Standing;

public class StandingTiersTests
{
    [Fact]
    public void DefaultTiersAreOrderedByMinValue()
    {
        var ids = new List<string>();
        var previous = double.NegativeInfinity;
        foreach (var tier in StandingTiers.Default)
        {
            Assert.True(tier.MinValue > previous || ids.Count == 0);
            previous = tier.MinValue;
            ids.Add(tier.Id);
        }
        Assert.Equal(new[] { "hostile", "unfriendly", "neutral", "friendly", "honored", "exalted" }, ids);
    }

    [Fact]
    public void DefaultTierNamesAreLocalized()
    {
        var friendly = Find("friendly");
        Assert.Equal("dialogkit.tier.friendly", friendly.Name.Key);
        Assert.Equal("Friendly", friendly.Name.Fallback);
    }

    [Theory]
    [InlineData(double.MinValue, "hostile")]
    [InlineData(-50, "unfriendly")]
    [InlineData(-10, "neutral")]
    [InlineData(10, "friendly")]
    [InlineData(50, "honored")]
    [InlineData(100, "exalted")]
    [InlineData(-50.0001, "hostile")]
    [InlineData(-10.0001, "unfriendly")]
    [InlineData(9.9999, "neutral")]
    [InlineData(10000, "exalted")]
    public void ResolvesExactBoundariesAndInBetweenValues(double value, string expected)
    {
        Assert.Equal(expected, StandingTiers.Resolve(StandingTiers.Default, value).Id);
    }

    [Fact]
    public void ValueBelowLowestCustomTierResolvesToLowestTier()
    {
        var tiers = new List<StandingTier>
        {
            new("low", 0, new LocalizedText("k.low", "Low")),
            new("high", 50, new LocalizedText("k.high", "High")),
        };
        Assert.Equal("low", StandingTiers.Resolve(tiers, -1000).Id);
        Assert.Equal("low", StandingTiers.Resolve(tiers, 0).Id);
        Assert.Equal("high", StandingTiers.Resolve(tiers, 50).Id);
    }

    [Fact]
    public void ResolveDoesNotDependOnListOrder()
    {
        var tiers = new List<StandingTier>
        {
            new("high", 50, LocalizedText.Empty),
            new("low", 0, LocalizedText.Empty),
        };
        Assert.Equal("high", StandingTiers.Resolve(tiers, 60).Id);
        Assert.Equal("low", StandingTiers.Resolve(tiers, 49).Id);
    }

    [Fact]
    public void ResolveWithoutTiersThrows()
    {
        Assert.Throws<ArgumentException>(() => StandingTiers.Resolve(Array.Empty<StandingTier>(), 0));
    }

    [Fact]
    public void IndexOfFindsTierOrMinusOne()
    {
        Assert.Equal(3, StandingTiers.IndexOf(StandingTiers.Default, "friendly"));
        Assert.Equal(-1, StandingTiers.IndexOf(StandingTiers.Default, "missing"));
    }

    private static StandingTier Find(string id)
    {
        foreach (var tier in StandingTiers.Default)
            if (tier.Id == id) return tier;
        throw new InvalidOperationException(id);
    }
}
