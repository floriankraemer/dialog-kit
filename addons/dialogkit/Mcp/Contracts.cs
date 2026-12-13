using System.Collections.Generic;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Mcp;

public enum ContentKind { Character, Faction, Dialog }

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
}

/// <summary>Optional live link to an open graph editor so AI edits show up immediately.</summary>
public interface IDialogEditorSurface
{
    string? OpenGraphId { get; }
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
