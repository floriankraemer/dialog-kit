# DialogKit: project rules (binding)

DialogKit is a game-agnostic NPC dialog toolkit for Godot 4 (C#). It must work for any game.

## Architecture
- Layers depend one way: `Core` <- `Serialization` / `Localization` / `Ai` <- `Authoring` <- `Mcp` <- `Godot` <- `Editor`.
- `addons/dialogkit/{Core,Serialization,Localization,Ai,Authoring,Mcp}` are **pure C#**: no `using Godot`. They are compiled into
  the xUnit project and the stdio MCP server. Enforced by `tests/DialogKit.Tests/Guards/LayerGuardTests.cs`.
- No reference to any specific game anywhere (code, docs, demo). Enforced by the same guard test.
- Contracts live in `Core/Model`, `Core/Ports.cs`, `Core/Extensions.cs`, `Core/Runtime/Contracts.cs`, `Core/Validation.cs`,
  `Mcp/Contracts.cs`. Change them deliberately; every implementation depends on them.
- SOLID: depend on ports, extend through `IDialogExtension` handlers (conditions, effects, nodes, MCP tools),
  keep Godot nodes and editor controls thin (logic in pure classes such as `GraphEditorModel`).
- All player-visible text is `LocalizedText` (key + fallback). No hard-coded UI strings in runtime output.

## Testing (TDD)
- Write a failing test first, then implement.
- Pure code: `dotnet test tests/DialogKit.Tests` (xUnit).
- Godot code: `dotnet build DialogKit.csproj`, then
  `<godot 4.8 console exe> --headless --path . res://tests/godot/run_tests.tscn` and look for `N checks, 0 failures`.
  Godot test classes live in `tests/godot/` (namespace `DialogKit.GodotTests`, method `void Run(T t)`).
  After adding new `[GlobalClass]`/scene files run `--headless --editor --quit` once to refresh the class cache.

## MCP
- Tool catalog in `addons/dialogkit/Mcp/` is the single source of truth. Keep tools, `docs/mcp.md` and tests in sync.
- Bridges listen on 127.0.0.1 only, are off by default, and never write outside the content root.
- API keys come only from environment variables and are never logged, stored or returned by tools.
