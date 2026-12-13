# MCP tools

DialogKit exposes its authoring and play-test functions as MCP tools, so an AI client such as Claude Code can create characters, edit graphs, validate content and run simulated conversations.

The tool catalog is in `addons/dialogkit/Mcp/`. It is the single source of truth. This page and the tests follow it. Every tool name starts with `dialog_`.

## Tools

| Group | Tool | Read-only | Purpose |
| --- | --- | --- | --- |
| Content | `dialog_list_content` | yes | List characters, factions and dialogs |
| | `dialog_get_character`, `dialog_upsert_character` | get: yes | Read or write a character |
| | `dialog_get_faction`, `dialog_upsert_faction` | get: yes | Read or write a faction |
| | `dialog_get_dialog`, `dialog_upsert_dialog` | get: yes | Read or write a whole dialog graph |
| | `dialog_delete_content` | no | Delete an item |
| Graph editing | `dialog_add_node`, `dialog_update_node`, `dialog_remove_node` | no | Edit nodes of a dialog |
| | `dialog_connect` | no | Set a node's successor |
| | `dialog_add_option`, `dialog_update_option`, `dialog_remove_option` | no | Edit options of a choice node |
| | `dialog_auto_layout` | no | Arrange node positions |
| Introspection | `dialog_list_condition_types`, `dialog_list_effect_types`, `dialog_list_node_types` | yes | Handler ids, descriptions and parameter schemas, including extensions |
| | `dialog_validate` | yes | Run the validator and return issues |
| Simulation | `dialog_sim_set_context` | no | Set standing, quest states and variables for a simulation |
| | `dialog_sim_start`, `dialog_sim_choose`, `dialog_sim_advance`, `dialog_sim_state` | no | Play a dialog step by step |
| Localization | `dialog_export_localization` | yes | CSV in Godot translation format |
| | `dialog_missing_translations` | yes | Keys without translation per locale |
| AI | `dialog_build_persona_prompt` | yes | Show the prompt for a character |
| | `dialog_ai_generate_line` | no | Generate a line. With `apply` it writes the line into the dialog |
| Editor | `dialog_editor_status`, `dialog_editor_open`, `dialog_editor_focus_node`, `dialog_editor_undo`, `dialog_editor_redo` | status: yes | Work with an open editor. Need the editor bridge |

Extensions can add tools by implementing `IDialogMcpToolContributor`. Each tool is an `IDialogMcpTool` with `Name`, `Description`, `InputSchema`, `ReadOnly` and `Invoke`. A tool throws `DialogException` for user errors, and the host turns that into an MCP error result.

The tools run against `DialogToolContext`: an `IDialogWorkspace` (content files), an `IHandlerRegistry`, an optional `IDialogEditorSurface` and an optional `IDialogAiProvider`. Tools that need the editor fail with a clear message when `Editor` is null.

## Hosts

| Host | Where | Use |
| --- | --- | --- |
| Stdio server | `mcp-server/DialogKit.Mcp` | The process an AI client starts. Works offline on a content folder, or forwards to the editor |
| Editor bridge | Godot editor plugin | Lets the stdio server drive the open editor. Newline-delimited JSON over loopback TCP. Off by default |
| Runtime bridge | Optional node in a running game | Inspect or play-test inside the game. Off by default |

All three call the same `DialogToolService`.

```mermaid
flowchart LR
    CL["AI client (Claude Code, other MCP clients)"] -->|"stdio, MCP"| SRV["mcp-server/DialogKit.Mcp"]
    SRV -->|"DIALOGKIT_MCP_PORT not set"| WS["Workspace files in DIALOGKIT_CONTENT_DIR"]
    SRV -->|"DIALOGKIT_MCP_PORT set: newline JSON, 127.0.0.1"| BR["Editor bridge in Godot plugin"]
    WS --> TS["DialogToolService"]
    BR --> TS
    TS --> REGS["IHandlerRegistry"]
    TS --> WSI["IDialogWorkspace"]
    TS --> ED["IDialogEditorSurface (editor only)"]
    RB["Runtime bridge node (optional)"] --> TS
```

### Offline mode

Without `DIALOGKIT_MCP_PORT`, the stdio server reads and writes JSON files under `DIALOGKIT_CONTENT_DIR`. The Godot editor does not need to run. Editor tools return an error. If the editor is open on the same folder, it will see file changes after a reload.

### Editor mode

With `DIALOGKIT_MCP_PORT` set, the stdio server forwards each call to the editor bridge on `127.0.0.1:<port>`. The editor applies it through `IDialogEditorSurface`, so changes show up in the graph and can be undone. Turn the bridge on in the plugin settings and use the same port in the client configuration.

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
| `DIALOGKIT_CONTENT_DIR` | Content root for offline mode. Writes never leave this folder |
| `DIALOGKIT_MCP_PORT` | Port of the editor bridge. When set, calls are forwarded to the editor |
| `DIALOGKIT_AI_PROVIDER` | `anthropic`, `ollama` or `mock`. See [ai.md](ai.md) |
| `ANTHROPIC_API_KEY` | Key for `AnthropicProvider`. Set it in your shell, not in `.mcp.json`, if the file is committed |

To work with a live editor, add `"DIALOGKIT_MCP_PORT": "<port>"` to `env`.

## Security

- Bridges listen on `127.0.0.1` only. They are off by default.
- Writes are confined to the content root. `IDialogWorkspace` implementations validate ids (a-z, 0-9, `-`, `_`, `.`), so a tool cannot read or write outside the root through a crafted id.
- API keys come only from environment variables. They are never logged, stored or returned by tools.
- Tools marked read-only do not change content. A client can use that to ask for approval only on writes.
- Loopback is not authentication. Any local process can connect to an enabled bridge. Turn it on only while you work.
- `dialog_ai_generate_line` and any role-play tool can spend money on cloud providers. Use `mock` or `ollama` for experiments.
