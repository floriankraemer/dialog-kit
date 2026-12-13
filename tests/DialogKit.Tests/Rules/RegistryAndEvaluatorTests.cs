using System;
using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.Tests.Rules.Fakes;
using Xunit;

namespace DialogKit.Tests.Rules;

public class RegistryAndEvaluatorTests
{
    private sealed class CountingCondition : IConditionHandler
    {
        public CountingCondition(string type, bool result) { Type = type; Result = result; }
        public string Type { get; }
        public bool Result { get; }
        public int Calls { get; private set; }
        public string Description => "";
        public ParamSchema Schema => ParamSchema.Empty;
        public bool Evaluate(ParamBag p, DialogContext c) { Calls++; return Result; }
    }

    private sealed class RecordingEffect : IEffectHandler
    {
        public RecordingEffect(string type, List<string> log) { Type = type; Log = log; }
        public string Type { get; }
        public List<string> Log { get; }
        public string Description => "";
        public ParamSchema Schema => ParamSchema.Empty;
        public void Apply(ParamBag p, DialogContext c) => Log.Add(Type);
    }

    private sealed class Ext : IDialogExtension
    {
        public string Id => "ext";
        public void Register(IDialogExtensionRegistry r) => r.AddCondition(new CountingCondition("x", true));
    }

    private static (DialogExtensionRegistry reg, CountingCondition t, CountingCondition f) Setup()
    {
        var reg = new DialogExtensionRegistry();
        var t = new CountingCondition("t", true);
        var f = new CountingCondition("f", false);
        reg.AddCondition(t);
        reg.AddCondition(f);
        return (reg, t, f);
    }

    private static LeafCondition Leaf(string type) => new(type, ParamBag.Empty);
    private static bool Eval(DialogExtensionRegistry reg, ConditionExpr? e) =>
        new ConditionEvaluator(reg).Evaluate(e, new TestWorld().Context());

    [Fact]
    public void DuplicateConditionTypeThrows()
    {
        var reg = new DialogExtensionRegistry();
        reg.AddCondition(new CountingCondition("a", true));
        Assert.Throws<DialogException>(() => reg.AddCondition(new CountingCondition("a", false)));
    }

    [Fact]
    public void SameTypeInDifferentKindsIsAllowed()
    {
        var reg = new DialogExtensionRegistry();
        reg.AddCondition(new CountingCondition("a", true));
        reg.AddEffect(new RecordingEffect("a", new List<string>()));
        Assert.NotNull(reg.GetCondition("a"));
        Assert.NotNull(reg.GetEffect("a"));
        Assert.Throws<DialogException>(() => reg.AddEffect(new RecordingEffect("a", new List<string>())));
    }

    [Fact]
    public void LookupsAreCaseSensitiveAndMissingIsNull()
    {
        var reg = new DialogExtensionRegistry();
        reg.AddCondition(new CountingCondition("a", true));
        Assert.Null(reg.GetCondition("A"));
        Assert.Null(reg.GetEffect("a"));
        Assert.Null(reg.GetNode("a"));
        Assert.Single(reg.Conditions);
        Assert.Empty(reg.Effects);
        Assert.Empty(reg.NodeHandlers);
    }

    [Fact]
    public void UseRegistersExtensionAndRejectsSecondUse()
    {
        var reg = new DialogExtensionRegistry();
        reg.Use(new Ext());
        Assert.NotNull(reg.GetCondition("x"));
        Assert.Throws<DialogException>(() => reg.Use(new Ext()));
    }

    [Fact]
    public void EventListenersAreRecorded()
    {
        var reg = new DialogExtensionRegistry();
        reg.AddEventListener("e", _ => { });
        reg.AddEventListener(null, _ => { });
        Assert.Equal(2, reg.EventListeners.Count);
        Assert.Equal("e", reg.EventListeners[0].Name);
        Assert.Null(reg.EventListeners[1].Name);
    }

    [Fact]
    public void CreateWithBuiltinsHasAllBuiltins()
    {
        var reg = DialogExtensionRegistry.CreateWithBuiltins();
        foreach (var c in new[] { "standing", "standing_tier", "faction_member", "quest_state", "quest_objective", "var", "flag", "visited", "option_chosen", "random" })
            Assert.NotNull(reg.GetCondition(c));
        foreach (var e in new[] { "change_standing", "set_var", "quest_start", "quest_advance", "quest_complete", "quest_fail", "emit_event" })
            Assert.NotNull(reg.GetEffect(e));
        Assert.Throws<DialogException>(() => reg.Use(new BuiltinExtension()));
    }

    [Fact]
    public void NullConditionIsTrue()
    {
        var (reg, _, _) = Setup();
        Assert.True(Eval(reg, null));
    }

    [Fact]
    public void AllAnyEmptyDefaults()
    {
        var (reg, _, _) = Setup();
        Assert.True(Eval(reg, new AllCondition(Array.Empty<ConditionExpr>())));
        Assert.False(Eval(reg, new AnyCondition(Array.Empty<ConditionExpr>())));
    }

    [Fact]
    public void NotInverts()
    {
        var (reg, _, _) = Setup();
        Assert.False(Eval(reg, new NotCondition(Leaf("t"))));
        Assert.True(Eval(reg, new NotCondition(Leaf("f"))));
    }

    [Fact]
    public void AllShortCircuitsOnFirstFalse()
    {
        var (reg, t, f) = Setup();
        Assert.False(Eval(reg, new AllCondition(new ConditionExpr[] { Leaf("f"), Leaf("t") })));
        Assert.Equal(1, f.Calls);
        Assert.Equal(0, t.Calls);
    }

    [Fact]
    public void AnyShortCircuitsOnFirstTrue()
    {
        var (reg, t, f) = Setup();
        Assert.True(Eval(reg, new AnyCondition(new ConditionExpr[] { Leaf("t"), Leaf("f") })));
        Assert.Equal(1, t.Calls);
        Assert.Equal(0, f.Calls);
    }

    [Fact]
    public void NestedTreeEvaluates()
    {
        var (reg, _, _) = Setup();
        var e = new AllCondition(new ConditionExpr[]
        {
            Leaf("t"),
            new AnyCondition(new ConditionExpr[] { Leaf("f"), new NotCondition(Leaf("f")) }),
        });
        Assert.True(Eval(reg, e));
    }

    [Fact]
    public void UnknownConditionThrowsUnknownHandler()
    {
        var (reg, _, _) = Setup();
        var ex = Assert.Throws<UnknownHandlerException>(() => Eval(reg, Leaf("nope")));
        Assert.Equal("condition", ex.HandlerKind);
        Assert.Equal("nope", ex.HandlerType);
    }

    [Fact]
    public void EffectsRunInOrder()
    {
        var log = new List<string>();
        var reg = new DialogExtensionRegistry();
        reg.AddEffect(new RecordingEffect("a", log));
        reg.AddEffect(new RecordingEffect("b", log));
        new EffectRunner(reg).Apply(new[] { new EffectDef("b"), new EffectDef("a"), new EffectDef("b") }, new TestWorld().Context());
        Assert.Equal(new[] { "b", "a", "b" }, log);
    }

    [Fact]
    public void UnknownEffectThrowsUnknownHandler()
    {
        var ex = Assert.Throws<UnknownHandlerException>(() =>
            new EffectRunner(new DialogExtensionRegistry()).Apply(new[] { new EffectDef("zzz") }, new TestWorld().Context()));
        Assert.Equal("effect", ex.HandlerKind);
        Assert.Equal("zzz", ex.HandlerType);
    }
}
