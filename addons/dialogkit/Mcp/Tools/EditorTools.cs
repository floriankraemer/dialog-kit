using System.Collections.Generic;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>Tools that drive an attached graph editor. They fail with "No editor attached" without one.</summary>
internal static class EditorTools
{
    public const string NoEditor = "No editor attached";

    public static IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("editor_status",
            "Shows what the attached editor has open (current graph, unsaved changes, undo availability).",
            ToolSchema.Object(null), true, (_, ctx) => Editor(ctx).Status());

        yield return DelegateTool.Define("editor_open",
            "Opens a dialog in the editor and shows it.",
            ToolSchema.Object(new[] { "graph" }, ("graph", ToolSchema.String("Id of the dialog."))),
            false, (a, ctx) =>
            {
                var editor = Editor(ctx);
                var id = a.Str("graph");
                ContentAccess.CurrentGraph(ctx, id); // throws when the graph does not exist
                editor.Open(id);
                return new JsonObject { ["opened"] = id };
            });

        yield return DelegateTool.Define("editor_focus_node",
            "Selects a node in the open graph and scrolls the view to it.",
            ToolSchema.Object(new[] { "node" }, ("node", ToolSchema.String("Id of the node."))),
            false, (a, ctx) =>
            {
                var node = a.Str("node");
                Editor(ctx).FocusNode(node);
                return new JsonObject { ["focused"] = node };
            });

        yield return DelegateTool.Define("editor_undo",
            "Undoes the last change in the open graph (the same history the user has).",
            ToolSchema.Object(null), false, (_, ctx) => new JsonObject { ["undone"] = Editor(ctx).Undo() });

        yield return DelegateTool.Define("editor_redo",
            "Redoes the last undone change in the open graph.",
            ToolSchema.Object(null), false, (_, ctx) => new JsonObject { ["redone"] = Editor(ctx).Redo() });
    }

    private static IDialogEditorSurface Editor(DialogToolContext ctx) => ctx.Editor ?? throw new DialogException(NoEditor);
}
