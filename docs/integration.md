# Integrating DialogKit into a game

This page walks through connecting DialogKit to your game's systems. Examples use a village game with a merchant, a guard captain and a thieves' guild. `demo/` is a small working integration of the same pieces: `demo/scripts/DemoGame.cs` builds the services (class `GameHost`) and `demo/DemoMain.cs` is the UI.

## What you provide

`DialogServices` is the bundle of everything a session needs. `DialogServicesFactory.CreateInMemory` fills it with the defaults below, and you replace the parts that belong to your game.

**State is not saved automatically.** The in-memory stores lose standing, quests, variables and visit history when the game closes. Save and load them yourself with `DialogSaveFile` or `DialogSaveState`; see [saving.md](saving.md).

| Port | Why | Default of `CreateInMemory` |
| --- | --- | --- |
| `IQuestService` | Reads and changes quest state | `InMemoryQuestService` (testing only) |
| `IStandingStore` | Persists personal and faction standing | `InMemoryStandingStore`, wrapped by `StandingService` |
| `IVariableStore` | Persists flags and numbers | `InMemoryVariableStore` |
| `IVisitHistory` | Remembers visited nodes and chosen options | `InMemoryVisitHistory` |
| `ILocalizer` | Translates `LocalizedText` | `PassThroughLocalizer` (authored text). Use `InMemoryLocalizer` or `GodotLocalizer` for translations |
| `ITextArgumentsProvider` (list `DialogServices.TextArguments`) | Supplies values for `{name}` placeholders in dialog text (player name, gold ...), see [localization](localization.md#placeholders) | `{character}`, `{player}` and dialog variables |
| `IDialogAiProvider` | Optional AI backend, wrapped in an `ILineSynthesizer` | None (AI lines use their fallbacks) |

The content (`IDialogContentProvider`, normally a `DialogDatabase`), the handler registry, the event bus (`DialogEventBus`) and the random source (`SystemRandomSource`) also come from the factory. Pass your own `IRandomSource` for reproducible runs.

`CreateInMemory` takes content, localizer, synthesizer and registry. To replace the quest service, the stores or the standing policy, build `DialogServices` yourself or change the result with `with`:

```csharp
var services = DialogServicesFactory.CreateInMemory(load.Database, localizer, synthesizer, registry) with
{
    Quests = new GameQuestService(questLog),
    Variables = new SaveGameVariableStore(saveData.Variables),
    Visits = new SaveGameVisitHistory(saveData),
    Standing = new StandingService(new SaveGameStandingStore(saveData), new WeightedStandingPolicy(), StandingTiers.Default, load.Database.GetFaction),
    OnListenerError = ex => GD.PushWarning("Dialog listener failed: " + ex.Message),
};
```

All `DialogServices` properties are `required` or `init`, so `with` works. The standing service in `CreateInMemory` takes the faction lookup from the content (needed for spillover). Do the same when you build your own `StandingService`.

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

Authors then write `quest_state` and `quest_objective` conditions and `quest_start`, `quest_advance`, `quest_complete` and `quest_fail` effects. The handlers call this class.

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

`StandingService(store, policy, tiers, factionLookup, options)` combines the store, an `IStandingPolicy`, the tier list and optional `StandingOptions` (`Min` and `Max`, which clamp every change; unbounded by default). The default policy is `WeightedStandingPolicy` (1.0 times personal plus 0.5 times faction; a character without a faction uses personal standing only). To change it, pass `new WeightedStandingPolicy(personalWeight, factionWeight)` or your own `IStandingPolicy.Effective(double personal, double? faction)`.

The default tiers are `StandingTiers.Default`: `hostile`, `unfriendly`, `neutral`, `friendly`, `honored` and `exalted`, with minimum values of no lower bound, -50, -10, 10, 50 and 100. Pass your own `IReadOnlyList<StandingTier>` to replace them. Each tier has an id, a minimum and a `LocalizedText` name. The default names have translations in `addons/dialogkit/i18n/dialogkit.csv` (see [localization.md](localization.md)).

Your game can change standing directly with `IStandingService.ChangePersonal` and `ChangeFaction`, for example when the player steals from the merchant. A faction change spills over by default: related factions change by `delta` times the relation weight of the faction (one level, not recursively). Pass `spillover: false` to avoid it.

## Variables

`IVariableStore` takes a `VariableKey(Scope, Owner, Name)`. Scopes are `Global`, `Player` (owner is the player id), `Character` (owner `playerId/characterId`) and `Dialog` (owner is the session id, initialized from `DialogGraph.LocalVariables`). Values follow the `ParamBag` rules. Wrap your own save data like this:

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

Subscribe to the bus to make the world react. Option, action and end nodes publish events from content, and the runtime publishes lifecycle events.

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

Lifecycle events (`DialogEventNames`): `dialog.started`, `node.entered` (payload `node`, `kind`), `line.shown` (`speaker`, `text`), `option.chosen` (`option`, `node`), `dialog.ended` (`outcome`) and `ai.fallback` (`node`, `reason`; an AI line used its authored text, see [ai.md](ai.md)). Every `DialogEvent` carries a `DialogEventContext` with the session id, player id, character id, graph id and node id.

Event names in content are free text. A merchant option might publish `shop.open` with payload `{ "shop": "general" }`. The guard captain's end node might publish `guild.hunt_started`. Agree on names with your content authors and document them for your project.

Handlers run synchronously inside the session call, in subscription order. Keep them short. Start long work (animations, scene changes) with a deferred call.

A listener that throws never breaks a session. The session catches the exception and reports it to `DialogServices.OnListenerError` (an `Action<Exception>`). When you leave it null, the error goes to `System.Diagnostics.Trace`. The other listeners still run. If you publish on the bus yourself, `DialogEventBus.Publish` runs all handlers and then throws one `AggregateException` with every error.

Extensions can also register event listeners (`IDialogExtensionRegistry.AddEventListener`). `DialogEngine` subscribes them when it is created, so create the engine after the registry is complete, and dispose it when you are done. See [extending.md](extending.md).

## Using DialogRunner in Godot

`DialogRunner` is a node (`DialogKit.GodotAdapters`, `[GlobalClass]`) that drives one session at a time and turns it into signals, so C# and GDScript UIs can use it. Give it the engine, then start a dialog:

```csharp
var runner = new DialogRunner { Name = "DialogRunner" };
AddChild(runner);
runner.Initialize(engine);                        // IDialogEngine; required before the first start
runner.StartForCharacter("player1", "merchant");  // or StartDialog(playerId, graphId, locale)
```

Methods: `StartDialog(playerId, graphId, locale = "")`, `StartForCharacter(playerId, characterId, locale = "")`, `Restore(snapshot)`, `Advance()` and `Choose(optionId)`. An empty locale means `TranslationServer.GetLocale()`. Properties: `Session` (the current `IDialogSession`, or null) and `IsRunning`. The runner joins the scene tree group `dialogkit_runners` while it is in the tree.

Signals:

| Signal | Arguments | When |
| --- | --- | --- |
| `LineShown` | `speakerId`, `speakerName`, `text`, `aiGenerated` | A line is shown. Call `Advance()` to continue |
| `ChoicesPresented` | `prompt`, `options` | Options to pick. `options` is an array of dictionaries with `id`, `text`, `enabled` and `reason`. With voice files, each also has `voice` (a path, or empty) `prompt` is empty when there is none |
| `VoiceRequested` | `path` | The step just shown (a line, or a choice prompt) has a voice file. Emitted right after `LineShown` or `ChoicesPresented` |
| `VoiceFinished` | none | The runner's voice player reached the end of a clip. Not emitted when the clip is stopped early |
| `DialogEnded` | `outcome` | The dialog is over. `outcome` is empty when none was set |
| `DialogEventRaised` | `name`, `payload` | Every bus event of the current session, lifecycle and content-defined |
| `DialogError` | `message` | A call failed (no engine, unknown graph, a disabled option, a failing handler). The runner pushes a Godot warning too and keeps the dialog as it was |

`speakerName` is already translated. For a character it is the translated character name. For the speaker ids `player` and `narrator` it uses the keys `dialogkit.speaker.player` ("You") and `dialogkit.speaker.narrator` (empty fallback). Everything else the UI shows (`text`, option texts, `prompt`, `reason`) is translated as well, so your UI should add no text of its own.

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
        Runner.DialogError += message => GD.PushWarning(message);
    }

    public void Talk(string playerId, string characterId) => Runner.StartForCharacter(playerId, characterId);

    private void OnLine(string speakerId, string speakerName, string text, bool aiGenerated)
    {
        Show();
        foreach (var child in OptionsBox.GetChildren()) child.QueueFree();
        SpeakerLabel.Text = speakerName;
        TextLabel.Text = text;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_accept") && OptionsBox.GetChildCount() == 0) Runner.Advance();
    }

    private void OnChoices(string prompt, Godot.Collections.Array options)
    {
        foreach (var child in OptionsBox.GetChildren()) child.QueueFree();
        foreach (var variant in options)
        {
            var o = variant.AsGodotDictionary();
            var id = o["id"].AsString();
            var button = new Button { Text = o["text"].AsString(), Disabled = !o["enabled"].AsBool(), TooltipText = o["reason"].AsString() };
            button.Pressed += () => Runner.Choose(id);
            OptionsBox.AddChild(button);
        }
    }
}
```

`demo/DemoMain.cs` is a longer version that also reacts to `shop.open` and `quest.reward` events. A UI that does not use Godot nodes can skip the runner and call the session directly, as in the quick start in [README.md](README.md).

## Voice

Voice lines are audio files that sit next to the text. The toolkit finds them, the game plays them. The lookup is the port `IVoiceResolver` (`Resolve(VoiceRequest)` returns a path or null). `DialogServices.Voice` holds it, and when it is set the session fills `LineStep.VoicePath`, `ChoiceStep.PromptVoicePath` and `PresentedOption.VoicePath`. AI-generated lines have no voice.

In Godot:

1. Put the files where the pattern expects them. The default is `res://voice/{locale}/{key}` plus an extension (`.ogg`, `.wav`, `.mp3` are tried in that order), so the line with key `dlg.merchant.greet` in German is `res://voice/de/dlg.merchant.greet.ogg`. Change the pattern with the project setting `dialogkit/voice_pattern`. Set `dialogkit/voice_fallback_locale` to name a locale that is tried last when the requested one has no file. See [localization.md](localization.md) for the lookup order and the other tokens.
2. Give the services the resolver: `GodotVoice.CreateResolver()` builds a `ConventionVoiceResolver` from those two settings and probes files with `ResourceLoader.Exists`.

