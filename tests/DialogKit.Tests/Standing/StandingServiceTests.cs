using System;
using System.Collections.Generic;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Standing;

public class StandingServiceTests
{
    private const string Player = "p1";

    private readonly InMemoryStandingStore _store = new();
    private readonly Dictionary<string, FactionDef> _factions = new();

    private StandingService Create(StandingOptions? options = null, IReadOnlyList<StandingTier>? tiers = null) =>
        new(_store, new WeightedStandingPolicy(), tiers ?? StandingTiers.Default, id => _factions.GetValueOrDefault(id), options);

    private void AddFaction(string id, params (string Other, double Weight)[] relations)
    {
        var map = new Dictionary<string, double>();
        foreach (var (other, weight) in relations) map[other] = weight;
        _factions[id] = new FactionDef { Id = id, Relations = map };
    }

    private static CharacterDef Character(string id, string? faction = null) =>
        new() { Id = id, FactionId = faction };

    [Fact]
    public void GetEffectiveUsesFactionOnlyWhenCharacterHasFaction()
    {
        var service = Create();
        _store.SetCharacter(Player, "bob", 10);
        _store.SetFaction(Player, "guild", 40);

        Assert.Equal(10.0, service.GetEffective(Player, Character("bob")));
        Assert.Equal(30.0, service.GetEffective(Player, Character("bob", "guild")));
    }

    [Fact]
    public void GetEffectiveIgnoresFactionStandingOfUnaffiliatedCharacter()
    {
        var service = Create();
        _store.SetCharacter(Player, "bob", 0);
        _store.SetFaction(Player, "guild", 100);

        Assert.Equal(0.0, service.GetEffective(Player, Character("bob", null)));
    }

    [Fact]
    public void GetTierUsesConfiguredTiers()
    {
        var service = Create();
        Assert.Equal("friendly", service.GetTier(10).Id);
        Assert.Equal("neutral", service.GetTier(9.99).Id);
    }

    [Fact]
    public void TiersAreSortedByMinValueWhenPassedUnordered()
    {
        var unordered = new List<StandingTier>
        {
            new("b", 50, LocalizedText.Empty),
            new("a", 0, LocalizedText.Empty),
        };
        var service = Create(tiers: unordered);
        Assert.Equal(new[] { "a", "b" }, Ids(service.Tiers));
        Assert.Equal("a", service.GetTier(-5).Id);
    }

    [Fact]
    public void EmptyTiersThrow()
    {
        Assert.Throws<ArgumentException>(() => Create(tiers: Array.Empty<StandingTier>()));
    }

    [Fact]
    public void ChangePersonalAccumulatesAndReadsBack()
    {
        var service = Create();
        service.ChangePersonal(Player, "bob", 5);
        service.ChangePersonal(Player, "bob", -2);
        Assert.Equal(3.0, service.GetPersonal(Player, "bob"));
    }

    [Fact]
    public void ChangePersonalIsClampedToOptions()
    {
        var service = Create(new StandingOptions { Min = -100, Max = 100 });
        service.ChangePersonal(Player, "bob", 150);
        Assert.Equal(100.0, service.GetPersonal(Player, "bob"));
        service.ChangePersonal(Player, "bob", -500);
        Assert.Equal(-100.0, service.GetPersonal(Player, "bob"));
    }

    [Fact]
    public void ChangeFactionWithoutSpilloverOnlyChangesThatFaction()
    {
        AddFaction("guild", ("ally", 1.0));
        var service = Create();
        service.ChangeFaction(Player, "guild", 10, spillover: false);
        Assert.Equal(10.0, service.GetFaction(Player, "guild"));
        Assert.Equal(0.0, service.GetFaction(Player, "ally"));
    }

    [Fact]
    public void SpilloverAppliesWeightedDeltaToRelatedFactions()
    {
        AddFaction("guild", ("ally", 0.5), ("rival", -1.0));
        var service = Create();
        service.ChangeFaction(Player, "guild", 20);
        Assert.Equal(20.0, service.GetFaction(Player, "guild"));
        Assert.Equal(10.0, service.GetFaction(Player, "ally"));
        Assert.Equal(-20.0, service.GetFaction(Player, "rival"));
    }

    [Fact]
    public void NegativeDeltaSpillsOverWithInvertedSignForRivals()
    {
        AddFaction("guild", ("ally", 0.5), ("rival", -1.0));
        var service = Create();
        service.ChangeFaction(Player, "guild", -20);
        Assert.Equal(-20.0, service.GetFaction(Player, "guild"));
        Assert.Equal(-10.0, service.GetFaction(Player, "ally"));
        Assert.Equal(20.0, service.GetFaction(Player, "rival"));
    }

    [Fact]
    public void SpilloverIsOneLevelOnly()
    {
        AddFaction("guild", ("ally", 1.0));
        AddFaction("ally", ("friend", 1.0));
        var service = Create();
        service.ChangeFaction(Player, "guild", 10);
        Assert.Equal(10.0, service.GetFaction(Player, "ally"));
        Assert.Equal(0.0, service.GetFaction(Player, "friend"));
    }

    [Fact]
    public void UnknownRelatedFactionIsStillChangedInStore()
    {
        AddFaction("guild", ("unregistered", 0.5));
        var service = Create();
        service.ChangeFaction(Player, "guild", 10);
        Assert.Equal(5.0, service.GetFaction(Player, "unregistered"));
    }

    [Fact]
    public void UnknownFactionHasNoSpillover()
    {
        var service = Create();
        service.ChangeFaction(Player, "nowhere", 10);
        Assert.Equal(10.0, service.GetFaction(Player, "nowhere"));
    }

    [Fact]
    public void SpilloverIsClampedPerFaction()
    {
        AddFaction("guild", ("ally", 1.0));
        var service = Create(new StandingOptions { Min = -100, Max = 100 });
        _store.SetFaction(Player, "ally", 95);
        service.ChangeFaction(Player, "guild", 50);
        Assert.Equal(100.0, service.GetFaction(Player, "ally"));
        Assert.Equal(50.0, service.GetFaction(Player, "guild"));
    }

    [Fact]
    public void OptionsWithMinAboveMaxThrow()
    {
        Assert.Throws<ArgumentException>(() => Create(new StandingOptions { Min = 10, Max = -10 }));
    }

    [Fact]
    public void DefaultOptionsDoNotClampTypicalValues()
    {
        var service = Create();
        service.ChangePersonal(Player, "bob", 1e12);
        Assert.Equal(1e12, service.GetPersonal(Player, "bob"));
    }

    private static string[] Ids(IReadOnlyList<StandingTier> tiers)
    {
        var ids = new string[tiers.Count];
        for (var i = 0; i < tiers.Count; i++) ids[i] = tiers[i].Id;
        return ids;
    }
}
