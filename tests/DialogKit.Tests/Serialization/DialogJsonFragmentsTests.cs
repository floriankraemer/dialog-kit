using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Serialization;

public class DialogJsonFragmentsTests
{
    [Fact]
    public void ConditionRoundTrips()
    {
        var c = new AllCondition(new ConditionExpr[]
        {
            new LeafCondition("quest_state", ParamBag.Of(("quest", "q1"), ("state", "active"))),
            new NotCondition(new LeafCondition("flag", ParamBag.Of(("name", "met")))),
        });
        var json = DialogJsonFragments.WriteCondition(c);
        var back = DialogJsonFragments.ReadCondition(JsonNode.Parse(json.ToJsonString()));
        Assert.Equal(json.ToJsonString(), DialogJsonFragments.WriteCondition(back).ToJsonString());
    }

    [Fact]
    public void NodeAndOptionRoundTrip()
    {
        var node = new ChoiceNode
        {
            Id = "c1",
            Options = new[] { new DialogOption { Id = "o1", Text = new LocalizedText("k", "Hi"), Target = "n2", OnceOnly = true } },
        };
        var json = DialogJsonFragments.WriteNode(node);
        var back = (ChoiceNode)DialogJsonFragments.ReadNode(JsonNode.Parse(json.ToJsonString()));
        Assert.Equal("o1", back.Options[0].Id);
        Assert.True(back.Options[0].OnceOnly);
        var opt = DialogJsonFragments.ReadOption(DialogJsonFragments.WriteOption(back.Options[0]));
        Assert.Equal("n2", opt.Target);
    }

    [Fact]
    public void EffectsAndEventsRoundTrip()
    {
        var effects = new[] { new EffectDef("set_var", ParamBag.Of(("name", "x"), ("value", 2))) };
        var arr = DialogJsonFragments.WriteEffects(effects);
        Assert.Single(arr);
        Assert.Equal(2, DialogJsonFragments.ReadEffects(arr)[0].Params.GetInt("value"));
        var events = DialogJsonFragments.ReadEvents(DialogJsonFragments.WriteEvents(new[] { new EventDef("shop.open") }));
        Assert.Equal("shop.open", events[0].Name);
        Assert.Empty(DialogJsonFragments.WriteEvents(System.Array.Empty<EventDef>()));
    }

    [Fact]
    public void BadConditionReportsPath()
    {
        var ex = Assert.Throws<DialogFormatException>(() => DialogJsonFragments.ReadCondition(JsonNode.Parse("{}"), "x.if"));
        Assert.Contains("x.if", ex.Message);
    }
}
