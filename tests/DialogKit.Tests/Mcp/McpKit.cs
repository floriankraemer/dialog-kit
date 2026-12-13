using System.Collections.Generic;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using DialogKit.Tests.Authoring;
using Xunit;

namespace DialogKit.Tests.Mcp;

/// <summary>Shared fixtures for the MCP tests: a seeded in-memory workspace and call helpers.</summary>
internal static class McpKit
{
    public static readonly DialogJsonSerializer Serializer = new();

    /// <summary>Workspace with character npc (faction town, default dialog g1), faction town and the sample graph g1.</summary>
    public static InMemoryWorkspace Workspace()
    {
        var ws = new InMemoryWorkspace();
        ws.Write(ContentKind.Faction, "town", Serializer.Write(new FactionDef { Id = "town", Name = new LocalizedText("", "Town") }));
        ws.Write(ContentKind.Character, "npc", Serializer.Write(new CharacterDef
        {
            Id = "npc",
            Name = new LocalizedText("", "Npc"),
            FactionId = "town",
            DefaultDialogId = "g1",
            Persona = new Persona { Description = "A gruff guard.", SpeechStyle = "Short sentences." },
        }));
        ws.Write(ContentKind.Graph, "g1", Serializer.Write(AuthoringFixture.Sample()));
        return ws;
    }

    public static DialogToolContext Context(IDialogWorkspace? ws = null, IDialogEditorSurface? editor = null, IDialogAiProvider? ai = null) => new()
    {
        Workspace = ws ?? Workspace(),
        Registry = DialogExtensionRegistry.CreateWithBuiltins(),
        Editor = editor,
        Ai = ai,
    };

    public static DialogToolHost Host(IDialogWorkspace? ws = null, IDialogEditorSurface? editor = null, IDialogAiProvider? ai = null) =>
        new(Context(ws, editor, ai));

    public static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    public static ToolResult Call(DialogToolHost host, string tool, string json = "{}") => host.Call(tool, Args(json));

    /// <summary>Calls a tool and asserts success; returns its data object.</summary>
    public static JsonObject Ok(DialogToolHost host, string tool, string json = "{}")
    {
        var result = Call(host, tool, json);
        Assert.False(result.IsError, result.Text);
        return Assert.IsType<JsonObject>(result.Data);
    }

    /// <summary>Calls a tool and asserts it fails; returns the message.</summary>
    public static string Fail(DialogToolHost host, string tool, string json = "{}")
    {
        var result = Call(host, tool, json);
        Assert.True(result.IsError, "expected an error but got: " + result.Text);
        return result.Text;
    }

    public static DialogGraph ReadGraph(IDialogWorkspace ws, string id) => Serializer.ReadGraph(ws.Read(ContentKind.Graph, id)!);
}

/// <summary>Editor surface over real <see cref="GraphEditor"/>s; records saves instead of writing files.</summary>
internal sealed class FakeEditorSurface : IDialogEditorSurface
{
    public Dictionary<string, GraphEditor> Open_ { get; } = new();
    public List<string> Saved { get; } = new();
    public List<string> Opened { get; } = new();
    public List<string> Focused { get; } = new();
    public bool UndoResult { get; set; } = true;

    public string? OpenGraphId { get; set; }
    public GraphEditor? GetOpenEditor(string graphId) => Open_.GetValueOrDefault(graphId);
    public void Save(string graphId) => Saved.Add(graphId);
    public void Open(string graphId) { Opened.Add(graphId); OpenGraphId = graphId; }
    public void FocusNode(string nodeId) => Focused.Add(nodeId);
    public List<string> Refreshed { get; } = new();
    public void Refresh(string graphId) => Refreshed.Add(graphId);
    public bool Undo() => UndoResult;
    public bool Redo() => UndoResult;
    public JsonObject Status() => new() { ["open_graph"] = OpenGraphId };
}
