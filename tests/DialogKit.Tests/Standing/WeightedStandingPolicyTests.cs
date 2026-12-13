using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Standing;

public class WeightedStandingPolicyTests
{
    [Fact]
    public void DefaultWeightsAddHalfFactionStanding()
    {
        var policy = new WeightedStandingPolicy();
        Assert.Equal(12.0, policy.Effective(10, 4));
    }

    [Fact]
    public void MissingFactionCountsAsZero()
    {
        var policy = new WeightedStandingPolicy();
        Assert.Equal(10.0, policy.Effective(10, null));
    }

    [Fact]
    public void CustomWeightsScaleBothParts()
    {
        var policy = new WeightedStandingPolicy(personalWeight: 2.0, factionWeight: -1.0);
        Assert.Equal(20.0 - 4.0, policy.Effective(10, 4));
        Assert.Equal(20.0, policy.Effective(10, null));
    }

    [Fact]
    public void NegativeFactionStandingLowersEffectiveValue()
    {
        var policy = new WeightedStandingPolicy();
        Assert.Equal(10.0 - 10.0, policy.Effective(10, -20));
    }
}
