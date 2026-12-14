#if TOOLS
using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.Mcp;

namespace DialogKit.Editor;

/// <summary>Builds the tool host of the editor bridge.</summary>
public static class EditorBridgeHost
{
    /// <summary>
    /// Creates a <see cref="DialogToolHost"/> whose tools work on the live <paramref name="panel"/>: graph edits go through
    /// the open editor (undoable), editor tools open and focus graphs. Pass the workspace and registry the panel was
    /// initialized with so tools and panel see the same content.
    /// </summary>
    /// <param name="ai">Provider for AI tools, or null for none.</param>
    /// <param name="contributors">Extensions that also expose MCP tools, or null for none.</param>
    public static DialogToolHost Create(DialogEditorPanel panel, IDialogWorkspace workspace, IHandlerRegistry registry, IDialogAiProvider? ai,
        IEnumerable<IDialogMcpToolContributor>? contributors = null) =>
        new(new DialogToolContext
        {
            Workspace = workspace,
            Registry = registry,
            Editor = new DialogEditorSurface(panel),
            Ai = ai,
            ProjectFiles = new DialogKit.GodotAdapters.GodotProjectFiles(),
        }, contributors: contributors);
}
#endif
