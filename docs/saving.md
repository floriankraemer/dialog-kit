# Saving and loading dialog state

**DialogKit does not save anything on its own.** Standing, quest states, variables, visit history, once-only choices and running sessions live in the in-memory stores that `DialogServicesFactory.CreateInMemory` builds. They exist only while the game runs and are gone when it closes. Your game has to save them explicitly, and load them again at start. This page shows how.

## What is in the save data

`DialogSaveData` is a plain record with these parts:

| Part | Content |
| --- | --- |
| `Format` | The format version, currently `1` |
| `Standing` | Per player: personal standing per character and standing per faction |
| `Quests` | Per player: quest states and completed objectives |
| `Variables` | Variables of all scopes (global, player, character, dialog): scope, owner, name, value |
| `Visits` | Per player: visit counts per node and the chosen options (this is what keeps once-only options hidden) |
| `Sessions` | `DialogSnapshot`s of the sessions that were open when you saved (optional) |
| `SkippedParts` | Parts or entries that could not be saved, with a reason |

Variable values are limited to `null`, `bool`, `long`, `double` and `string`. The in-memory store holds numbers as `double`, so they come back as `double`. A variable with another value (for example a list) is left out of the save and named in `SkippedParts`.

The content (graphs, characters, factions) and the localization are not part of the save data. They come from your content files.

## Saving and loading in plain .NET

```csharp
using DialogKit.Core;
using DialogKit.Serialization;

// Save: capture the state, turn it into JSON, write it where you like.
DialogSaveData data = DialogSaveState.Capture(services, openSessions);   // openSessions is optional
File.WriteAllText("slot1.json", DialogSaveJson.Write(data));

// Load: read the JSON, restore it into the services of the new run.
var loaded = DialogSaveJson.Read(File.ReadAllText("slot1.json"));
DialogRestoreResult result = DialogSaveState.Restore(services, loaded);
```

`Restore` replaces the content of each store with the saved content. A part that is missing in the data leaves its store as it is. Restore into the services of a fresh run, before you start dialogs.

`DialogSaveJson.Read` throws a `DialogFormatException` when the text is not valid save data. `DialogSaveState.Restore` throws a `NotSupportedException` for data with a newer format than the library reads.

## Saving and loading in Godot

`DialogSaveFile` does this with Godot's `FileAccess`, so `user://` paths work:

```csharp
using DialogKit.GodotAdapters;

// When the game saves:
DialogSaveFile.Save("user://dialog.save.json", services);

// When the game starts (returns null when there is no save yet):
var data = DialogSaveFile.Load("user://dialog.save.json", services);
```

`Save` creates the folder, writes `path.tmp` first and renames it to `path`, so an interrupted save does not destroy the previous file. It returns the captured `DialogSaveData`. `Load` restores the stores and returns the data, or null when the file does not exist. It throws a `DialogFormatException` for a damaged file or an unknown format.

Call these from your own save system: when the player saves, on quit, or at checkpoints. DialogKit never calls them itself.

## Saving in the middle of a conversation

Pass the open sessions to `Save` (or `Capture`). With a `DialogRunner` that is its `Session`:

```csharp
DialogSaveFile.Save(path, services, runner.IsRunning ? new[] { runner.Session! } : null);
```

`runner.Snapshot()` returns the snapshot of the current session (or null) if you want to store it yourself. Only sessions that have been started are saved; others are listed in `SkippedParts`.

After loading, resume each saved session. The step shown is the one that was open when you saved:

```csharp
var data = DialogSaveFile.Load(path, services);
if (data is { Sessions.Count: > 0 })
    runner.Restore(data.Sessions[0]);          // Godot: restores and shows the step
// pure .NET: var session = engine.Restore(snapshot);
```

Restoring a session does not publish events, run effects or call the AI. An AI-generated line comes back with the same text, because the snapshot keeps it. Restore the stores first (as `Load` does) and the session second, so conditions see the saved world.

## Games with their own stores

`DialogSaveState` saves the stores that implement `IExportableState<TData>`:

```csharp
public interface IExportableState<TData>
{
    TData ExportState();
    void ImportState(TData data);   // replaces the content
}
```

The four in-memory stores implement it (`InMemoryStandingStore` with `StandingSaveData`, `InMemoryQuestService` with `QuestSaveData`, `InMemoryVariableStore` with `VariableSaveData`, `InMemoryVisitHistory` with `VisitSaveData`). Standing is found through `StandingService.Store`.

If your game replaced a store with its own implementation (for example a quest system), you have two options:

- Implement `IExportableState<QuestSaveData>` (or the matching type) on your class. It is then saved and restored with the rest.
- Leave it out and save that part with the game's own save system. `Capture` and `Restore` do not fail: they skip the store and list it in `SkippedParts` (`"standing"`, `"quests"`, `"variables"` or `"visits"`), so you can check that nothing was dropped by accident.

## Format and versions

The JSON is indented, the keys have a fixed order and the entries are sorted, so the same state gives the same text. It starts with `"format": 1`. A reader refuses a file with a higher format number with a message that says so, instead of loading it wrongly. Future versions that change the layout will raise the number and keep reading the older formats.

A shortened example:

```json
{
  "format": 1,
  "standing": { "characters": [ { "player": "hero", "id": "mara", "value": 12.5 } ], "factions": [] },
  "quests": { "states": [ { "player": "hero", "quest": "ledger", "state": "Active" } ], "objectives": [] },
  "variables": [ { "scope": "Global", "owner": "", "name": "gold", "value": 12.0 } ],
  "visits": { "nodes": [ { "player": "hero", "graph": "mara_main", "node": "greet", "count": 1 } ], "options": [] }
}
```

A number with a decimal point reads back as `double`, one without as `long`.
