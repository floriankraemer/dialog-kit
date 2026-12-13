using System.Collections.Generic;

namespace DialogKit.Core;

/// <summary>Applies effects in order through the registered handlers.</summary>
public sealed class EffectRunner : IEffectRunner
{
    private readonly IHandlerRegistry _registry;

    public EffectRunner(IHandlerRegistry registry) => _registry = registry;

    public void Apply(IReadOnlyList<EffectDef> effects, DialogContext context)
    {
        foreach (var effect in effects)
        {
            var handler = _registry.GetEffect(effect.Type) ?? throw new UnknownHandlerException("effect", effect.Type);
            handler.Apply(effect.Params, context);
        }
    }
}
