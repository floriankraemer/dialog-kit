using System;
using DialogKit.Core;
using DialogKit.Tests.Rules.Fakes;
using Xunit;

namespace DialogKit.Tests.Rules;

public class BuiltinEffectTests
{
    private readonly TestWorld w = new();

    [Fact]
    public void AllEffectHandlersDescribeThemselves()
    {
        foreach (var e in w.Registry.Effects)
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Description), e.Type);
            Assert.NotEmpty(e.Schema.Params);
        }
    }

    [Fact]
    public void ChangeStandingDefaultsToContextCharacter()
    {
        w.Run("change_standing", ("delta", 5));
        Assert.Equal(new[] { "personal:p1:npc1:5" }, w.Standing.Calls);
    }

    [Fact]
    public void ChangeStandingExplicitCharacter()
    {
        w.Run("change_standing", ("id", "other"), ("delta", -2));
        Assert.Equal(new[] { "personal:p1:other:-2" }, w.Standing.Calls);
    }

    [Fact]
    public void ChangeStandingFactionDefaultsToCharacterFactionWithSpillover()
    {
        w.Run("change_standing", ("target", "faction"), ("delta", 3));
        w.Run("change_standing", ("target", "faction"), ("id", "f2"), ("delta", 1), ("spillover", false));
        Assert.Equal(new[] { "faction:p1:guild:3:True", "faction:p1:f2:1:False" }, w.Standing.Calls);
    }

    [Fact]
    public void ChangeStandingErrors()
    {
        Assert.Throws<DialogException>(() => w.Run("change_standing"));
        Assert.Throws<DialogException>(() => w.Run("change_standing", ("delta", 1), ("target", "moon")));
        var ctx = w.Context(withCharacter: false);
        Assert.Throws<DialogException>(() => new EffectRunner(w.Registry).Apply(
            new[] { new EffectDef("change_standing", ParamBag.Of(("delta", 1))) }, ctx));
    }

    [Fact]
    public void SetVarSetsValueInScope()
    {
        w.Run("set_var", ("scope", "player"), ("name", "gold"), ("value", 10));
        Assert.Equal(10.0, w.Variables.Values[new VariableKey(VariableScope.Player, "p1", "gold")]);
        w.Run("set_var", ("scope", "global"), ("name", "met"), ("value", true));
        Assert.Equal(true, w.Variables.Values[new VariableKey(VariableScope.Global, "", "met")]);
        w.Run("set_var", ("name", "d"), ("value", "x"));
        Assert.Equal("x", w.Variables.Values[new VariableKey(VariableScope.Dialog, "s1", "d")]);
    }

    [Fact]
    public void SetVarAddIsNumericWithMissingAsZero()
    {
        w.Run("set_var", ("scope", "player"), ("name", "n"), ("value", 2), ("op", "add"));
        w.Run("set_var", ("scope", "player"), ("name", "n"), ("value", 3), ("op", "add"));
        Assert.Equal(5.0, w.Variables.Values[new VariableKey(VariableScope.Player, "p1", "n")]);
    }

    [Fact]
    public void SetVarErrors()
    {
        Assert.Throws<DialogException>(() => w.Run("set_var", ("value", 1)));
        Assert.Throws<DialogException>(() => w.Run("set_var", ("name", "a"), ("value", 1), ("op", "mul")));
    }

    [Fact]
    public void QuestEffectsDelegate()
    {
        w.Run("quest_start", ("quest", "q1"));
        w.Run("quest_advance", ("quest", "q1"));
        w.Run("quest_advance", ("quest", "q1"), ("objective", "o1"));
        w.Run("quest_complete", ("quest", "q1"));
        w.Run("quest_fail", ("quest", "q2"));
        Assert.Equal(new[]
        {
            "start:p1:q1", "advance:p1:q1:", "advance:p1:q1:o1", "complete:p1:q1", "fail:p1:q2",
        }, w.Quests.Calls);
    }

    [Theory]
    [InlineData("quest_start")]
    [InlineData("quest_advance")]
    [InlineData("quest_complete")]
    [InlineData("quest_fail")]
    public void QuestEffectsRequireQuest(string type) => Assert.Throws<DialogException>(() => w.Run(type));

    [Fact]
    public void EmitEventPublishesWithContext()
    {
        w.Run("emit_event", ("name", "door.open"), ("payload", ParamBag.Of(("who", "p1"), ("n", 2))));
        var e = Assert.Single(w.Events.Published);
        Assert.Equal("door.open", e.Name);
        Assert.Equal("p1", e.Payload.GetString("who"));
        Assert.Equal(2, e.Payload.GetInt("n"));
        Assert.Equal(new DialogEventContext("s1", "p1", "npc1", "g1", "n1"), e.Context);
    }

    [Fact]
    public void EmitEventWithoutPayloadAndErrors()
    {
        w.Run("emit_event", ("name", "ping"));
        Assert.Empty(w.Events.Published[0].Payload);
        Assert.Throws<DialogException>(() => w.Run("emit_event"));
    }
}
