using System;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Rules;

public class FormatterTests
{
    [Fact]
    public void NullConditionIsAlways() => Assert.Equal("always", ConditionFormatter.Format(null));

    [Fact]
    public void LeafWithoutParams() => Assert.Equal("random()", ConditionFormatter.Format(new LeafCondition("random", ParamBag.Empty)));

    [Fact]
    public void NestedExpression()
    {
        var e = new AllCondition(new ConditionExpr[]
        {
            new LeafCondition("quest_state", ParamBag.Of(("quest", "q1"), ("state", "active"))),
            new NotCondition(new LeafCondition("flag", ParamBag.Of(("name", "met")))),
        });
        Assert.Equal("all(quest_state(quest=q1, state=active), not(flag(name=met)))", ConditionFormatter.Format(e));
    }

    [Fact]
    public void AnyAndEmpty()
    {
        Assert.Equal("any()", ConditionFormatter.Format(new AnyCondition(Array.Empty<ConditionExpr>())));
        Assert.Equal("any(random(chance=0.5), random())",
            ConditionFormatter.Format(new AnyCondition(new ConditionExpr[]
            { new LeafCondition("random", ParamBag.Of(("chance", 0.5))), new LeafCondition("random", ParamBag.Empty) })));
    }

    [Fact]
    public void EffectFormat()
    {
        Assert.Equal("change_standing(delta=5, id=npc1)",
            EffectFormatter.Format(new EffectDef("change_standing", ParamBag.Of(("id", "npc1"), ("delta", 5)))));
        Assert.Equal("quest_start()", EffectFormatter.Format(new EffectDef("quest_start")));
    }

    [Fact]
    public void ListValuesAreBracketed()
    {
        Assert.Equal("emit_event(payload={a=1}, tags=[x, y])",
            EffectFormatter.Format(new EffectDef("emit_event", ParamBag.Of(
                ("tags", new object[] { "x", "y" }), ("payload", ParamBag.Of(("a", 1)))))));
    }
}
