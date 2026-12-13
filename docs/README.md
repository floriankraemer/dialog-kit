# DialogKit

DialogKit is a dialog toolkit for NPC conversations in Godot 4, written in C#. It does not assume a particular game. Quests, inventory, combat and any other game system stay in your game and talk to the toolkit through small interfaces.

## Features

- Branching dialog graphs with line, choice, branch, action, jump, AI line, end and custom nodes.
- Conditions and effects as plug-in handlers. Ten conditions and seven effects are built in.
- Standing: personal standing per character and faction standing per faction, combined by a policy, grouped into tiers (hostile to exalted). Faction relations spill changes over to allies and rivals.
- Quest-aware options through `IQuestService`. The toolkit never stores quest data.
- Outcome events (`dialog.started`, `option.chosen`, content-defined events) on an event bus that your game systems subscribe to.
- Once-only options, hidden or disabled options, dialog/character/player/global variables.
- Localization with stable keys, CSV export in Godot's translation format and a missing-translation check.
- AI support: character personas, AI-generated lines with an authored fallback, and live role-play where the AI can only trigger authored outcomes. Providers: Anthropic API, Ollama, offline mock.
- A Godot editor tab with a graph editor, generated inspector forms, validator panel and preview simulator.
- An MCP server (`dialog_*` tools) so an AI client can author, validate and play-test dialogs.
- Save/load through `Snapshot` and `Restore`, and a host-authoritative model for multiplayer.

## Install

1. Copy `addons/dialogkit` into your project's `addons/` folder.
2. Build the C# solution once so Godot picks up the scripts.
3. Enable the plugin under Project > Project Settings > Plugins.
4. Put dialog content (JSON) in a folder such as `res://dialogs/`. See [data-format.md](data-format.md).

The pure layers (`Core`, `Serialization`, `Localization`, `Ai`, `Mcp`) do not reference Godot, so you can also use them in a server or in tests.

## Quick start

This builds the services with the in-memory defaults, loads content, and plays a conversation. The exact factory names are in the `Core/Memory` and `Serialization` folders.

```csharp
using DialogKit.Core;
using DialogKit.Serialization;

var db = DialogContentLoader.LoadDirectory("dialogs");           // characters, factions, graphs
var services = DialogServicesFactory.CreateInMemory(db);         // standing, variables, quests, bus, ...
var engine = new DialogEngine(services);

services.Events.Subscribe("shop.open", e => Console.WriteLine("open shop for " + e.Context.PlayerId));

var session = engine.CreateSessionForCharacter("player1", "merchant", "en");
DialogStep step = await session.StartAsync();

while (step is not EndStep)
{
    if (step is LineStep line)
    {
        Console.WriteLine($"{line.SpeakerId}: {line.Text}");
        step = await session.AdvanceAsync();
    }
    else if (step is ChoiceStep choice)
    {
        foreach (var o in choice.Options) Console.WriteLine($"[{o.Id}] {o.Text} {(o.Enabled ? "" : "(" + o.DisabledReason + ")")}");
        step = await session.ChooseAsync(choice.Options.First(o => o.Enabled).Id);
    }
}
```

In a Godot scene you use the `DialogRunner` node instead of driving the session by hand. See [integration.md](integration.md).

## Documentation

| Document | Contents |
| --- | --- |
| [architecture.md](architecture.md) | Layers, core model, ports, sequence diagrams, SOLID mapping, threading |
| [data-format.md](data-format.md) | The JSON format of characters, factions and dialogs |
| [extending.md](extending.md) | Custom conditions, effects, node handlers and extensions |
| [integration.md](integration.md) | Wiring DialogKit into a game: quests, standing, events, UI, saves, multiplayer |
| [ai.md](ai.md) | Personas, AI lines, live role-play, providers, safety and cost |
| [localization.md](localization.md) | Key scheme, CSV workflow, missing-translation checks |
| [editor.md](editor.md) | The Dialog editor tab |
| [mcp.md](mcp.md) | MCP tools, hosts, configuration, security |