```csharp
var services = DialogServicesFactory.CreateInMemory(content, localizer) with { Voice = GodotVoice.CreateResolver() };
```

3. Let the runner play the files. Add an `AudioStreamPlayer` (or `AudioStreamPlayer2D` or `AudioStreamPlayer3D`) and set the runner's `VoicePlayer` export to its path. With `AutoPlayVoice` on (the default) the runner loads the file and plays it when the step is shown, and stops it when the step changes or the dialog ends. Set `AutoPlayVoice` to false, or leave `VoicePlayer` empty, to handle the `VoiceRequested` signal and the `voice` key of the option dictionaries yourself. `PlayVoice(path)` and `StopVoice()` are public for that, for example to play an option's file when the mouse hovers over it.

A missing or unloadable file is skipped without an error: the line is shown without sound.

## Refreshing after external events

A step is computed once, when it is reached. If the world changes while it is on screen (a quest completes, standing changes, a variable is set by game code), the shown options may be out of date. `DialogRunner.Refresh()` calls `IDialogSession.Refresh()`, which re-evaluates the current step without running effects, publishing events, recording visits or calling the AI. If the result differs from what is shown, the runner emits `LineShown` or `ChoicesPresented` again (and restarts the voice); if nothing changed it emits nothing. It does nothing when no dialog is running.

