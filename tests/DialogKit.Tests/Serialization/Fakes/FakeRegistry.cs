using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Tests.Serialization.Fakes;

internal abstract class FakeHandler : IHandlerInfo
{
    protected FakeHandler(string type, ParamSchema? schema = null) { Type = type; Schema = schema ?? ParamSchema.Empty; }
    public string Type { get; }
    public string Description => Type;
    public ParamSchema Schema { get; }
}

internal sealed class FakeCondition : FakeHandler, IConditionHandler
{
    public FakeCondition(string type, ParamSchema? schema = null) : base(type, schema) { }
    public bool Evaluate(ParamBag parameters, DialogContext context) => true;
}

internal sealed class FakeEffect : FakeHandler, IEffectHandler
{
    public FakeEffect(string type, ParamSchema? schema = null) : base(type, schema) { }
    public void Apply(ParamBag parameters, DialogContext context) { }
}

internal sealed class FakeNode : FakeHandler, INodeHandler
{
    public FakeNode(string type, ParamSchema? schema = null) : base(type, schema) { }
    public string? Execute(CustomNode node, DialogContext context) => null;
}

internal sealed class FakeRegistry : IHandlerRegistry
{
    private readonly List<IConditionHandler> _conditions = new();
    private readonly List<IEffectHandler> _effects = new();
    private readonly List<INodeHandler> _nodes = new();

    public FakeRegistry Add(IConditionHandler h) { _conditions.Add(h); return this; }
    public FakeRegistry Add(IEffectHandler h) { _effects.Add(h); return this; }
    public FakeRegistry Add(INodeHandler h) { _nodes.Add(h); return this; }

    /// <summary>Registry that knows every type used by <see cref="Samples.FullGraph"/>.</summary>
    public static FakeRegistry ForSamples() => new FakeRegistry()
        .Add(new FakeCondition("quest_state", ParamSchema.Of(new ParamSpec("quest", ParamType.QuestRef), new ParamSpec("state", ParamType.String))))
        .Add(new FakeCondition("flag"))
        .Add(new FakeEffect("set_flag", ParamSchema.Of(new ParamSpec("name", ParamType.String))))
        .Add(new FakeNode("shop_ui", ParamSchema.Of(new ParamSpec("shop", ParamType.String))));

    public IConditionHandler? GetCondition(string type) => _conditions.FirstOrDefault(h => h.Type == type);
    public IEffectHandler? GetEffect(string type) => _effects.FirstOrDefault(h => h.Type == type);
    public INodeHandler? GetNode(string type) => _nodes.FirstOrDefault(h => h.Type == type);
    public IReadOnlyCollection<IConditionHandler> Conditions => _conditions;
    public IReadOnlyCollection<IEffectHandler> Effects => _effects;
    public IReadOnlyCollection<INodeHandler> NodeHandlers => _nodes;
    public IReadOnlyList<(string? Name, Action<DialogEvent> Listener)> EventListeners { get; } = Array.Empty<(string?, Action<DialogEvent>)>();
}
