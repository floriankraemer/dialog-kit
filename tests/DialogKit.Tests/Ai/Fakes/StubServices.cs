using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Tests.Ai.Fakes;

/// <summary>Minimal stubs of the core ports, just enough to build a <see cref="DialogContext"/> for AI tests.</summary>
public sealed class StubContent : IDialogContentProvider
{
    public Dictionary<string, CharacterDef> CharacterMap { get; } = new();
    public Dictionary<string, FactionDef> FactionMap { get; } = new();
    public CharacterDef? GetCharacter(string id) => CharacterMap.GetValueOrDefault(id);
    public FactionDef? GetFaction(string id) => FactionMap.GetValueOrDefault(id);
    public DialogGraph? GetGraph(string id) => null;
    public IEnumerable<CharacterDef> Characters => CharacterMap.Values;
    public IEnumerable<FactionDef> Factions => FactionMap.Values;
    public IEnumerable<DialogGraph> Graphs => Array.Empty<DialogGraph>();
}

public sealed class StubStanding : IStandingService
{
    public double Effective { get; set; }
    public IReadOnlyList<StandingTier> Tiers { get; set; } = new[]
    {
        new StandingTier("hostile", double.NegativeInfinity, new LocalizedText("tier.hostile", "Hostile")),
        new StandingTier("friendly", 10, new LocalizedText("tier.friendly", "Friendly")),
    };
    public double GetPersonal(string playerId, string characterId) => Effective;
    public double GetFaction(string playerId, string factionId) => 0;
    public double GetEffective(string playerId, CharacterDef character) => Effective;
    public StandingTier GetTier(double value) => Tiers.Last(t => value >= t.MinValue);
    public void ChangePersonal(string playerId, string characterId, double delta) { }
    public void ChangeFaction(string playerId, string factionId, double delta, bool spillover = true) { }
}

public sealed class StubQuests : IQuestService
{
    public Dictionary<string, QuestState> States { get; } = new();
    public QuestState GetState(string playerId, string questId) => States.GetValueOrDefault(questId, QuestState.NotStarted);
    public bool IsObjectiveComplete(string playerId, string questId, string objectiveId) => false;
    public void Start(string playerId, string questId) { }
    public void Advance(string playerId, string questId, string? objectiveId) { }
    public void Complete(string playerId, string questId) { }
    public void Fail(string playerId, string questId) { }
}

/// <summary>Translates by looking up "locale:key"; otherwise returns the fallback.</summary>
public sealed class StubLocalizer : ILocalizer
{
    public Dictionary<string, string> Table { get; } = new();
    public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null) =>
        Table.TryGetValue(locale + ":" + text.Key, out var s) ? s : text.Fallback;
    public bool HasKey(string key, string locale) => Table.ContainsKey(locale + ":" + key);
}

internal sealed class NullPorts : IVariableStore, IVisitHistory, IDialogEventBus, IRandomSource, IHandlerRegistry
{
    public object? Get(VariableKey key) => null;
    public void Set(VariableKey key, object? value) { }
    public int GetVisitCount(string playerId, string graphId, string nodeId) => 0;
    public void RecordVisit(string playerId, string graphId, string nodeId) { }
    public bool WasOptionChosen(string playerId, string graphId, string optionId) => false;
    public void RecordOptionChosen(string playerId, string graphId, string optionId) { }
    public void Publish(DialogEvent e) { }
    public IDisposable Subscribe(string? name, Action<DialogEvent> handler) => throw new NotSupportedException();
    public double NextDouble() => 0;
    public IConditionHandler? GetCondition(string type) => null;
    public IEffectHandler? GetEffect(string type) => null;
    public INodeHandler? GetNode(string type) => null;
    public IReadOnlyCollection<IConditionHandler> Conditions => Array.Empty<IConditionHandler>();
    public IReadOnlyCollection<IEffectHandler> Effects => Array.Empty<IEffectHandler>();
    public IReadOnlyCollection<INodeHandler> NodeHandlers => Array.Empty<INodeHandler>();
    public IReadOnlyList<(string? Name, Action<DialogEvent> Listener)> EventListeners => Array.Empty<(string?, Action<DialogEvent>)>();
}

/// <summary>Builds a ready <see cref="DialogContext"/> with stubbed services.</summary>
public sealed class AiTestWorld
{
    public StubContent Content { get; } = new();
    public StubStanding Standing { get; } = new();
    public StubQuests Quests { get; } = new();
    public StubLocalizer Localizer { get; } = new();

    public DialogContext Context(CharacterDef? character, DialogGraph? graph = null, string locale = "en",
        IReadOnlyList<TranscriptEntry>? transcript = null)
    {
        var n = new NullPorts();
        var services = new DialogServices
        {
            Content = Content, Registry = n, Standing = Standing, Quests = Quests, Variables = n, Visits = n,
            Localizer = Localizer, Events = n, Random = n,
        };
        return new DialogContext
        {
            SessionId = "s1", PlayerId = "p1", Locale = locale, Services = services, Character = character,
            Graph = graph ?? new DialogGraph { Id = "g", EntryNodeId = "n" },
            Transcript = transcript ?? Array.Empty<TranscriptEntry>(),
        };
    }
}
