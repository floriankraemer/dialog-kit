# Integrating DialogKit into a game

This page walks through connecting DialogKit to your game's systems. Examples use a village game with a merchant, a guard captain and a thieves' guild.

## What you provide

| Port | Why | Default |
| --- | --- | --- |
| `IQuestService` | Reads and changes quest state | In-memory dictionary (testing only) |
| `IStandingStore` | Persists personal and faction standing | In-memory |
| `IVariableStore` | Persists flags and numbers | In-memory |
| `IVisitHistory` | Remembers visited nodes and chosen options | In-memory |
| `ILocalizer` | Translates `LocalizedText` | `InMemoryLocalizer`, or `GodotLocalizer` in Godot |
| `IDialogAiProvider` | Optional AI backend | None (AI lines use fallbacks) |

Everything else, such as the engine, registry, condition evaluator and event bus, ships with the toolkit.

## Quest service

The toolkit never owns quests. Implement `IQuestService` over your quest system.

```csharp
public sealed class GameQuestService : IQuestService
{
    private readonly QuestLog _log;   // your game's quest log
    public GameQuestService(QuestLog log) => _log = log;

    public QuestState GetState(string playerId, string questId) => _log.For(playerId).StateOf(questId) switch
    {
        GameQuestState.Unknown => QuestState.NotStarted,
        GameQuestState.Running => QuestState.Active,
        GameQuestState.Done    => QuestState.Completed,
        _                      => QuestState.Failed,
    };

    public bool IsObjectiveComplete(string playerId, string questId, string objectiveId) =>
        _log.For(playerId).Objective(questId, objectiveId).Done;

    public void Start(string playerId, string questId) => _log.For(playerId).Start(questId);

    // objectiveId == null: advance one step.
    public void Advance(string playerId, string questId, string? objectiveId)
    {
        var q = _log.For(playerId);
        if (objectiveId is null) q.NextStep(questId); else q.CompleteObjective(questId, objectiveId);
    }

    public void Complete(string playerId, string questId) => _log.For(playerId).Complete(questId);
    public void Fail(string playerId, string questId) => _log.For(playerId).Fail(questId);
}
```

Authors then write `quest_state` and `quest_objective` conditions and `quest_start|advance|complete|fail` effects. The handlers call this class.

## Standing store and policy

`IStandingStore` holds raw numbers. Back it with your save data.

```csharp
public sealed class SaveGameStandingStore : IStandingStore
{
    private readonly PlayerData _data;
    public SaveGameStandingStore(PlayerData data) => _data = data;

    public double GetCharacter(string playerId, string characterId) => _data.Of(playerId).Reputation.GetValueOrDefault("c:" + characterId);
    public void SetCharacter(string playerId, string characterId, double value) => _data.Of(playerId).Reputation["c:" + characterId] = value;
    public double GetFaction(string playerId, string factionId) => _data.Of(playerId).Reputation.GetValueOrDefault("f:" + factionId);
    public void SetFaction(string playerId, string factionId, double value) => _data.Of(playerId).Reputation["f:" + factionId] = value;
}
```

The default policy is `WeightedStandingPolicy` (1.0 personal + 0.5 faction). To change it, implement `IStandingPolicy.Effective(double personal, double? faction)` and pass it to the standing service. The tiers (hostile, unfriendly, neutral, friendly, honored, exalted) can be replaced with your own list of `StandingTier`.

Your game can change standing directly with `IStandingService.ChangePersonal` and `ChangeFaction`, for example when the player steals from the merchant. Faction changes spill over by default.

## Variables

`IVariableStore` takes a `VariableKey(Scope, Owner, Name)`. Scopes are `Global`, `Player`, `Character` (owner `playerId/characterId`) and `Dialog` (owner is the session id, initialized from `DialogGraph.LocalVariables`). Values follow the `ParamBag` rules. Wrap your own save data like this:

```csharp
public sealed class SaveGameVariableStore : IVariableStore
{
    private readonly Dictionary<VariableKey, object?> _values;
    public SaveGameVariableStore(Dictionary<VariableKey, object?> values) => _values = values;
    public object? Get(VariableKey key) => _values.TryGetValue(key, out var v) ? v : null;
    public void Set(VariableKey key, object? value) => _values[key] = ParamBag.Normalize(value);
}
```

Dialog-scoped variables vanish with the session. Keep Player and Character scopes in your save file.

## Events

