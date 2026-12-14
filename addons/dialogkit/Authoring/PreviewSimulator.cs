using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>
/// Plays a dialog without a game: in-memory services seeded with an editable context (standing, quests, variables).
/// Used by the graph editor's preview and by MCP tools. The player id is <see cref="PreviewPlayerId"/>.
/// <see cref="StartAsync"/> and <see cref="Reset"/> create fresh services from the configured context.
/// </summary>
public sealed class PreviewSimulator : IDisposable
{
    /// <summary>The player id every preview session uses.</summary>
    public const string PreviewPlayerId = "preview";

    private readonly IDialogContentProvider _content;
    private readonly IHandlerRegistry? _registry;
    private readonly ILineSynthesizer? _synthesizer;

    private readonly Dictionary<string, double> _standing = new();
    private readonly Dictionary<string, double> _factionStanding = new();
    private readonly Dictionary<string, QuestState> _quests = new();
    private readonly Dictionary<(string Quest, string Objective), bool> _objectives = new();
    private readonly Dictionary<(VariableScope Scope, string Name), object?> _variables = new();

    private InMemoryStandingStore _standingStore = null!;
    private InMemoryQuestService _questService = null!;
    private InMemoryVariableStore _variableStore = null!;
    private DialogEngine _engine = null!;
    private IDialogSession? _session;

