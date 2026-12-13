using System.Collections.Generic;
using System.Linq;
using DialogKit.Ai;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Ai;

public class RelevantQuestCollectorTests
{
    private static LeafCondition Quest(string id) => new("quest_state", ParamBag.Of(("quest", id), ("state", "active")));
    private static EffectDef QuestEffect(string id) => new("quest_start", ParamBag.Of(("quest", id)));

    [Fact]
    public void CollectsFromBranchOptionsActionsAndNestedConditions()
    {
        var graph = new DialogGraph
        {
            Id = "g", EntryNodeId = "b",
            Nodes = new DialogNode[]
            {
                new BranchNode { Id = "b", Routes = new[]
                {
                    new BranchRoute(new AllCondition(new ConditionExpr[] { Quest("q1"), new NotCondition(Quest("q2")) }), "x"),
                    new BranchRoute(new AnyCondition(new ConditionExpr[] { new LeafCondition("has_item", ParamBag.Of(("item", "key"))) }), "y"),
                } },
                new ChoiceNode { Id = "c", Options = new[]
                {
                    new DialogOption { Id = "o", Condition = Quest("q3"), Effects = new[] { QuestEffect("q4") } },
                } },
                new ActionNode { Id = "a", Effects = new[] { QuestEffect("q5"), new EffectDef("noop") } },
            },
        };

        Assert.Equal(new[] { "q1", "q2", "q3", "q4", "q5" }, RelevantQuestCollector.Collect(graph).ToArray());
    }

    [Fact]
    public void ReturnsDistinctIdsInFirstSeenOrder()
    {
        var graph = new DialogGraph
        {
            Id = "g", EntryNodeId = "a",
            Nodes = new DialogNode[]
            {
                new ActionNode { Id = "a", Effects = new[] { QuestEffect("q2"), QuestEffect("q1"), QuestEffect("q2") } },
            },
        };
        Assert.Equal(new[] { "q2", "q1" }, RelevantQuestCollector.Collect(graph).ToArray());
    }

    [Fact]
    public void IgnoresEmptyOrMissingQuestParam()
    {
        var graph = new DialogGraph
        {
            Id = "g", EntryNodeId = "a",
            Nodes = new DialogNode[] { new ActionNode { Id = "a", Effects = new[] { new EffectDef("e", ParamBag.Of(("quest", ""))) } } },
        };
        Assert.Empty(RelevantQuestCollector.Collect(graph));
    }
}
