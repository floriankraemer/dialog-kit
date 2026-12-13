#if TOOLS
using System;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Mcp;

namespace DialogKit.Editor;

/// <summary>
/// <see cref="IDialogEditorSurface"/> over a <see cref="DialogEditorPanel"/>: lets tools open, edit, save and focus
/// graphs in the live editor. It is not connected to any network bridge by itself.
/// </summary>
public sealed class DialogEditorSurface : IDialogEditorSurface
{
    private readonly DialogEditorPanel _panel;

    public DialogEditorSurface(DialogEditorPanel panel) => _panel = panel ?? throw new ArgumentNullException(nameof(panel));

    /// <inheritdoc />
    public string? OpenGraphId => _panel.OpenGraphId;

    /// <inheritdoc />
    public GraphEditor? GetOpenEditor(string graphId) => _panel.GetOpenEditor(graphId);

    /// <inheritdoc />
    public void Save(string graphId) => _panel.SaveGraph(graphId);

    /// <inheritdoc />
    public void Open(string graphId) => _panel.OpenGraph(graphId);

    /// <inheritdoc />
    public void FocusNode(string nodeId)
    {
        if (!_panel.FocusNode(nodeId)) throw new DialogException($"Node '{nodeId}' does not exist in the open dialog.");
    }

    /// <inheritdoc />
    public void Refresh(string graphId) => _panel.Reload(graphId);

    /// <inheritdoc />
    public bool Undo() => _panel.Undo();

    /// <inheritdoc />
    public bool Redo() => _panel.Redo();

    /// <inheritdoc />
    public JsonObject Status()
    {
        var editor = _panel.CurrentEditor;
        return new JsonObject
        {
            ["openGraph"] = _panel.OpenGraphId,
            ["dirty"] = editor?.IsDirty ?? false,
            ["selectedNode"] = editor?.SelectedNodeId,
            ["nodeCount"] = editor?.Graph.Nodes.Count ?? 0,
            ["canUndo"] = editor?.CanUndo ?? false,
            ["canRedo"] = editor?.CanRedo ?? false,
        };
    }
}
#endif
