using System;
using DialogKit.Core;
using DialogKit.Tests.Rules.Fakes;
using Xunit;

namespace DialogKit.Tests.Rules;

public class BuiltinConditionTests
{
    private readonly TestWorld w = new();

    [Fact]
    public void AllConditionHandlersDescribeThemselves()
    {
        foreach (var c in w.Registry.Conditions)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Description), c.Type);
            Assert.NotEmpty(c.Schema.Params);
        }
    }

    // standing
    [Fact]
    public void StandingDefaultsToEffectiveOfContextCharacterAtLeast()
    {
        w.Standing.Personal[("p1", "npc1")] = 4;
        w.Standing.Faction[("p1", "guild")] = 6;
        Assert.True(w.Eval("standing", ("value", 10)));
        Assert.False(w.Eval("standing", ("value", 11)));
    }

    [Fact]
    public void StandingPersonalModeIgnoresFaction()
    {
        w.Standing.Personal[("p1", "npc1")] = 4;
        w.Standing.Faction[("p1", "guild")] = 6;
        Assert.False(w.Eval("standing", ("value", 10), ("mode", "personal")));
        Assert.True(w.Eval("standing", ("value", 4), ("mode", "personal"), ("op", "==")));
    }

    [Fact]
    public void StandingWithExplicitCharacterIdUsesContentLookup()
    {
        w.Content.CharacterMap["other"] = new CharacterDef { Id = "other" };
        w.Standing.Personal[("p1", "other")] = 7;
        Assert.True(w.Eval("standing", ("id", "other"), ("value", 7), ("op", "==")));
        Assert.Throws<DialogException>(() => w.Eval("standing", ("id", "ghost"), ("value", 1)));
    }

    [Fact]
    public void StandingFactionTargetDefaultsToCharacterFaction()
    {
        w.Standing.Faction[("p1", "guild")] = -3;
        Assert.True(w.Eval("standing", ("target", "faction"), ("value", 0), ("op", "<")));
        w.Standing.Faction[("p1", "other")] = 9;
        Assert.True(w.Eval("standing", ("target", "faction"), ("id", "other"), ("value", 9), ("op", ">=")));
    }

    [Fact]
    public void StandingErrors()
    {
        Assert.Throws<DialogException>(() => w.Eval("standing"));
        var ctx = w.Context(withCharacter: false);
        var ev = new ConditionEvaluator(w.Registry);
        Assert.Throws<DialogException>(() => ev.Evaluate(new LeafCondition("standing", ParamBag.Of(("value", 1))), ctx));
        var loner = w.Context(character: new CharacterDef { Id = "solo" });
        Assert.Throws<DialogException>(() => ev.Evaluate(new LeafCondition("standing", ParamBag.Of(("value", 1), ("target", "faction"))), loner));
        Assert.Throws<DialogException>(() => w.Eval("standing", ("value", 1), ("target", "moon")));
        Assert.Throws<DialogException>(() => w.Eval("standing", ("value", 1), ("mode", "weird")));
    }

    // standing_tier
    [Fact]
    public void StandingTierComparesTierIndex()
    {
        w.Standing.Personal[("p1", "npc1")] = 12; // friendly, index 2
        Assert.True(w.Eval("standing_tier", ("tier", "friendly")));
        Assert.True(w.Eval("standing_tier", ("tier", "neutral")));
        Assert.True(w.Eval("standing_tier", ("tier", "friendly"), ("op", "==")));
        Assert.False(w.Eval("standing_tier", ("tier", "neutral"), ("op", "==")));
        Assert.True(w.Eval("standing_tier", ("tier", "friendly"), ("op", "<=")));
    }

    [Fact]
    public void StandingTierLowStanding()
    {
        w.Standing.Personal[("p1", "npc1")] = -50;
        Assert.False(w.Eval("standing_tier", ("tier", "neutral")));
        Assert.True(w.Eval("standing_tier", ("tier", "neutral"), ("op", "<=")));
    }

    [Fact]
    public void StandingTierErrors()
    {
        Assert.Throws<DialogException>(() => w.Eval("standing_tier"));
        Assert.Throws<DialogException>(() => w.Eval("standing_tier", ("tier", "nope")));
        Assert.Throws<DialogException>(() => w.Eval("standing_tier", ("tier", "friendly"), ("op", ">")));
    }

    // faction_member
    [Fact]
    public void FactionMemberDefaultsToContextCharacter()
    {
        Assert.True(w.Eval("faction_member", ("faction", "guild")));
        Assert.False(w.Eval("faction_member", ("faction", "thieves")));
    }

    [Fact]
    public void FactionMemberWithExplicitCharacter()
    {
        w.Content.CharacterMap["x"] = new CharacterDef { Id = "x", FactionId = "thieves" };
        Assert.True(w.Eval("faction_member", ("faction", "thieves"), ("character", "x")));
        w.Content.CharacterMap["y"] = new CharacterDef { Id = "y" };
        Assert.False(w.Eval("faction_member", ("faction", "thieves"), ("character", "y")));
        Assert.Throws<DialogException>(() => w.Eval("faction_member", ("faction", "a"), ("character", "ghost")));
        Assert.Throws<DialogException>(() => w.Eval("faction_member"));
    }

    // quest_state
    [Theory]
    [InlineData("not_started", QuestState.NotStarted)]
    [InlineData("active", QuestState.Active)]
    [InlineData("completed", QuestState.Completed)]
    [InlineData("failed", QuestState.Failed)]
    public void QuestStateMatches(string text, QuestState state)
    {
        w.Quests.States["q1"] = state;
        Assert.True(w.Eval("quest_state", ("quest", "q1"), ("state", text)));
    }

    [Fact]
    public void QuestStateMismatchAndErrors()
    {
        w.Quests.States["q1"] = QuestState.Active;
        Assert.False(w.Eval("quest_state", ("quest", "q1"), ("state", "failed")));
        Assert.Throws<DialogException>(() => w.Eval("quest_state", ("quest", "q1")));
        Assert.Throws<DialogException>(() => w.Eval("quest_state", ("state", "active")));
        Assert.Throws<DialogException>(() => w.Eval("quest_state", ("quest", "q1"), ("state", "bogus")));
    }

    // quest_objective
    [Fact]
    public void QuestObjectiveDefaultsToComplete()
    {
        w.Quests.Objectives.Add("q1/o1");
        Assert.True(w.Eval("quest_objective", ("quest", "q1"), ("objective", "o1")));
        Assert.False(w.Eval("quest_objective", ("quest", "q1"), ("objective", "o2")));
        Assert.True(w.Eval("quest_objective", ("quest", "q1"), ("objective", "o2"), ("complete", false)));
        Assert.False(w.Eval("quest_objective", ("quest", "q1"), ("objective", "o1"), ("complete", false)));
        Assert.Throws<DialogException>(() => w.Eval("quest_objective", ("quest", "q1")));
    }

    // var / flag
    [Fact]
    public void VarComparesStoredValue()
    {
        w.Variables.Values[new VariableKey(VariableScope.Player, "p1", "gold")] = 50.0;
        Assert.True(w.Eval("var", ("scope", "player"), ("name", "gold"), ("op", ">="), ("value", 50)));
        Assert.False(w.Eval("var", ("scope", "player"), ("name", "gold"), ("op", ">"), ("value", 50)));
        Assert.True(w.Eval("var", ("scope", "player"), ("name", "gold"), ("value", 50)));
    }

    [Fact]
    public void VarMissingIsNullAndDefaultScopeIsDialog()
    {
        Assert.True(w.Eval("var", ("scope", "global"), ("name", "nothing"), ("value", null)));
        Assert.False(w.Eval("var", ("scope", "global"), ("name", "nothing"), ("value", 0)));
        w.Variables.Values[new VariableKey(VariableScope.Dialog, "s1", "d")] = "x";
        Assert.True(w.Eval("var", ("name", "d"), ("value", "x")));
        Assert.Throws<DialogException>(() => w.Eval("var", ("value", 1)));
    }

    [Fact]
    public void VarUsesCharacterOwner()
    {
        w.Variables.Values[new VariableKey(VariableScope.Character, "p1/npc1", "k")] = true;
        Assert.True(w.Eval("var", ("scope", "character"), ("name", "k"), ("value", true)));
    }

    [Fact]
    public void FlagIsTruthy()
    {
        w.Variables.Values[new VariableKey(VariableScope.Global, "", "met")] = true;
        w.Variables.Values[new VariableKey(VariableScope.Global, "", "zero")] = 0.0;
        Assert.True(w.Eval("flag", ("scope", "global"), ("name", "met")));
        Assert.False(w.Eval("flag", ("scope", "global"), ("name", "zero")));
        Assert.False(w.Eval("flag", ("scope", "global"), ("name", "unset")));
        Assert.Throws<DialogException>(() => w.Eval("flag", ("scope", "global")));
    }

    // visited / option_chosen
    [Fact]
    public void VisitedUsesCurrentGraphByDefaultAndMinOne()
    {
        Assert.False(w.Eval("visited", ("node", "n5")));
        w.Visits.RecordVisit("p1", "g1", "n5");
        Assert.True(w.Eval("visited", ("node", "n5")));
        Assert.False(w.Eval("visited", ("node", "n5"), ("min", 2)));
        w.Visits.RecordVisit("p1", "g1", "n5");
        Assert.True(w.Eval("visited", ("node", "n5"), ("min", 2)));
    }

    [Fact]
    public void VisitedOtherGraph()
    {
        w.Visits.RecordVisit("p1", "g2", "n9");
        Assert.True(w.Eval("visited", ("node", "n9"), ("graph", "g2")));
        Assert.False(w.Eval("visited", ("node", "n9")));
        Assert.Throws<DialogException>(() => w.Eval("visited"));
    }

    [Fact]
    public void OptionChosen()
    {
        Assert.False(w.Eval("option_chosen", ("option", "o1")));
        w.Visits.RecordOptionChosen("p1", "g1", "o1");
        Assert.True(w.Eval("option_chosen", ("option", "o1")));
        Assert.False(w.Eval("option_chosen", ("option", "o1"), ("graph", "g2")));
        w.Visits.RecordOptionChosen("p1", "g2", "o1");
        Assert.True(w.Eval("option_chosen", ("option", "o1"), ("graph", "g2")));
        Assert.Throws<DialogException>(() => w.Eval("option_chosen"));
    }

    // random
    [Fact]
    public void RandomUsesChanceStrictlyGreaterThanRoll()
    {
        w.Random.Next = 0.3;
        Assert.True(w.Eval("random", ("chance", 0.5)));
        Assert.False(w.Eval("random", ("chance", 0.3)));
        Assert.False(w.Eval("random", ("chance", 0)));
        w.Random.Next = 0.999;
        Assert.True(w.Eval("random", ("chance", 1)));
    }

    [Fact]
    public void RandomErrors()
    {
        Assert.Throws<DialogException>(() => w.Eval("random"));
        Assert.Throws<DialogException>(() => w.Eval("random", ("chance", 1.5)));
        Assert.Throws<DialogException>(() => w.Eval("random", ("chance", -0.1)));
    }
}
