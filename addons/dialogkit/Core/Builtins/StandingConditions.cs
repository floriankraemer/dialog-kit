using System.Linq;

namespace DialogKit.Core;

/// <summary>Compares a character's (effective or personal) or a faction's standing with a number.</summary>
public sealed class StandingCondition : IConditionHandler
{
    public string Type => "standing";
    public string Description => "Compares the player's standing with a character or faction to a value.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("target", ParamType.Enum, "Whose standing to read.", false, "character", "character", "faction"),
        Args.Spec("id", ParamType.CharacterRef, "Character or faction id. Defaults to the dialog character (or its faction).", false),
        Args.Spec("op", ParamType.Enum, "Comparison operator.", false, ">=", "<", "<=", "==", "!=", ">=", ">"),
        Args.Spec("value", ParamType.Number, "Value to compare with."),
        Args.Spec("mode", ParamType.Enum, "Character only: effective includes faction standing.", false, "effective", "effective", "personal"));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var target = Args.Choice(p, Type, "target", "character", "character", "faction");
        var value = Args.RequiredNumber(p, Type, "value");
        var op = p.GetString("op", ">=");
        var standing = ctx.Services.Standing;
        double actual;
        if (target == "faction")
            actual = standing.GetFaction(ctx.PlayerId, Args.FactionId(p, Type, "id", ctx));
        else if (Args.Choice(p, Type, "mode", "effective", "effective", "personal") == "personal")
            actual = standing.GetPersonal(ctx.PlayerId, Args.CharacterId(p, Type, "id", ctx));
        else
            actual = standing.GetEffective(ctx.PlayerId, Args.Character(p, Type, "id", ctx));
        return Comparison.Apply(op, actual, value);
    }
}

/// <summary>Compares the standing tier (by order of the tier list) with a named tier.</summary>
public sealed class StandingTierCondition : IConditionHandler
{
    public string Type => "standing_tier";
    public string Description => "Compares the tier of the player's effective standing with a character to a named tier.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("tier", ParamType.TierRef, "Tier to compare with."),
        Args.Spec("op", ParamType.Enum, "Comparison of tier ranks.", false, ">=", "==", ">=", "<="),
        Args.Spec("id", ParamType.CharacterRef, "Character id. Defaults to the dialog character.", false));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var wanted = Args.Required(p, Type, "tier");
        var op = Args.Choice(p, Type, "op", ">=", "==", ">=", "<=");
        var standing = ctx.Services.Standing;
        var tiers = standing.Tiers.OrderBy(t => t.MinValue).Select(t => t.Id).ToList();
        var wantedIndex = tiers.IndexOf(wanted);
        if (wantedIndex < 0) throw new DialogException($"'{Type}': unknown tier '{wanted}'.");
        var current = standing.GetTier(standing.GetEffective(ctx.PlayerId, Args.Character(p, Type, "id", ctx)));
        return Comparison.Apply(op, (double)tiers.IndexOf(current.Id), (double)wantedIndex);
    }
}

/// <summary>True when a character belongs to a faction.</summary>
public sealed class FactionMemberCondition : IConditionHandler
{
    public string Type => "faction_member";
    public string Description => "True when a character belongs to the given faction.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("faction", ParamType.FactionRef, "Faction id."),
        Args.Spec("character", ParamType.CharacterRef, "Character id. Defaults to the dialog character.", false));

    public bool Evaluate(ParamBag p, DialogContext ctx) =>
        Args.Character(p, Type, "character", ctx).FactionId == Args.Required(p, Type, "faction");
}