```csharp
// A game event changes the world while a conversation is open.
void OnLedgerPickedUp()
{
    services.Variables.Set(new VariableKey(VariableScope.Player, playerId, "has_ledger"), true);
    runner.Refresh();   // options that depend on "has_ledger" now enable or appear
}
```

Show disabled options greyed out with their reason. Do not hide them in the UI, since the session already hid the options authors wanted hidden.

Loading content in Godot: `GodotContentSource("res://dialog")` reads the JSON files recursively from a `res://` or `user://` folder. Pass it to `DialogContentLoader.Load(source, new DialogJsonSerializer())` and show `LoadResult.Issues` in your logs. `GodotWorkspace` is the writable counterpart that the editor uses.

## Save and load

`IDialogSession.Snapshot()` returns a `DialogSnapshot`: session id, player id, graph id, character id, current node id, locale, transcript, `CurrentGeneratedText` and `Outcome`. It is a plain record, so store it with your save game in whatever format you use. `IDialogEngine.Restore(snapshot)` rebuilds the session at the same step (`DialogRunner.Restore(snapshot)` does that and shows the step). Restoring does not publish events, apply effects or call the AI. If the step was an AI line, `CurrentGeneratedText` makes the restored line identical.

A finished session has `NodeId == null` in its snapshot. `Outcome` holds how it ended, and a restored session reports it in its `EndStep`. `Snapshot()` throws on a session that was never started.

