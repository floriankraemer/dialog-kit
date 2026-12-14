using System.Collections.Generic;
using System.Linq;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Localization;
using DialogKit.Serialization;
using Godot;

namespace DemoGame;

/// <summary>
/// Everything a game does to host DialogKit, minus the UI: load content, load translations, build the services
/// and the engine. The toolkit owns no game state; this class is where a real game would plug in its own
/// quest log, standing store and save data (see docs/integration.md).
/// </summary>
public sealed class GameHost
{
    public const string PlayerId = "hero";
    public const string QuestId = "lost_ledger";
    public static readonly string[] CharacterIds = { "mara_trader", "old_fenn", "captain_ilse" };
    public static readonly string[] FactionIds = { "lantern_guild", "river_watch" };

    public DialogDatabase Content { get; }
    public IReadOnlyList<ValidationIssue> LoadIssues { get; }
    public DialogServices Services { get; }
    public DialogEngine Engine { get; }
    public string AiStatus { get; }

    private GameHost(DialogDatabase content, IReadOnlyList<ValidationIssue> issues, DialogServices services, string aiStatus)
    {
        Content = content;
        LoadIssues = issues;
        Services = services;
        Engine = new DialogEngine(services);
        AiStatus = aiStatus;
    }

    public static GameHost Create(string contentRoot = "res://demo/content", string csvPath = "res://demo/i18n/dialog.csv")
    {
        // 1. Content: JSON files below a res:// folder.
        var load = DialogContentLoader.Load(new GodotContentSource(contentRoot), new DialogJsonSerializer());

        // 2. Translations: the toolkit's own CSV reader + InMemoryLocalizer. Unlike GodotLocalizer it needs no
        //    imported translation resources, so it behaves the same in the editor, in headless tests and in an
        //    exported game. A game that uses Godot's TranslationServer would pass new GodotLocalizer() instead.
        var table = CsvLocalizationReader.Read(FileAccess.GetFileAsString(csvPath));
        var localizer = new InMemoryLocalizer(table);

        // 3. Optional AI: only when DIALOGKIT_AI_PROVIDER names a provider; otherwise ai_line nodes use their fallback.
        var provider = AiProviderFactory.FromEnvironment();
        ILineSynthesizer? synthesizer = provider is null ? null : new AiLineSynthesizer(provider, new PersonaPromptBuilder());

        // 4. Services with in-memory defaults for standing, quests, variables and visit history.
        //    Voice: files named by the dialogkit/voice_pattern project setting (see res://demo/voice), probed through ResourceLoader.
        var services = DialogServicesFactory.CreateInMemory(load.Database, localizer, synthesizer) with { Voice = GodotVoice.CreateResolver() };
        return new GameHost(load.Database, load.Issues, services, provider is null ? "none (authored fallback lines)" : provider.Name);
    }

    public string Translate(LocalizedText text, string locale) => Services.Localizer.Translate(text, locale);

    /// <summary>Plain-text summary of the world state shown in the side panel.</summary>
    public string DescribeWorld(string locale)
    {
        var lines = new List<string> { "Effective standing" };
        foreach (var id in CharacterIds)
        {
            var c = Content.GetCharacter(id);
            if (c is null) continue;
            var value = Services.Standing.GetEffective(PlayerId, c);
            var tier = Translate(Services.Standing.GetTier(value).Name, locale);
            lines.Add($"  {Translate(c.Name, locale)}: {value:0.#} ({tier})");
        }
        lines.Add("");
        lines.Add("Faction standing");
        foreach (var id in FactionIds)
        {
            var f = Content.GetFaction(id);
            if (f is null) continue;
            lines.Add($"  {Translate(f.Name, locale)}: {Services.Standing.GetFaction(PlayerId, id):0.#}");
        }
        lines.Add("");
        lines.Add("Quests");
        var objective = Services.Quests.IsObjectiveComplete(PlayerId, QuestId, "ledger_found") ? " [ledger found]" : "";
        lines.Add($"  {QuestId}: {Services.Quests.GetState(PlayerId, QuestId)}{objective}");
        lines.Add("");
        lines.Add("AI: " + AiStatus);
        return string.Join("\n", lines);
    }
}
