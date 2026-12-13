using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>State of one quest as seen by the character.</summary>
public sealed record QuestContext(string QuestId, QuestState State);

/// <summary>Everything the persona prompt is built from. Plain data, so prompts are easy to test and reproduce.</summary>
public sealed record PromptInput(
    string CharacterName,
    Persona Persona,
    string? FactionName,
    double StandingValue,
    string StandingTierId,
    string StandingTierName,
    IReadOnlyList<QuestContext> Quests,
    string Locale,
    string? ExtraInstruction);

/// <summary>Builds a <see cref="PromptInput"/> from the live dialog context by resolving names through the services.</summary>
public static class PromptInputFactory
{
    public static PromptInput From(DialogContext ctx, IEnumerable<string> relevantQuestIds, string? extraInstruction = null)
    {
        var services = ctx.Services;
        var locale = ctx.Locale;
        var quests = relevantQuestIds.Distinct()
            .Select(id => new QuestContext(id, services.Quests.GetState(ctx.PlayerId, id)))
            .ToList();

        var character = ctx.Character;
        if (character == null)
            return new PromptInput("the character", Persona.Empty, null, 0, "", "", quests, locale, extraInstruction);

        var name = services.Localizer.Translate(character.Name, locale);
        if (string.IsNullOrWhiteSpace(name)) name = character.Id;

        string? faction = null;
        if (character.FactionId != null)
        {
            var def = services.Content.GetFaction(character.FactionId);
            if (def != null)
            {
                faction = services.Localizer.Translate(def.Name, locale);
                if (string.IsNullOrWhiteSpace(faction)) faction = def.Id;
            }
        }

        var value = services.Standing.GetEffective(ctx.PlayerId, character);
        var tier = services.Standing.GetTier(value);
        var tierName = services.Localizer.Translate(tier.Name, locale);
        if (string.IsNullOrWhiteSpace(tierName)) tierName = tier.Id;

        return new PromptInput(name, character.Persona, faction, value, tier.Id, tierName, quests, locale, extraInstruction);
    }
}
