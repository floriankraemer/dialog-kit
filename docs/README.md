# DialogKit

DialogKit is a dialog toolkit for NPC conversations in Godot 4, written in C#. It does not assume a particular game. Quests, inventory, combat and any other game system stay in your game and talk to the toolkit through small interfaces.

## Features

- Branching dialog graphs with line, choice, branch, action, jump, AI line, end and custom nodes.
- Conditions and effects as plug-in handlers. Ten conditions and seven effects are built in.
- Standing: personal standing per character and faction standing per faction, combined by a policy, grouped into tiers (hostile to exalted). Faction relations spill changes over to allied and rival factions.
- Quest-aware options through `IQuestService`. The toolkit never stores quest data.
- Outcome events (`dialog.started`, `option.chosen`, content-defined events) on an event bus that your game systems subscribe to.
- Once-only options, hidden or disabled options, dialog, character, player and global variables.
- Localization with stable keys, CSV export in Godot's translation format, a missing-translation check and built-in English and German texts for the toolkit's own strings.
- AI support: character personas, AI-generated lines with an authored fallback, and live role-play where the AI can only trigger authored outcomes. Providers: Anthropic API, Ollama, offline mock.
- A Godot editor tab with a graph editor, generated inspector forms, validator panel and preview simulator.
- An MCP server (`dialog_*` tools) so an AI client can author, validate and play-test dialogs.
- Save and load of dialog state and open sessions (explicit, not automatic; see [saving.md](saving.md)), and a host-authoritative model for multiplayer.

## Install

1. Copy `addons/dialogkit` into your project's `addons/` folder.
2. Build the C# solution once so Godot picks up the scripts.
3. Enable the plugin under Project > Project Settings > Plugins.
4. Put dialog content (JSON) in a folder such as `res://dialog/`. The editor reads the folder from the project setting `dialogkit/content_root` (default `res://dialog`). See [data-format.md](data-format.md).
5. Optional: import `addons/dialogkit/i18n/dialogkit.csv` as a translation, so the standing tier names and the "You" speaker name are translated. See [localization.md](localization.md).

The pure layers (`Core`, `Serialization`, `Localization`, `Ai`, `Authoring`, `Mcp`) do not reference Godot, so you can also use them in a server or in tests.

## Quick start

This loads content from a folder, builds the services with the in-memory defaults and plays a conversation in a console. The same code runs as a test in `tests/DialogKit.Tests/Docs/QuickStartTests.cs`, against the demo content.

```csharp
using System;
using System.Linq;
using DialogKit.Core;
using DialogKit.Serialization;

// Characters, factions and dialogs from *.character.json, *.faction.json and *.dialog.json files.
var load = DialogContentLoader.Load(new FileSystemContentSource("dialogs"), new DialogJsonSerializer());
foreach (var issue in load.Issues) Console.Error.WriteLine($"{issue.Code}: {issue.Message}");

// Standing, quests, variables, visit history, event bus and random source, all in memory.
var services = DialogServicesFactory.CreateInMemory(load.Database);
using var engine = new DialogEngine(services);

services.Events.Subscribe(DialogEventNames.Ended, e => Console.WriteLine("dialog ended: " + e.Payload.GetString("outcome")));

var session = engine.CreateSessionForCharacter("player1", "merchant", "en");
var step = await session.StartAsync();
while (step is not EndStep)
{
    if (step is LineStep line)
    {
        Console.WriteLine($"{line.SpeakerId}: {line.Text}");
        step = await session.AdvanceAsync();
    }
    else if (step is ChoiceStep choice)
    {
        foreach (var o in choice.Options)
            Console.WriteLine($"[{o.Id}] {o.Text}{(o.Enabled ? "" : " (" + o.DisabledReason + ")")}");
        // Take the last enabled option; in the demo content that is the goodbye.
        step = await session.ChooseAsync(choice.Options.Last(o => o.Enabled).Id);
    }
}
```

`DialogContentLoader.Load` returns a `LoadResult` with the `Database` and a list of `Issues`. A broken file is reported as an issue and skipped. `DialogServicesFactory.CreateInMemory(content, localizer, synthesizer, registry)` takes optional arguments: a localizer (default: `PassThroughLocalizer`, which returns the authored fallback text), an AI line synthesizer and a handler registry (default: the built-in handlers). Dispose the engine when you are done with it, because it subscribes the registry's event listeners to the event bus.

In a Godot scene you use the `DialogRunner` node instead of driving the session by hand. See [integration.md](integration.md). `demo/` is a complete, working integration (`demo/DemoMain.cs` and `demo/scripts/DemoGame.cs`).

## Documentation

| Document | Contents |
| --- | --- |
| [architecture.md](architecture.md) | Layers, core model, ports, sequence diagrams, SOLID mapping, threading |
| [data-format.md](data-format.md) | The JSON format of characters, factions and dialogs |
| [extending.md](extending.md) | Custom conditions, effects, node handlers and extensions |
| [integration.md](integration.md) | Wiring DialogKit into a game: quests, standing, events, UI, saves, multiplayer, validation |
| [saving.md](saving.md) | Saving and loading standing, quests, variables, visits and open sessions; nothing is saved automatically |
| [ai.md](ai.md) | Personas, AI lines, live role-play, providers, safety and cost |
| [localization.md](localization.md) | Key scheme, CSV workflow, built-in translations, missing-translation checks |
| [editor.md](editor.md) | The Dialog editor tab |
| [mcp.md](mcp.md) | MCP tools, hosts, configuration, security |
