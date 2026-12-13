using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Tests.Rules.Fakes;

public sealed class FakeStanding : IStandingService
{
    public Dictionary<(string, string), double> Personal { get; } = new();
    public Dictionary<(string, string), double> Faction { get; } = new();
    public List<string> Calls { get; } = new();

    public IReadOnlyList<StandingTier> Tiers { get; set; } = new[]
    {
        new StandingTier("hostile", double.MinValue, LocalizedText.Empty),
        new StandingTier("neutral", 0, LocalizedText.Empty),
        new StandingTier("friendly", 10, LocalizedText.Empty),
    };

    public double GetPersonal(string playerId, string characterId) => Personal.GetValueOrDefault((playerId, characterId));
    public double GetFaction(string playerId, string factionId) => Faction.GetValueOrDefault((playerId, factionId));
    public double GetEffective(string playerId, CharacterDef character) =>
        GetPersonal(playerId, character.Id) + (character.FactionId is null ? 0 : GetFaction(playerId, character.FactionId));
    public StandingTier GetTier(double value) => Tiers.OrderBy(t => t.MinValue).Last(t => value >= t.MinValue);
    public void ChangePersonal(string playerId, string characterId, double delta) =>
        Calls.Add($"personal:{playerId}:{characterId}:{delta}");
    public void ChangeFaction(string playerId, string factionId, double delta, bool spillover = true) =>
        Calls.Add($"faction:{playerId}:{factionId}:{delta}:{spillover}");
}

public sealed class FakeQuests : IQuestService
{
    public Dictionary<string, QuestState> States { get; } = new();
    public HashSet<string> Objectives { get; } = new();
    public List<string> Calls { get; } = new();

    public QuestState GetState(string playerId, string questId) => States.GetValueOrDefault(questId);
    public bool IsObjectiveComplete(string playerId, string questId, string objectiveId) => Objectives.Contains($"{questId}/{objectiveId}");
    public void Start(string playerId, string questId) => Calls.Add($"start:{playerId}:{questId}");
    public void Advance(string playerId, string questId, string? objectiveId) => Calls.Add($"advance:{playerId}:{questId}:{objectiveId}");
    public void Complete(string playerId, string questId) => Calls.Add($"complete:{playerId}:{questId}");
    public void Fail(string playerId, string questId) => Calls.Add($"fail:{playerId}:{questId}");
}

public sealed class FakeVariables : IVariableStore
{
    public Dictionary<VariableKey, object?> Values { get; } = new();
    public object? Get(VariableKey key) => Values.GetValueOrDefault(key);
    public void Set(VariableKey key, object? value) => Values[key] = value;
}

public sealed class FakeVisits : IVisitHistory
{
    public Dictionary<(string, string, string), int> Visits { get; } = new();
    public HashSet<(string, string, string)> Chosen { get; } = new();
    public int GetVisitCount(string playerId, string graphId, string nodeId) => Visits.GetValueOrDefault((playerId, graphId, nodeId));
    public void RecordVisit(string playerId, string graphId, string nodeId) => Visits[(playerId, graphId, nodeId)] = GetVisitCount(playerId, graphId, nodeId) + 1;
    public bool WasOptionChosen(string playerId, string graphId, string optionId) => Chosen.Contains((playerId, graphId, optionId));
    public void RecordOptionChosen(string playerId, string graphId, string optionId) => Chosen.Add((playerId, graphId, optionId));
}

public sealed class FakeEvents : IDialogEventBus
{
    public List<DialogEvent> Published { get; } = new();
    public void Publish(DialogEvent e) => Published.Add(e);
    public IDisposable Subscribe(string? name, Action<DialogEvent> handler) => throw new NotSupportedException();
}

public sealed class FakeRandom : IRandomSource
{
    public double Next { get; set; }
    public double NextDouble() => Next;
}

public sealed class FakeContent : IDialogContentProvider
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

public sealed class FakeLocalizer : ILocalizer
{
    public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null) => text.Fallback;
    public bool HasKey(string key, string locale) => false;
}

/// <summary>A ready-made context with all fakes exposed for assertions.</summary>
public sealed class TestWorld
{
    public FakeStanding Standing { get; } = new();
    public FakeQuests Quests { get; } = new();
    public FakeVariables Variables { get; } = new();
    public FakeVisits Visits { get; } = new();
    public FakeEvents Events { get; } = new();
    public FakeRandom Random { get; } = new();
    public FakeContent Content { get; } = new();
    public DialogExtensionRegistry Registry { get; } = DialogExtensionRegistry.CreateWithBuiltins();

    public CharacterDef Npc { get; } = new() { Id = "npc1", FactionId = "guild" };

    public DialogContext Context(bool withCharacter = true, CharacterDef? character = null) => new()
    {
        SessionId = "s1",
        PlayerId = "p1",
        Graph = new DialogGraph { Id = "g1", EntryNodeId = "n0" },
        Character = withCharacter ? character ?? Npc : null,
        NodeId = "n1",
        Locale = "en",
        Services = new DialogServices
        {
            Content = Content, Registry = Registry, Standing = Standing, Quests = Quests, Variables = Variables,
            Visits = Visits, Localizer = new FakeLocalizer(), Events = Events, Random = Random,
        },
    };

    public bool Eval(string type, params (string, object?)[] p) =>
        new ConditionEvaluator(Registry).Evaluate(new LeafCondition(type, ParamBag.Of(p)), Context());

    public void Run(string type, params (string, object?)[] p) =>
        new EffectRunner(Registry).Apply(new[] { new EffectDef(type, ParamBag.Of(p)) }, Context());
}
