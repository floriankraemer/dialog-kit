# Editor

This page describes the Dialog editor of the Godot plugin as it is built. The plugin code is guarded by `#if TOOLS`, so it is absent from exported games. Logic sits in pure classes such as `GraphEditor` (in `Authoring`). The Godot controls in `addons/dialogkit/Editor/` draw it and forward input.

## Main screen

Enabling the plugin adds a "Dialog" dock to the editor's main screen, next to 2D, 3D and Script. The plugin uses `EditorDock` with `DefaultSlot = MainScreen` (`EditorPlugin.AddDock`) and removes it again when the plugin is disabled. The content lives under the project setting `dialogkit/content_root` (default `res://dialog`). Project settings: `dialogkit/content_root`, `dialogkit/mcp_port` (editor bridge, 0 = off) and `dialogkit/extensions` (a list of type names of your `IDialogExtension` classes; the editor, validator, preview and bridge then know your custom conditions, effects, nodes and MCP tools; see [extending.md](extending.md)).

![The Dialog tab with a dialog open.](images/editor-graph.png)

The panel has a toolbar, three columns and a status line.

- **Toolbar.** Save, Undo, Redo, Auto layout, Validate, Add node, and the title of the open dialog.
- **Content browser (left).** A text field with the content folder and a Set button, then three lists: Dialogs, Characters and Factions. New, Rename and Delete work on the selected item of the active list. Picking a new folder stores it in `dialogkit/content_root` and reloads everything.
- **Graph view (center).** A `GraphEdit` with one `GraphNode` per dialog node. Drag nodes to move them (positions are stored in the dialog's layout). Connect ports to set a `Next`, an option target, a branch route or a jump. Auto layout arranges nodes from the entry node.
- **Tabs (right).** Node, Graph, Character (also used for factions), Validate and Preview.

## Tabs

- **Node.** Edits the selected node: its fields, and for choice nodes its options (text, condition, visibility, disabled reason, effects, events, target, once-only). Forms for conditions and effects are generated from each handler's `ParamSchema`, so handlers from extensions get the same controls as built-in ones. Reference parameters get pickers filled from the content. `LocalizedText` fields show the key and the fallback text, and the key can be filled from the key scheme.
  Line, AI line and option nodes have a **voice** field, and choice nodes a **prompt_voice** field. Leave it empty to use the convention path (see [localization.md](localization.md)), or type a path (it may contain `{locale}`). The play button next to it resolves the file for the locale in the Preview tab's locale field and plays it. The line below shows `voice: <path>` or `no voice file for <locale>`.
- **Graph.** The graph's character, its entry node and its dialog-scoped variables as a JSON object.
- **Character.** Opens when you pick a character or faction in the browser, and when you open a dialog (it shows the dialog's character). Edit the fields, then press **Save character** or **Save faction**. These are not part of the dialog's undo history; the button writes the file.
- **Validate.** **Validate all** runs `DialogValidator` over every dialog and lists the issues with a severity icon. It also runs from the toolbar. Unreadable files show up as `parse_error` issues. Click an issue to open its dialog and select the node. The validator sees the unsaved edits of open dialogs.
- **Preview.** Plays the open dialog with in-memory services. The player's context is typed as text, one `key=value` per line:
  - standing: `elder=20` (character id = number)
  - faction standing: `guild=15`
  - quest states: `q1=active` (`not_started`, `active`, `completed`, `failed`)
  - variables: `player.met=true` (`scope.name=JSON`, scope is `global`, `player`, `character` or `dialog`)
  - locale: a single field, default `en`

  **Start**, **Start at selected** (begins at the selected node) and **Restart** run the dialog; lines have a Continue button and choices become buttons, with disabled options showing their reason. Events are listed. The node being played is highlighted in the graph. The preview uses unsaved edits and changes only its own state.

  Each line and choice prompt shows its voice path under the buttons (`voice: <path>` or `no voice file for <locale>`) and in the transcript. The **Voice** checkbox (on by default) plays the file when the preview reaches the line. **Refresh** applies the context fields again and re-evaluates the current step without moving on, so you can edit standing, quests or variables while a conversation is open and see the options change.

  ![The Preview tab after pressing Start.](images/editor-preview.png)

## Editing and saving

Every edit is a command on the open dialog's undo history. Moving nodes, connecting ports, editing parameters and edits made through MCP all land there.

- **Ctrl+S** saves the open dialog. **Ctrl+Z** undoes, **Ctrl+Shift+Z** (or Ctrl+Y) redoes. While a text field has focus, undo and redo are left to the field.
- The editor keeps several dialogs open at once. When you pick another dialog in the browser while the open one has unsaved changes, a dialog asks: **Save** (write, then switch), **Discard** (throw the changes away, then switch) or **Cancel** (stay). Unsaved changes of dialogs you opened earlier stay in memory.
- Unsaved changes are marked with " *" after the dialog id in the title. Errors are shown in the status line instead of being thrown.

## Workflow

1. Create a character and, optionally, a faction. Press the save button of the Character tab.
2. Create a dialog bound to the character and add nodes. Start with the entry line and a choice.
3. Add conditions and effects in the Node tab.
4. Run the validator and fix issues.
5. Play it in the preview with different standing and quest states.
6. Export the localization CSV (`dialog_export_localization`, see [mcp.md](mcp.md)) and send it out.
7. Commit the JSON files. They are plain text and diff well.

## AI-assisted authoring

With the editor bridge turned on, an AI client can edit the open dialog through MCP. Edits show up in the graph at once, as undoable steps, and the client can focus a node or open another dialog. The bridge starts when `DIALOGKIT_MCP_PORT` or the project setting `dialogkit/mcp_port` holds a port, and is off otherwise. See [mcp.md](mcp.md).

## Contributors: screenshots

The pictures in `docs/images/` are real windowed captures, taken by `tools/screenshots/take.ps1` (needs the Godot 4.8 mono GUI executable; pass it with `-Godot <path>` or set `GODOT_GUI`):

```
pwsh tools/screenshots/take.ps1
```

The script builds the project, then runs Godot twice with a timeout and writes `demo-line.png`, `demo-choice.png`, `editor-graph.png` and `editor-preview.png`. The demo run uses `tools/screenshots/demo_shot.tscn` (starts the first character's dialog, saves a shot, picks a choice, saves another, quits). The editor run is driven by the environment variable `DIALOGKIT_EDITOR_SHOT` (PNG path, read by `Editor/EditorScreenshotHook.cs`): the plugin then switches to the Dialog tab, opens the graph named in `DIALOGKIT_EDITOR_SHOT_GRAPH` (default `mara_main`), selects its entry node, saves the shot, starts a preview, saves `<name>-preview.png` and quits the editor. Without the variable the hook does nothing. The editor shots show the language of your editor settings.
