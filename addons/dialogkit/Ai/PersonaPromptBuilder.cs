using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DialogKit.Ai;

/// <summary>Turns a <see cref="PromptInput"/> into a system prompt (strategy; swap it to change the prompt style).</summary>
public interface IPersonaPromptBuilder
{
    string BuildSystemPrompt(PromptInput input);
}

/// <summary>Deterministic, sectioned prompt. Empty sections are omitted.</summary>
public sealed class PersonaPromptBuilder : IPersonaPromptBuilder
{
    private static readonly IReadOnlyDictionary<string, string> Languages = new Dictionary<string, string>
    {
        ["en"] = "English", ["de"] = "German", ["fr"] = "French", ["es"] = "Spanish", ["it"] = "Italian",
        ["pt"] = "Portuguese", ["nl"] = "Dutch", ["pl"] = "Polish", ["ru"] = "Russian", ["ja"] = "Japanese",
        ["zh"] = "Chinese", ["ko"] = "Korean", ["tr"] = "Turkish", ["sv"] = "Swedish", ["da"] = "Danish",
        ["no"] = "Norwegian", ["fi"] = "Finnish", ["cs"] = "Czech", ["uk"] = "Ukrainian",
    };

    private const string OutputRules =
        "# Output rules\n" +
        "- Stay in character at all times.\n" +
        "- Reply with exactly one short spoken line.\n" +
        "- No stage directions, no narration, no actions in asterisks or brackets.\n" +
        "- No markdown or other formatting.\n" +
        "- Never mention being an AI, a language model or a game.";

    public string BuildSystemPrompt(PromptInput input)
    {
        var p = input.Persona;
        var sections = new List<string>();

        var character = new StringBuilder($"# Character\nYou are {input.CharacterName}.");
        if (!string.IsNullOrWhiteSpace(input.FactionName)) character.Append($"\nFaction: {input.FactionName}");
        if (!string.IsNullOrWhiteSpace(p.Description)) character.Append('\n').Append(p.Description.Trim());
        sections.Add(character.ToString());

        Section(sections, "Personality", p.Personality);

        var style = new StringBuilder(p.SpeechStyle.Trim());
        if (p.ExampleLines.Count > 0)
        {
            if (style.Length > 0) style.Append('\n');
            style.Append("Example lines:");
            foreach (var line in p.ExampleLines) style.Append("\n- ").Append(line.Trim());
        }
        Section(sections, "Speech style", style.ToString());

        Section(sections, "Knowledge", p.Knowledge);
        Section(sections, "Goals", p.Goals);
        Section(sections, "Secrets (never reveal directly)", p.Secrets);
        Section(sections, "Boundaries", p.Boundaries);

        if (input.StandingTierId.Length > 0 || input.StandingTierName.Length > 0)
        {
            var tier = input.StandingTierName.Length > 0 ? input.StandingTierName : input.StandingTierId;
            var value = input.StandingValue.ToString("0.##", CultureInfo.InvariantCulture);
            sections.Add($"# Relationship to the player\nThe player's standing with you is {tier} ({value}). Let this shape your attitude.");
        }

        if (input.Quests.Count > 0)
            sections.Add("# Quest context\n" + string.Join("\n", input.Quests.Select(q => $"- {q.QuestId}: {q.State}")));

        sections.Add("# Language\n" + LanguageLine(input.Locale));
        sections.Add(OutputRules);
        Section(sections, "Additional instructions", input.ExtraInstruction ?? "");

        return string.Join("\n\n", sections);
    }

    private static void Section(List<string> sections, string title, string body)
    {
        if (!string.IsNullOrWhiteSpace(body)) sections.Add($"# {title}\n{body.Trim()}");
    }

    private static string LanguageLine(string locale)
    {
        var primary = locale.Split('-', '_')[0].ToLowerInvariant();
        return Languages.TryGetValue(primary, out var name)
            ? $"Reply in {name} (locale \"{locale}\")."
            : $"Reply in the language with locale code \"{locale}\".";
    }
}
