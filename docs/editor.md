# Editor

This page describes the Dialog editor tab of the Godot plugin. The plugin code is guarded by `#if TOOLS`, so it is absent from exported games. Logic sits in the pure class `GraphEditorModel`. The Godot controls only draw it and forward input.

## Main screen

Enabling the plugin adds a "Dialog" tab next to 2D, 3D and Script. The tab has four areas.

- **Content list (left).** Characters, factions and dialogs found in the content folder. Create, duplicate, rename and delete items here. Characters and factions open in the inspector.
- **Graph editor (center).** A `GraphEdit` with one `GraphNode` per dialog node. Drag nodes to move them (positions are stored in `DialogGraph.Layout`). Draw a connection between ports to set `Next`, an option `Target`, a branch route or a jump. An auto-layout command arranges nodes left to right from the entry node.
- **Inspector (right).** Edits the selected node, option, character or faction. Forms for conditions and effects are generated from each handler's `ParamSchema`, so handlers from extensions get the same controls as built-in ones. Reference parameters show pickers filled from content.
- **Bottom panels.** The validator and the preview.

## Node editing

- Add nodes from a menu or by dragging from an open port. Node kinds: line, choice, branch, action, jump, AI line, end, and every registered custom node type.
- A choice node lists its options. Each option has text, condition, visibility (hide or show disabled), disabled reason, effects, events, target and a once-only flag.
- Conditions are edited as a tree of all, any, not and leaf entries.
- Text fields for `LocalizedText` show the key and the fallback. The key can be filled from the key scheme.

## Validator panel

`DialogValidator` runs after each change and lists issues by severity: dangling targets, unreachable nodes, unknown handler types, missing required parameters, empty fallbacks on AI lines, and missing translations for the locales you pick. Clicking an issue selects the node. Errors block nothing in the editor but fail CI checks.

## Preview simulator

The preview plays the open graph with in-memory services. You can set the player's standing, faction standing, quest states and variables, then start the dialog and click through lines and options. Disabled options show their reason. Published events appear in a log. AI lines use the configured provider or the mock. The simulator changes only its own state. It never touches your game's data.

## Undo and redo

Every edit is a command on the editor's undo stack, integrated with Godot's `EditorUndoRedoManager`. Moving nodes, connecting ports, editing parameters and AI edits made through MCP are all undoable.

## Workflow

1. Create a character and, optionally, a faction.
2. Create a dialog bound to the character and add nodes. Start with the entry line and a choice.
3. Add conditions and effects through the inspector.
4. Run the validator and fix issues.
5. Play it in the preview with different standing and quest states.
6. Export the localization CSV and send it out.
7. Commit the JSON files. They are plain text and diff well.

## AI-assisted authoring

With the editor bridge turned on, an AI client can edit the open graph through MCP. Edits show up in the graph at once, as undoable steps, and the client can focus a node or open another dialog. See [mcp.md](mcp.md). The bridge is off by default.
