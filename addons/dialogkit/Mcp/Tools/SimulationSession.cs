using System;
using System.Collections.Generic;
using DialogKit.Ai;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>
/// The simulation state of one <see cref="DialogToolHost"/>: one <see cref="PreviewSimulator"/> plus the configured
/// context (standing, quests) that the AI prompt tools read too. The content the simulator plays is swapped on every
/// start, so it always sees the latest edits.
/// </summary>
public sealed class SimulationSession : IDisposable
{
    private readonly IHandlerRegistry _registry;
    private readonly ILineSynthesizer? _synthesizer;
    private readonly SwappableContent _content = new();
    private PreviewSimulator _simulator;

    /// <param name="registry">Handlers used by the simulated dialogs.</param>
    /// <param name="ai">Optional AI provider for ai_line nodes.</param>
    public SimulationSession(IHandlerRegistry registry, IDialogAiProvider? ai = null)
    {
        _registry = registry;
        _synthesizer = ai is null ? null : new AiLineSynthesizer(ai, new PersonaPromptBuilder());
        _simulator = Create();
    }

    /// <summary>The simulator. Replaced by <see cref="Reset"/>, so do not keep references.</summary>
    internal PreviewSimulator Simulator => _simulator;

    /// <summary>Configured personal standing by character id.</summary>
    public IDictionary<string, double> Standing { get; } = new SortedDictionary<string, double>(StringComparer.Ordinal);

    /// <summary>Configured faction standing by faction id.</summary>
    public IDictionary<string, double> FactionStanding { get; } = new SortedDictionary<string, double>(StringComparer.Ordinal);

    /// <summary>Configured quest states by quest id.</summary>
    public IDictionary<string, QuestState> Quests { get; } = new SortedDictionary<string, QuestState>(StringComparer.Ordinal);

    /// <summary>Voice file pattern (see ConventionVoiceResolver); null = the default pattern.</summary>
    public string? VoicePattern { get; set; }

    /// <summary>Locale tried last when looking for voice files.</summary>
    public string? VoiceFallbackLocale { get; set; }

    /// <summary>Locale of simulated text and generated lines.</summary>
    public string Locale
    {
        get => _simulator.Locale;
        set => _simulator.Locale = value;
    }

    /// <summary>Points the simulator at fresh content. Takes effect at the next start.</summary>
    internal void UseContent(IDialogContentProvider content) => _content.Current = content;

    public void SetStanding(string characterId, double value)
    {
        Standing[characterId] = value;
        _simulator.SetStanding(characterId, value);
    }

    public void SetFactionStanding(string factionId, double value)
    {
        FactionStanding[factionId] = value;
        _simulator.SetFactionStanding(factionId, value);
    }

    public void SetQuest(string questId, QuestState state)
    {
        Quests[questId] = state;
        _simulator.SetQuestState(questId, state);
    }

    /// <summary>Forgets the run and the whole configured context.</summary>
    public void Reset()
    {
        var locale = _simulator.Locale;
        _simulator.Dispose();
        Standing.Clear();
        FactionStanding.Clear();
        Quests.Clear();
        VoicePattern = null;
        VoiceFallbackLocale = null;
        _simulator = Create();
        _simulator.Locale = locale;
    }

    public void Dispose() => _simulator.Dispose();

    private PreviewSimulator Create() => new(_content, _registry, _synthesizer);

    /// <summary>Content provider whose target can be replaced while the simulator holds on to it.</summary>
    private sealed class SwappableContent : IDialogContentProvider
    {
        public IDialogContentProvider Current { get; set; } = new DialogDatabase();

        public CharacterDef? GetCharacter(string id) => Current.GetCharacter(id);
        public FactionDef? GetFaction(string id) => Current.GetFaction(id);
        public DialogGraph? GetGraph(string id) => Current.GetGraph(id);
        public IEnumerable<CharacterDef> Characters => Current.Characters;
        public IEnumerable<FactionDef> Factions => Current.Factions;
        public IEnumerable<DialogGraph> Graphs => Current.Graphs;
    }
}