    /// <param name="content">Authored content to play.</param>
    /// <param name="registry">Handlers; defaults to the built-ins.</param>
    /// <param name="synthesizer">Optional AI line synthesizer; without it AI lines show their fallback.</param>
    public PreviewSimulator(IDialogContentProvider content, IHandlerRegistry? registry = null, ILineSynthesizer? synthesizer = null)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _registry = registry;
        _synthesizer = synthesizer;
        Rebuild();
    }

    /// <summary>Optional voice resolver given to the session; applies to the next start.</summary>
    public IVoiceResolver? Voice { get; set; }

    /// <summary>Locale used for text; applies to the next start.</summary>
    public string Locale { get; set; } = "en";

    /// <summary>Events published during the current run.</summary>
    public EventLog Events { get; private set; } = null!;

    /// <summary>The step to show now, or null before start.</summary>
    public DialogStep? Current => _session?.Current;

    public bool IsFinished => _session?.IsFinished ?? false;

    /// <summary>Lines and choices so far.</summary>
    public IReadOnlyList<TranscriptEntry> Transcript => _session?.Transcript ?? Array.Empty<TranscriptEntry>();

    public void SetStanding(string characterId, double value)
    {
        _standing[characterId] = value;
        _standingStore.SetCharacter(PreviewPlayerId, characterId, value);
    }

    public void SetFactionStanding(string factionId, double value)
    {
        _factionStanding[factionId] = value;
        _standingStore.SetFaction(PreviewPlayerId, factionId, value);
    }

    public void SetQuestState(string questId, QuestState state)
    {
        _quests[questId] = state;
        _questService.Set(PreviewPlayerId, questId, state);
    }

    public void SetObjective(string questId, string objectiveId, bool complete)
    {
        _objectives[(questId, objectiveId)] = complete;
        _questService.SetObjective(PreviewPlayerId, questId, objectiveId, complete);
    }

    /// <summary>
    /// Sets a variable of the preview player. The owner is resolved like the runtime does (global, the player,
    /// the player with the graph's character, or the session for dialog scope), so dialog and character scopes
    /// take effect once a graph is started.
    /// </summary>
    public void SetVariable(VariableScope scope, string name, object? value)
    {
        _variables[(scope, name)] = ParamBag.Normalize(value);
        if (_session is not null) _variableStore.Set(new VariableKey(scope, VariableOwners.Resolve(scope, _session.Context), name), value);
        else if (scope is VariableScope.Global or VariableScope.Player)
            _variableStore.Set(new VariableKey(scope, scope == VariableScope.Global ? "" : PreviewPlayerId, name), value);
    }

    /// <summary>Starts <paramref name="graphId"/> (at <paramref name="nodeId"/> or its entry) with fresh services.</summary>
    /// <exception cref="DialogException">Unknown graph, character or node.</exception>
    public async Task<DialogStep> StartAsync(string graphId, string? nodeId = null, CancellationToken ct = default)
    {
        Rebuild();
        _session = _engine.CreateSession(PreviewPlayerId, graphId, Locale);
        foreach (var ((scope, name), value) in _variables)
            _variableStore.Set(new VariableKey(scope, VariableOwners.Resolve(scope, _session.Context), name), value);
        return await _session.StartAsync(nodeId, ct);
    }

    public Task<DialogStep> AdvanceAsync(CancellationToken ct = default) => Started().AdvanceAsync(ct);

    public Task<DialogStep> ChooseAsync(string optionId, CancellationToken ct = default) => Started().ChooseAsync(optionId, ct);

    /// <summary>Re-renders the current step against the current context (see <see cref="IDialogSession.Refresh"/>).</summary>
    public DialogStep Refresh() => Started().Refresh();

    /// <summary>Drops the session, transcript and event log. Configured context values are kept.</summary>
    public void Reset() => Rebuild();

    /// <summary>
    /// Standing, quest and variable values of the configured entries as a bag, read live so effects show up.
    /// Keys: <c>standing.&lt;id&gt;</c>, <c>faction.&lt;id&gt;</c>, <c>quest.&lt;id&gt;</c> (not_started, active, completed, failed),
    /// <c>objective.&lt;quest&gt;.&lt;objective&gt;</c> and <c>var.&lt;scope&gt;.&lt;name&gt;</c>.
    /// </summary>
    public ParamBag ContextSummary()
    {
        var values = new Dictionary<string, object?>();
        foreach (var id in _standing.Keys) values["standing." + id] = _standingStore.GetCharacter(PreviewPlayerId, id);
        foreach (var id in _factionStanding.Keys) values["faction." + id] = _standingStore.GetFaction(PreviewPlayerId, id);
        foreach (var id in _quests.Keys) values["quest." + id] = QuestName(_questService.GetState(PreviewPlayerId, id));
        foreach (var (quest, objective) in _objectives.Keys) values[$"objective.{quest}.{objective}"] = _questService.IsObjectiveComplete(PreviewPlayerId, quest, objective);
        foreach (var ((scope, name), configured) in _variables)
        {
            var live = _session is null ? configured : _variableStore.Get(new VariableKey(scope, VariableOwners.Resolve(scope, _session.Context), name));
            values[$"var.{scope.ToString().ToLowerInvariant()}.{name}"] = live;
        }
        return new ParamBag(values);
    }

    public void Dispose()
    {
        Events?.Dispose();
        _engine?.Dispose();
    }

    private IDialogSession Started() => _session ?? throw new DialogException("The preview has not been started. Call StartAsync first.");

    private void Rebuild()
    {
        Dispose();
        _session = null;
        _standingStore = new InMemoryStandingStore();
        _questService = new InMemoryQuestService();
        _variableStore = new InMemoryVariableStore();
        foreach (var (id, value) in _standing) _standingStore.SetCharacter(PreviewPlayerId, id, value);
        foreach (var (id, value) in _factionStanding) _standingStore.SetFaction(PreviewPlayerId, id, value);
        foreach (var (id, state) in _quests) _questService.Set(PreviewPlayerId, id, state);
        foreach (var ((quest, objective), complete) in _objectives) _questService.SetObjective(PreviewPlayerId, quest, objective, complete);
        foreach (var ((scope, name), value) in _variables.Where(v => v.Key.Scope is VariableScope.Global or VariableScope.Player))
            _variableStore.Set(new VariableKey(scope, scope == VariableScope.Global ? "" : PreviewPlayerId, name), value);

        var services = DialogServicesFactory.CreateInMemory(_content, null, _synthesizer, _registry) with
        {
            Standing = new StandingService(_standingStore, new WeightedStandingPolicy(), StandingTiers.Default, _content.GetFaction),
            Quests = _questService,
            Variables = _variableStore,
            Voice = Voice,
        };
        _engine = new DialogEngine(services);
        Events = new EventLog(services.Events);
    }

    private static string QuestName(QuestState state) => state switch
    {
        QuestState.NotStarted => "not_started",
        QuestState.Active => "active",
        QuestState.Completed => "completed",
        _ => "failed",
    };
}
