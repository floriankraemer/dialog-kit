using System.Collections.Generic;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>
/// Storage of authored JSON content, rooted in one folder. Ids are validated by implementations
/// (a-z, 0-9, '-', '_', '.') so no tool can read or write outside the content root.
/// </summary>
public interface IDialogWorkspace
{
    IReadOnlyList<string> List(ContentKind kind);
    /// <summary>Raw JSON of an item, or null when it does not exist.</summary>
    string? Read(ContentKind kind, string id);
    void Write(ContentKind kind, string id, string json);
    bool Delete(ContentKind kind, string id);
    /// <summary>
    /// Reads an auxiliary file (e.g. <c>i18n/dialog.csv</c>) below the content root, or null when missing.
    /// Implementations allow only relative paths made of valid ids and the extensions .csv and .json.
    /// </summary>
    string? ReadFile(string relativePath);
    void WriteFile(string relativePath, string text);
}

/// <summary>Optional live link to an open graph editor so AI edits show up immediately.</summary>
public interface IDialogEditorSurface
{
    string? OpenGraphId { get; }
    /// <summary>
    /// The live editor document of <paramref name="graphId"/> if it is open, else null. Tools apply graph edits
    /// through it so they appear immediately and are undoable in the editor.
    /// </summary>
    GraphEditor? GetOpenEditor(string graphId);
    /// <summary>Writes the open document of <paramref name="graphId"/> to the workspace.</summary>
    void Save(string graphId);
    void Open(string graphId);
    void FocusNode(string nodeId);
    /// <summary>Reloads <paramref name="graphId"/> from the workspace after a tool changed it.</summary>
    void Refresh(string graphId);
    bool Undo();
    bool Redo();
    JsonObject Status();
}

/// <summary>Services available to MCP tools.</summary>
public sealed record DialogToolContext
{
    public required IDialogWorkspace Workspace { get; init; }
    public required IHandlerRegistry Registry { get; init; }
    /// <summary>Null when no graph editor is attached (offline stdio mode, runtime host).</summary>
    public IDialogEditorSurface? Editor { get; init; }
    /// <summary>Null when no AI provider is configured.</summary>
    public IDialogAiProvider? Ai { get; init; }
    /// <summary>Null when the host cannot check project files; then the voice coverage tools report that and simulations carry no voice paths.</summary>
    public IProjectFiles? ProjectFiles { get; init; }
}

/// <summary>One MCP tool. Name is the MCP tool name and the bridge method name (prefix "dialog_").</summary>
public interface IDialogMcpTool
{
    string Name { get; }
    string Description { get; }
    /// <summary>JSON Schema (type object) of the arguments.</summary>
    JsonObject InputSchema { get; }
    bool ReadOnly { get; }
    /// <summary>Runs the tool. Throw <see cref="DialogException"/> for user errors; the host turns it into an MCP error result.</summary>
    JsonNode? Invoke(JsonObject arguments, DialogToolContext context);
}

/// <summary>Implemented by an <see cref="IDialogExtension"/> that also wants to expose MCP tools.</summary>
public interface IDialogMcpToolContributor
{
    IEnumerable<IDialogMcpTool> GetTools();
}

/// <summary>
/// Read-only view of the game project's files, addressed by <c>res://</c> paths (the root is the project root, e.g. the folder
/// with project.godot). Used to check that voice files exist. Implementations must never leave the project root.
/// </summary>
public interface IProjectFiles
{
    /// <summary>True when the file at <paramref name="resPath"/> exists. Malformed paths and paths that escape the root are simply false.</summary>
    bool Exists(string resPath);
}