Variables, standing, visits and quest state are not part of the snapshot. `DialogSaveState` and `DialogSaveFile` save them together with the open sessions; see [saving.md](saving.md). Save both together, or a restored session may disagree with the world.

Most games save outside dialogs and need nothing here. Snapshot support matters for games that allow saving mid-conversation, or for rejoining a multiplayer session.

## Multiplayer: host authoritative

Run dialog on the host. Clients never evaluate conditions or apply effects.

1. The host owns `DialogServices` and creates one session per talking player.
2. The host sends the client the current step: line text and speaker, or the option ids, texts and enabled flags. `VariantConversion.StepToDictionary` turns a step into a Godot dictionary for this.
3. The client shows it and sends back an option id (or an advance request).
4. The host validates the id through `ChooseAsync`, which rejects ids that are not enabled, then sends the next step.
5. Events published on the host's bus trigger host-side game logic. Replicate world changes with your normal networking.

Use the player id to separate state. Two players can talk to the same merchant with different standing and different once-only history. After a reconnect the host can send the step again from `session.Current`, or restore from a snapshot. Never trust a client for anything except the option id.

## Localization

Pass the session `locale` when you create a session, or leave it empty on `DialogRunner` to use the current locale of Godot. Choose the localizer when you build the services:

- `new GodotLocalizer()` reads the translations that Godot imported from your CSV files (Project Settings > Localization > Translations).
- `new InMemoryLocalizer(CsvLocalizationReader.Read(csvText))` reads the CSV itself and works without imports, also in headless tests.

Add `addons/dialogkit/i18n/dialogkit.csv` to your translations for the standing tier names and the "You" speaker name. See [localization.md](localization.md).

## Validation in CI

`new DialogValidator().ValidateAll(content, registry, options)` returns `ValidationIssue`s with severity and code. Run it in a test with your real registry, including extensions, so unknown handler types and dangling targets fail the build. Pass `ValidationOptions { Locales = ..., Localizer = ... }` to also report missing translations as warnings. `tests/DialogKit.Tests/Demo/DemoContentTests.cs` does this for the demo content.

## Debugging a running game with MCP

`DialogMcpRuntimeBridge` is a node that lets an MCP client look into a running game: it serves the content, validation and simulation tools plus `dialog_runtime_sessions` and `dialog_runtime_choose` for the `DialogRunner` nodes in the scene. It listens on `127.0.0.1` only, does nothing in release builds, and is off unless a port is set (the exported `Port` property or the environment variable `DIALOGKIT_MCP_PORT`).

```csharp
var bridge = new DialogMcpRuntimeBridge { Name = "McpBridge" };
AddChild(bridge);
bridge.Initialize(engine, workspace: null, ai: provider);   // workspace and ai are optional
```

Pass your engine, so the tools use the same handler registry as the game. Tools, protocol and security notes are in [mcp.md](mcp.md).
