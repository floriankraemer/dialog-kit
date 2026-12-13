using System;

namespace DialogKit.Core;

/// <summary>Changes personal or faction standing.</summary>
public sealed class ChangeStandingEffect : IEffectHandler
{
    public string Type => "change_standing";
    public string Description => "Changes the player's standing with a character or faction by a delta.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("target", ParamType.Enum, "What changes.", false, "character", "character", "faction"),
        Args.Spec("id", ParamType.CharacterRef, "Character or faction id. Defaults to the dialog character (or its faction).", false),
        Args.Spec("delta", ParamType.Number, "Amount to add (negative to subtract)."),
        Args.Spec("spillover", ParamType.Bool, "Faction only: also change related factions.", false, true));

    public void Apply(ParamBag p, DialogContext ctx)
    {
        var target = Args.Choice(p, Type, "target", "character", "character", "faction");
        var delta = Args.RequiredNumber(p, Type, "delta");
        if (target == "faction")
            ctx.Services.Standing.ChangeFaction(ctx.PlayerId, Args.FactionId(p, Type, "id", ctx), delta, p.GetBool("spillover", true));
        else
            ctx.Services.Standing.ChangePersonal(ctx.PlayerId, Args.CharacterId(p, Type, "id", ctx), delta);
    }
}

/// <summary>Sets or adds to a variable.</summary>
public sealed class SetVarEffect : IEffectHandler
{
    public string Type => "set_var";
    public string Description => "Sets a variable, or adds a number to it.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("scope", ParamType.Enum, "Variable scope.", false, "dialog", "global", "player", "character", "dialog"),
        Args.Spec("name", ParamType.VariableRef, "Variable name."),
        Args.Spec("value", ParamType.Any, "New value, or the amount to add."),
        Args.Spec("op", ParamType.Enum, "set replaces; add is numeric (missing counts as 0).", false, "set", "set", "add"));

    public void Apply(ParamBag p, DialogContext ctx)
    {
        var op = Args.Choice(p, Type, "op", "set", "set", "add");
        var key = VariableAccess.Key(p, Type, ctx);
        p.TryGetValue("value", out var value);
        if (op == "add")
        {
            var current = ctx.Services.Variables.Get(key);
            var start = current is null ? 0 : ParamBag.Of(("v", current)).GetDouble("v");
            value = start + ParamBag.Of(("v", value)).GetDouble("v");
        }
        ctx.Services.Variables.Set(key, value);
    }
}

/// <summary>A quest effect that forwards to one <see cref="IQuestService"/> operation.</summary>
public sealed class QuestEffect : IEffectHandler
{
    private readonly Action<IQuestService, string, string, ParamBag> _action;

    public QuestEffect(string type, string description, ParamSchema schema, Action<IQuestService, string, string, ParamBag> action)
    {
        Type = type;
        Description = description;
        Schema = schema;
        _action = action;
    }

    public string Type { get; }
    public string Description { get; }
    public ParamSchema Schema { get; }

    public void Apply(ParamBag p, DialogContext ctx) =>
        _action(ctx.Services.Quests, ctx.PlayerId, Args.Required(p, Type, "quest"), p);

    private static ParamSpec Quest => Args.Spec("quest", ParamType.QuestRef, "Quest id.");

    public static QuestEffect Start() => new("quest_start", "Starts a quest for the player.",
        ParamSchema.Of(Quest), (q, player, quest, _) => q.Start(player, quest));

    public static QuestEffect Advance() => new("quest_advance", "Completes a quest objective, or advances the quest one step.",
        ParamSchema.Of(Quest, Args.Spec("objective", ParamType.String, "Objective id. Without it the quest advances one step.", false)),
        (q, player, quest, p) => q.Advance(player, quest, p.GetStringOrNull("objective") is { Length: > 0 } o ? o : null));

    public static QuestEffect Complete() => new("quest_complete", "Marks a quest as completed.",
        ParamSchema.Of(Quest), (q, player, quest, _) => q.Complete(player, quest));

    public static QuestEffect Fail() => new("quest_fail", "Marks a quest as failed.",
        ParamSchema.Of(Quest), (q, player, quest, _) => q.Fail(player, quest));
}

/// <summary>Publishes a custom event on the dialog event bus.</summary>
public sealed class EmitEventEffect : IEffectHandler
{
    public string Type => "emit_event";
    public string Description => "Publishes a named event with an optional payload for other game systems.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("name", ParamType.String, "Event name."),
        Args.Spec("payload", ParamType.Any, "Map of event data.", false));

    public void Apply(ParamBag p, DialogContext ctx)
    {
        var payload = p.TryGetValue("payload", out var v) && v is ParamBag bag ? bag : ParamBag.Empty;
        ctx.Services.Events.Publish(new DialogEvent(Args.Required(p, Type, "name"), payload, ctx.EventContext));
    }
}