Subscribe to the bus to make the world react. Option and end nodes publish events from content, and the runtime publishes lifecycle events.

```csharp
var subscription = services.Events.Subscribe("shop.open", e =>
{
    var shop = e.Payload.GetString("shop");
    ShopUi.Open(e.Context.PlayerId, e.Context.CharacterId!, shop);
});

services.Events.Subscribe(DialogEventNames.Ended, e => Camera.ReleaseFocus());
services.Events.Subscribe(null, e => Telemetry.Log(e.Name));   // null = all events

subscription.Dispose();   // unsubscribe
```

Event names in content are free text. A merchant option might publish `shop.open` with payload `{ "shop": "general" }`. The guard captain's end node might publish `guild.hunt_started`. Agree on names with your content authors and document them for your project.

Handlers run synchronously inside the session call. Keep them short. Start long work (animations, scene changes) with a deferred call.

## Using DialogRunner in Godot

`DialogRunner` is a node that wraps an `IDialogEngine` and one session. It emits signals:

- `LineShown`: a line to display.
- `ChoicesPresented`: options to pick from.
- `DialogEnded`: the dialog is over, with the outcome.
- `DialogEvent`: any event published during the dialog.

A minimal UI script:

```csharp
public partial class DialogPanel : Control
{
    [Export] public DialogRunner Runner = null!;
    [Export] public Label SpeakerLabel = null!;
    [Export] public RichTextLabel TextLabel = null!;
    [Export] public VBoxContainer OptionsBox = null!;

    public override void _Ready()
    {
        Runner.LineShown += OnLine;
        Runner.ChoicesPresented += OnChoices;
        Runner.DialogEnded += _ => Hide();
    }

    public void Talk(string playerId, string characterId) => Runner.StartForCharacter(playerId, characterId);

    private void OnLine(string speaker, string text, bool isAi)
    {
        Show();
        OptionsBox.QueueFreeChildren();
        SpeakerLabel.Text = speaker;
        TextLabel.Text = text;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_accept") && OptionsBox.GetChildCount() == 0) Runner.Advance();
    }

    private void OnChoices(string? prompt, Godot.Collections.Array options) { /* one Button per option, Pressed -> Runner.Choose(id) */ }
}
```

The exact signal and method signatures are defined on the node class. Check `addons/dialogkit/Godot/DialogRunner.cs`. The runner returns text that is already translated for the current locale. All player-visible strings come from `LocalizedText`, so your UI should add no text of its own.

Show disabled options greyed out with their `DisabledReason`. Do not hide them in the UI, since the session already hid the options authors wanted hidden.

## Save and load

`IDialogSession.Snapshot()` returns a `DialogSnapshot` (session id, player id, graph, character, node, locale, transcript and generated text). Store it as JSON with your save game. `IDialogEngine.Restore(snapshot)` rebuilds the session at the same step. If the step was an AI line, `CurrentGeneratedText` makes the restored line identical.

Variables, standing, visits and quest state are not part of the snapshot. They live in the ports you provided, so save them with your own save data. Save both together, or a restored session may disagree with the world.

Most games save outside dialogs and need nothing here. Snapshot support matters for games that allow saving mid-conversation, or for rejoining a multiplayer session.

## Multiplayer: host authoritative

Run dialog on the host. Clients never evaluate conditions or apply effects.

1. The host owns `DialogServices` and creates one session per talking player.
2. The host sends the client the current step: line text and speaker, or the option ids, texts and enabled flags.
3. The client shows it and sends back an option id (or an advance request).
4. The host validates the id through `ChooseAsync`, which rejects ids that are not enabled, then sends the next step.
5. Events published on the host's bus trigger host-side game logic. Replicate world changes with your normal networking.

Use the player id to separate state. Two players can talk to the same merchant with different standing and different once-only history. After a reconnect the host can send the step again from `Session.Current`, or restore from a snapshot. Never trust a client for anything except the option id.

## Localization

Set the session `locale` when you create it. In Godot use `GodotLocalizer`, which reads the project's `TranslationServer`. Import the CSV from `export_localization` as a translation. See [localization.md](localization.md).

In plain C#, use `InMemoryLocalizer` and load the translations you want.

## Validation in CI

`DialogValidator.ValidateAll(content, registry, options)` returns `ValidationIssue`s with severity and code. Run it in a test with your real registry, including extensions, so unknown handler types and dangling targets fail the build. Pass `ValidationOptions.Locales` to also report missing translations as warnings.
