# MCP tools

DialogKit exposes its authoring and play-test functions as MCP tools, so an AI client such as Claude Code can create characters, edit graphs, validate content, run simulated conversations and prepare translations.

The tool catalog is in `addons/dialogkit/Mcp/` (`DialogToolCatalog`). It is the single source of truth. This page and the tests follow it. Every tool name starts with `dialog_`. Every tool returns JSON; failures come back as MCP error results with a one-line message and no stack trace.

## Tools

Argument names are exact. Arguments marked with `*` are required. Ids follow the rules of `ContentIds`: 1 to 64 characters of `a-z`, `0-9`, `-`, `_`, `.`, not starting with `.`.

### Content

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_list_content` | yes | `kind` (`character`, `faction`, `dialog`) | `characters`, `factions`, `dialogs` with id, name and a few fields; `problems` lists files that fail to load |
| `dialog_get_character` | yes | `id`* | The stored character JSON |
| `dialog_upsert_character` | no | `character`* (JSON object) | `id`, `created` |
| `dialog_get_faction` | yes | `id`* | The stored faction JSON |
| `dialog_upsert_faction` | no | `faction`* (JSON object) | `id`, `created` |
| `dialog_get_dialog` | yes | `id`* | The stored dialog JSON |
| `dialog_upsert_dialog` | no | `dialog`* (full dialog JSON object) | `id`, `created`, `issue_count`, `issues` |
| `dialog_delete_content` | no | `kind`*, `id`* | `deleted`, `kind`, `id` |

Upserts parse the JSON first and write nothing when it is invalid. A dialog with validation errors (severity `error`) is not written either: the call fails and the message lists the issues. Warnings and infos are written and returned in `issues`. If the dialog is open in the editor with unsaved changes, `dialog_upsert_dialog` and `dialog_delete_content` fail ("save or use graph edit tools"); a clean open editor is refreshed after the write. The file is written in the canonical format of `DialogJsonSerializer`. The JSON format is in [data-format.md](data-format.md). An argument that holds a JSON object may also be passed as a string containing that object.

### Graph editing

All graph edits run through `GraphEditor`. If the graph is open in an attached editor, the operation is applied to that live editor (one undo step) and the editor saves it. Otherwise the dialog file is loaded, edited and written back. A failing edit changes nothing.

Each result has `graph`, `via` (`editor` or `workspace`), `changed` (JSON of the touched nodes that still exist), `issue_count` and `error_count`, plus the extra fields noted below.

| Tool | Arguments | Extra result fields |
| --- | --- | --- |
| `dialog_add_node` | `graph`*, `type`* (`line`, `choice`, `branch`, `action`, `jump`, `ai_line`, `end`, `custom`), `id`, `handler` (for `custom`), `node` (JSON fragment with the fields), `position` (`{x, y}`) | `id` |
| `dialog_update_node` | `graph`*, `node`* (JSON fragment with `id`) | |
| `dialog_remove_node` | `graph`*, `id`* | `removed` |
| `dialog_rename_node` | `graph`*, `id`*, `new_id`* | |
| `dialog_connect` | `graph`*, `from`*, `port`*, `to` (node id or null to disconnect) | |
| `dialog_add_option` | `graph`*, `choice`*, `option` (JSON; id generated when missing) | `option_id` |
| `dialog_update_option` | `graph`*, `choice`*, `option`* (JSON fragment with `id`) | |
| `dialog_remove_option` | `graph`*, `choice`*, `option_id`* | `removed` |
| `dialog_set_entry` | `graph`*, `id`* | |
| `dialog_auto_layout` | `graph`*, `column_width`, `row_height` | |

`update_node` and `update_option` merge the fragment over the current JSON: given keys replace the old values, `null` removes a key, other keys stay. The type of a node cannot change. Ports are `next`, `option:<option id>`, `route:<index>`, `default` and `jump`; `dialog_describe_graph` shows what each node has.

### Introspection

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_list_condition_types` | yes | none | `types`: `type`, `description`, `schema` (JSON Schema of `params`). Includes extensions |
| `dialog_list_effect_types` | yes | none | Same for effects |
| `dialog_list_node_types` | yes | none | `types`: built-in node kinds (`kind: builtin`) and custom node handlers (`kind: custom`, with `usage`) |
| `dialog_validate` | yes | `graph` (omit to check everything) | `issue_count`, `error_count`, `warning_count`, `issues` (`severity`, `code`, `message`, `graph`, `node`, ...) |
| `dialog_describe_graph` | yes | `graph`* | `id`, `character`, `entry`, `nodes` (`id`, `type`, `summary`, `ports`), `connections` (`from`, `port`, `to`), `issue_count` |

Validation, description and simulation see unsaved edits of an open editor.

### Simulation

A host keeps one simulation (`PreviewSimulator`). The context you set stays until you reset it.

| Tool | Arguments | Result |
| --- | --- | --- |
| `dialog_sim_set_context` | `standing` (`{character: number}`), `factions` (`{faction: number}`), `quests` (`{quest: not_started\|active\|completed\|failed}`), `objectives` (`{quest: {objective: bool}}`), `variables` (list of `{scope, name, value}`; scope is `global`, `player`, `character` or `dialog`), `locale`, `voice_pattern`, `voice_fallback_locale`, `reset` | `locale`, `context` (summary keys such as `standing.mara`, `quest.q1`, `var.global.flag`) |
| `dialog_sim_start` | `graph`*, `node` | `step`, `finished` |
| `dialog_sim_advance` | none | `step`, `finished` |
| `dialog_sim_choose` | `option`* | `step`, `finished` |
| `dialog_sim_refresh` | none | `step`, `finished` |
| `dialog_sim_state` | none | `started`, `finished`, `step`, `transcript`, `events`, `context`, `locale` |

A step has `kind`: `line` (`node`, `speaker`, `text`, `ai_generated`, `voice`), `choice` (`node`, `prompt`, `prompt_voice`, `options` with `id`, `text`, `enabled`, `reason`, `voice`) or `end` (`node`, `outcome`). `voice` and `prompt_voice` are the resolved audio files and only appear when a file exists; they need a host with project files (see [Voice](#voice)). `dialog_sim_refresh` re-renders the current step against the current simulated state (after `dialog_sim_set_context` changed a quest or variable) without effects, events, visits or AI calls; AI-generated text stays. `sim_start` loads the latest content on every call. AI lines use the configured provider and fall back to their authored text without one.

### Voice

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_missing_voice` | yes | `locales`* (list), `pattern`, `fallback_locale`, `dialog_id` | `pattern`, `locales`, `total`, `counts` (missing texts per locale), `missing` (list of `key`, `speaker`, `graph`, `node`, `option`, `text`, `locales`) |
| `dialog_export_voice_script` | yes | `locale`*, `dialog_id`, `pattern` | `locale`, `count`, `translated`, `csv` |

Both tools look at every voiced text: line text, `ai_line` fallback, choice prompt and option text. Speakers follow the runtime: the node speaker, else the graph character, else `narrator`; options are spoken by `player`. Files are found like at runtime by `ConventionVoiceResolver`: the pattern (default `res://voice/{locale}/{key}`) gets the tokens `{locale}`, `{key}`, `{speaker}`, `{graph}`, `{node}`, `{option}`; the locale order is the locale, its language part (`de_AT`, then `de`), then the fallback locale; `.ogg`, `.wav` and `.mp3` are tried unless the pattern ends in an extension. A `voice` / `prompt_voice` field on a node or option replaces the pattern for that text. Texts without a key and without a `voice` field are listed as missing everywhere; run `dialog_export_localization` first.

`dialog_export_voice_script` returns CSV text with the columns `key,speaker,graph,node,option,text,voice_path`. The text comes from the localization CSV (`i18n/dialog.csv`) when it exists, else it is the authored text (`translated` tells which). `voice_path` is the existing audio file, or the place where the recording belongs.

File checks go through `IProjectFiles` (`DialogToolContext.ProjectFiles`): `res://` maps to the project root, only plain segments are accepted (no `..`, `.`, empty segments, drive letters or backslashes), the resolved path must stay below the root, and reparse points are not followed. Without it `dialog_missing_voice` fails with a message and simulation steps carry no voice paths. The stdio server sets the root from `DIALOGKIT_PROJECT_DIR`; if that is unset it uses the nearest folder above `DIALOGKIT_CONTENT_DIR` that holds a `project.godot`, else the parent of the content folder. The Godot bridges provide their own `IProjectFiles` (the project's `res://`).

### Localization

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_export_localization` | no | `path` (default `i18n/dialog.csv`), `source_locale` (default `en`), `locales` (list) | `path`, `locales`, `entry_count`, `added`, `obsolete`, `conflicts`, `graphs_updated`, `characters_updated`, `factions_updated` |
| `dialog_missing_translations` | yes | `locales` (default: all CSV columns except the first), `path` | `missing` (keys per locale), `counts` |

Export first gives every text without a key a key (`LocalizationKeyAssigner`) and writes the changed dialogs, characters and factions back (dialogs through the graph edit path). Then it merges all keyed texts into the CSV with `LocalizationExporter.Merge`: existing translations are kept, keys that are no longer used stay in the file and are listed as `obsolete`. The CSV is read and written through the workspace, so it must be a `.csv` path below the content root.

### AI

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_build_persona_prompt` | yes | `character`*, `graph`, `locale` | `prompt` |
| `dialog_ai_generate_line` | no | `character`*, `instruction`*, `graph`, `locale`, `apply_to` (`{graph, node}`) | `text`, `applied` (when `apply_to` is given) |

The prompt uses the persona, the character's faction, and the standing and quest states from the simulation context. `graph` selects the dialog whose quests are mentioned (default: the character's default dialog). With `apply_to` the line is written into the text of a `line` node or the fallback of an `ai_line` node through the graph edit path. `dialog_ai_generate_line` fails with `No AI provider configured (set DIALOGKIT_AI_PROVIDER)` when no provider is set. The target node is checked before the provider is called.

### Editor

These need an attached editor and fail with `No editor attached` otherwise.

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_editor_status` | yes | none | Status object of the editor |
| `dialog_editor_open` | no | `graph`* | `opened` |
| `dialog_editor_focus_node` | no | `node`* | `focused` |
| `dialog_editor_undo` | no | none | `undone` |
| `dialog_editor_redo` | no | none | `redone` |

### Extension tools

An extension adds tools by implementing `IDialogMcpToolContributor`. Each tool is an `IDialogMcpTool` with `Name`, `Description`, `InputSchema`, `ReadOnly` and `Invoke`. Pass them to `DialogToolHost` (`extraTools` or `contributors`). A tool throws `DialogException` for user errors, and the host turns that into an error result. `DialogException`, `ArgumentException`, `InvalidOperationException`, `FormatException` and `JsonException` give their message; any other exception gives a short "failed unexpectedly" message.

## Architecture

The code is pure C# in `addons/dialogkit/Mcp/` (no Godot), so the stdio server, the tests and the editor bridges share it.

| Part | Class | Role |
| --- | --- | --- |
| Workspaces | `FileSystemWorkspace`, `InMemoryWorkspace`, `WorkspaceContent.Load` | Content storage and loading into a `DialogDatabase` |
| Tool host | `DialogToolHost`, `DialogToolCatalog`, `ToolResult` | `ListTools()` in MCP shape, `Call(name, args)` |
| Bridge protocol | `BridgeDispatcher`, `BridgeClient`, `IBridgeClient` | Line protocol between the stdio server and an editor |
| MCP server | `McpStdioServer`, `IMcpBackend`, `LocalBackend`, `BridgeBackend` | JSON-RPC over stdio |

```mermaid
flowchart LR
    CL["AI client (Claude Code, other MCP clients)"] -->|"stdio, MCP"| SRV["mcp-server/DialogKit.Mcp"]
    SRV -->|"DIALOGKIT_MCP_PORT not set: LocalBackend"| WS["FileSystemWorkspace in DIALOGKIT_CONTENT_DIR"]
    SRV -->|"DIALOGKIT_MCP_PORT set: BridgeBackend, newline JSON, 127.0.0.1"| BR["Editor bridge in Godot plugin"]
    WS --> HOST["DialogToolHost"]
    BR --> DISP["BridgeDispatcher"] --> HOST
    HOST --> ED["IDialogEditorSurface (editor only)"]
```

The tools run against `DialogToolContext`: an `IDialogWorkspace`, an `IHandlerRegistry`, an optional `IDialogEditorSurface` and an optional `IDialogAiProvider`.

## Running the server

```
dotnet run --project mcp-server/DialogKit.Mcp
```

The process speaks MCP (line-delimited JSON-RPC 2.0, protocol versions 2025-11-25, 2025-06-18, 2025-03-26 and 2024-11-05) on stdin and stdout. Nothing else is written to stdout; messages for humans go to stderr.

Supported methods: `initialize` (echoes the client's protocol version when supported, else the latest; capability `tools`; server name `dialogkit`), `notifications/initialized` (no reply), `ping`, `tools/list` and `tools/call`. A tool result has `content` (one text item with the JSON or the error message), `structuredContent` (the data, as an object) and `isError`. Unknown methods give error `-32601`, malformed JSON `-32700`.

`mcp-server/smoke.ps1` runs the server against a copy of `demo/content` and plays one dialog. Run it with `pwsh mcp-server/smoke.ps1`. See "Bridges in Godot" below for the bridge smoke test.

### Local mode

Without `DIALOGKIT_MCP_PORT`, the server reads and writes the JSON files under `DIALOGKIT_CONTENT_DIR` (required in this mode; the server exits with a message on stderr when it is missing). Custom conditions, effects, nodes and tools come from the assemblies in `DIALOGKIT_EXTENSIONS`; load errors are written to stderr. The Godot editor does not need to run. Editor tools return an error. If the editor is open on the same folder, it sees file changes after a reload.

### Editor mode

With `DIALOGKIT_MCP_PORT` set, the server forwards each call to the editor bridge on `127.0.0.1:<port>`. The editor applies it through `IDialogEditorSurface`, so changes show up in the graph and can be undone. The tool list comes from the bridge, so tools added by editor-side extensions (project setting `dialogkit/extensions`) appear. `DIALOGKIT_EXTENSIONS` is ignored in this mode: the editor's registry is authoritative. If the editor is not running, `tools/list` still shows the built-in tools and each call returns the error `DialogKit editor bridge not reachable on 127.0.0.1:<port> — start Godot with DIALOGKIT_MCP_PORT set`. The server connects again on every call, so you can start the editor later.

### Bridge protocol

Newline-delimited JSON over TCP on `127.0.0.1`, one request and one response per line, at most 1 MiB per request line. `BridgeDispatcher.HandleLine` implements the host side; `BridgeClient` the client side (one connection per request, 90 second timeout).

```json
{"id": 1, "method": "dialog_validate", "params": {"graph": "mara_main"}}
{"id": 1, "ok": true, "result": {"isError": false, "data": {"issue_count": 0}, "text": "{...}"}}
{"id": 2, "method": "list_tools"}
{"id": 2, "ok": true, "result": [{"name": "dialog_validate", "description": "...", "inputSchema": {}, "annotations": {"readOnlyHint": true}}]}
{"id": 3, "ok": false, "error": "A request needs a string 'method'."}
```

`list_tools` returns the tool list. Every other method is a tool name. A tool that fails still answers `ok: true` with `isError: true` and the message in `text`. `ok: false` means the request itself was bad (not JSON, no method, too long).

## Configuration

A sample `.mcp.json` in the project root:

```json
{
  "mcpServers": {
    "dialogkit": {
      "command": "dotnet",
      "args": ["run", "--project", "mcp-server/DialogKit.Mcp"],
      "env": {
        "DIALOGKIT_CONTENT_DIR": "demo/content",
        "DIALOGKIT_AI_PROVIDER": "mock"
      }
    }
  }
}
```

Environment variables:

| Variable | Meaning |
| --- | --- |
| `DIALOGKIT_CONTENT_DIR` | Content root for local mode. Writes never leave this folder |
| `DIALOGKIT_PROJECT_DIR` | Local mode: the folder `res://` voice paths map to (see [Voice](#voice)). Default: the nearest folder above the content folder with a `project.godot`, else the content folder's parent. Read-only |
| `DIALOGKIT_MCP_PORT` | Port of a bridge. For the stdio server: forward calls to it. For Godot (editor plugin, runtime bridge): listen on it. Unset or 0: off |
| `DIALOGKIT_EXTENSIONS` | Local mode only: paths of extension assemblies (`.dll`) separated by `;` or the platform path separator. Loaded at startup, they add handlers and MCP tools. Loading runs code, so list only trusted files. Ignored in editor mode, where the project setting `dialogkit/extensions` decides. See [extending.md](extending.md) |
| `DIALOGKIT_AI_PROVIDER` | `anthropic`, `ollama` or `mock`. See [ai.md](ai.md) |
| `ANTHROPIC_API_KEY` | Key for `AnthropicProvider`. Set it in your shell, not in `.mcp.json`, if the file is committed |

To work with a live editor, add `"DIALOGKIT_MCP_PORT": "<port>"` to `env`.

## Security

- Bridges listen on `127.0.0.1` only and are off by default. The server never opens a listening socket; `BridgeClient` only connects to `127.0.0.1`.
- Writes are confined to the content root. Content ids must pass `ContentIds` (a-z, 0-9, `-`, `_`, `.`), so a tool cannot reach outside the root through a crafted id. Auxiliary files (the translation CSV) must be relative paths with `/` separators, made of valid id segments (no `..`, no drive letters, no empty segments), ending in `.csv` or `.json`. `FileSystemWorkspace` checks the resolved path again and writes through a temporary file that is moved into place.
- API keys come only from environment variables. They are never logged, stored or returned by tools.
- Voice file checks are read-only and confined to the project root (`FileSystemProjectFiles`); they only answer whether a file exists.
- Tools marked read-only do not change content. A client can use that to ask for approval only on writes. `dialog_export_localization` writes files and is not marked read-only.
- Loopback is not authentication. Any local process can connect to an enabled bridge. Turn it on only while you work.
- `dialog_ai_generate_line` can spend money on cloud providers. Use `mock` or `ollama` for experiments.

## Bridges in Godot

Both bridges use `LineBridgeServer` (`addons/dialogkit/Godot/Mcp/`), the transport of the line protocol. It is a Godot `TcpServer` bound to `127.0.0.1`, polled from `_Process` on the main thread, so tool calls run on the main thread and may touch the editor or the scene tree. A slow call (an AI provider, for example) blocks the frame. The server accepts one client at a time and closes any other connection while a client is attached. A request line over 1 MiB is answered with an error and the connection is closed. `BridgePort.Resolve()` reads the port from `DIALOGKIT_MCP_PORT` (1 to 65535); anything else means off.

### Editor bridge

`DialogKitPlugin` starts the bridge when it finds a port: first `DIALOGKIT_MCP_PORT`, then the project setting `dialogkit/mcp_port` (default 0, off). Start Godot from a shell that has the variable set, or set the project setting, then enable the plugin. The Output panel shows `DialogKit MCP bridge listening on 127.0.0.1:<port>` once. If the port is busy, the editor logs a warning and runs without the bridge.

Tool context: the same `GodotWorkspace` as the panel (the `dialogkit/content_root` folder), the built-in handler registry, `DialogEditorSurface` over the panel and `AiProviderFactory.FromEnvironment()`. So graph edits appear in the open graph and can be undone. Changing the content folder in the browser rebuilds the tool host.

To use it from Claude Code, add `"DIALOGKIT_MCP_PORT": "<port>"` to the `env` of the server in `.mcp.json`, with the same port as the editor.

### Runtime bridge

`DialogMcpRuntimeBridge` (a node, `[GlobalClass]`) lets a client inspect and drive a running game. Add it to a scene and call `Initialize`:

```csharp
bridge.Initialize(engine, workspace, aiProvider, contributors); // workspace, provider and contributors are optional
```

It is active only in debug builds (`OS.IsDebugBuild()`) and only when a port resolves: the exported `Port` property, or when that is 0, `DIALOGKIT_MCP_PORT`. Release builds never listen. Without a workspace the content tools see an empty workspace. Editor tools answer `No editor attached`.

Extra tools (`DialogRuntimeTools`, an `IDialogMcpToolContributor`). Every `DialogRunner` in the scene tree joins the group `dialogkit_runners`.

| Tool | Read-only | Arguments | Result |
| --- | --- | --- | --- |
| `dialog_runtime_sessions` | yes | none | `sessions`: `runner` (node path), `running`, and for a runner with a session `session`, `graph`, `node`, `character`, `finished`, `step` (same shape as simulation steps) and `transcript` |
| `dialog_runtime_choose` | no | `option`*, `runner` (path or index; optional when there is one runner) | The runner's session after the choice. Fails when the dialog is not at a choice or the option is missing or disabled |

### Smoke tests

- `pwsh mcp-server/smoke.ps1`: stdio server in local mode on a copy of `demo/content`.
- `pwsh mcp-server/smoke-bridge.ps1`: headless Godot runs `tests/godot/bridge_host.tscn` (a `LineBridgeServer` over a copy of `demo/content`), and the stdio server forwards to it. Needs the Godot 4.8 console executable (`GODOT_EXE`). It stops only the processes it started and prints `SMOKE OK`.
