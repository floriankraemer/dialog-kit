using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using DialogKit.Tests.Authoring;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class GraphEditToolsTests
{
    private static (DialogToolHost host, InMemoryWorkspace ws) Setup()
    {
        var ws = McpKit.Workspace();
        return (McpKit.Host(ws), ws);
    }

    [Fact]
    public void AddNodeGeneratesIdAndPersists()
    {
        var (host, ws) = Setup();
        var data = McpKit.Ok(host, "dialog_add_node", "{\"graph\":\"g1\",\"type\":\"line\"}");
        Assert.Equal("line_1", (string)data["id"]!);
        Assert.Equal("workspace", (string)data["via"]!);
        Assert.Equal("line_1", (string)data["changed"]![0]!["id"]!);
        Assert.True((int)data["issue_count"]! >= 0);
        Assert.NotNull(McpKit.ReadGraph(ws, "g1").FindNode("line_1"));
    }

    [Fact]
    public void AddNodeFillsFieldsFromFragmentAndPosition()
    {
        var (host, ws) = Setup();
        McpKit.Ok(host, "dialog_add_node",
            "{\"graph\":\"g1\",\"type\":\"line\",\"id\":\"extra\",\"node\":{\"text\":\"Welcome\",\"speaker\":\"player\",\"next\":\"bye\"},\"position\":{\"x\":10,\"y\":20}}");
        var g = McpKit.ReadGraph(ws, "g1");
        var line = Assert.IsType<LineNode>(g.FindNode("extra"));
        Assert.Equal("Welcome", line.Text.Fallback);
        Assert.Equal("player", line.Speaker);
        Assert.Equal("bye", line.Next);
        Assert.Equal(new NodePosition(10, 20), g.Layout["extra"]);
    }

    [Fact]
    public void AddNodeCustomNeedsTypeAndUnknownKindFails()
    {
        var (host, _) = Setup();
        Assert.Contains("custom", McpKit.Fail(host, "dialog_add_node", "{\"graph\":\"g1\",\"type\":\"custom\"}"));
        Assert.Contains("Unknown node kind", McpKit.Fail(host, "dialog_add_node", "{\"graph\":\"g1\",\"type\":\"wizard\"}"));
        Assert.Contains("already exists", McpKit.Fail(host, "dialog_add_node", "{\"graph\":\"g1\",\"type\":\"line\",\"id\":\"greet\"}"));
    }

    [Fact]
    public void UnknownGraphFails()
    {
        var (host, _) = Setup();
        Assert.Contains("nope", McpKit.Fail(host, "dialog_add_node", "{\"graph\":\"nope\",\"type\":\"line\"}"));
    }

    [Fact]
    public void FailedEditLeavesFileUntouched()
    {
        var (host, ws) = Setup();
        var before = ws.Read(ContentKind.Graph, "g1");
        McpKit.Fail(host, "dialog_connect", "{\"graph\":\"g1\",\"from\":\"greet\",\"port\":\"next\",\"to\":\"ghost\"}");
        Assert.Equal(before, ws.Read(ContentKind.Graph, "g1"));
    }

    [Fact]
    public void UpdateNodeMergesFragmentOverExistingNode()
    {
        var (host, ws) = Setup();
        McpKit.Ok(host, "dialog_update_node", "{\"graph\":\"g1\",\"node\":{\"id\":\"greet\",\"text\":\"Howdy\"}}");
        var line = Assert.IsType<LineNode>(McpKit.ReadGraph(ws, "g1").FindNode("greet"));
        Assert.Equal("Howdy", line.Text.Fallback);
        Assert.Equal("ask", line.Next);
    }

    [Fact]
    public void UpdateNodeErrors()
    {
        var (host, _) = Setup();
        Assert.Contains("id", McpKit.Fail(host, "dialog_update_node", "{\"graph\":\"g1\",\"node\":{\"text\":\"x\"}}"));
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_update_node", "{\"graph\":\"g1\",\"node\":{\"id\":\"ghost\",\"text\":\"x\"}}"));
        Assert.Contains("type", McpKit.Fail(host, "dialog_update_node", "{\"graph\":\"g1\",\"node\":{\"id\":\"greet\",\"type\":\"end\"}}"));
    }

    [Fact]
    public void RemoveNodeClearsReferences()
    {
        var (host, ws) = Setup();
        var data = McpKit.Ok(host, "dialog_remove_node", "{\"graph\":\"g1\",\"id\":\"ask\"}");
        Assert.Equal("ask", (string)data["removed"]!);
        var g = McpKit.ReadGraph(ws, "g1");
        Assert.Null(g.FindNode("ask"));
        Assert.Null(Assert.IsType<LineNode>(g.FindNode("greet")).Next);
        Assert.Contains("entry", McpKit.Fail(host, "dialog_remove_node", "{\"graph\":\"g1\",\"id\":\"greet\"}"));
    }

    [Fact]
    public void RenameNodeUpdatesReferences()
    {
        var (host, ws) = Setup();
        McpKit.Ok(host, "dialog_rename_node", "{\"graph\":\"g1\",\"id\":\"ask\",\"new_id\":\"question\"}");
        var g = McpKit.ReadGraph(ws, "g1");
        Assert.NotNull(g.FindNode("question"));
        Assert.Equal("question", Assert.IsType<LineNode>(g.FindNode("greet")).Next);
    }

    [Fact]
    public void ConnectAndDisconnect()
    {
        var (host, ws) = Setup();
        McpKit.Ok(host, "dialog_connect", "{\"graph\":\"g1\",\"from\":\"greet\",\"port\":\"next\",\"to\":\"bye\"}");
        Assert.Equal("bye", Assert.IsType<LineNode>(McpKit.ReadGraph(ws, "g1").FindNode("greet")).Next);
        McpKit.Ok(host, "dialog_connect", "{\"graph\":\"g1\",\"from\":\"greet\",\"port\":\"next\",\"to\":null}");
        Assert.Null(Assert.IsType<LineNode>(McpKit.ReadGraph(ws, "g1").FindNode("greet")).Next);
        McpKit.Ok(host, "dialog_connect", "{\"graph\":\"g1\",\"from\":\"ask\",\"port\":\"option:yes\",\"to\":\"bye\"}");
        Assert.Equal("bye", Assert.IsType<ChoiceNode>(McpKit.ReadGraph(ws, "g1").FindNode("ask")).Options[0].Target);
        Assert.Contains("port", McpKit.Fail(host, "dialog_connect", "{\"graph\":\"g1\",\"from\":\"greet\",\"port\":\"bogus\",\"to\":\"bye\"}"));
    }

    [Fact]
    public void OptionLifecycle()
    {
        var (host, ws) = Setup();
        var added = McpKit.Ok(host, "dialog_add_option", "{\"graph\":\"g1\",\"choice\":\"ask\",\"option\":{\"id\":\"maybe\",\"text\":\"Maybe\",\"to\":\"bye\"}}");
        Assert.Equal("maybe", (string)added["option_id"]!);
        var generated = McpKit.Ok(host, "dialog_add_option", "{\"graph\":\"g1\",\"choice\":\"ask\"}");
        Assert.StartsWith("opt_", (string)generated["option_id"]!);

        McpKit.Ok(host, "dialog_update_option", "{\"graph\":\"g1\",\"choice\":\"ask\",\"option\":{\"id\":\"maybe\",\"text\":\"Perhaps\"}}");
        var choice = Assert.IsType<ChoiceNode>(McpKit.ReadGraph(ws, "g1").FindNode("ask"));
        var maybe = choice.Options.Single(o => o.Id == "maybe");
        Assert.Equal("Perhaps", maybe.Text.Fallback);
        Assert.Equal("bye", maybe.Target);

        var removed = McpKit.Ok(host, "dialog_remove_option", "{\"graph\":\"g1\",\"choice\":\"ask\",\"option_id\":\"maybe\"}");
        Assert.Equal("maybe", (string)removed["removed"]!);
        Assert.DoesNotContain(((ChoiceNode)McpKit.ReadGraph(ws, "g1").FindNode("ask")!).Options, o => o.Id == "maybe");
    }

    [Fact]
    public void OptionErrors()
    {
        var (host, _) = Setup();
        Assert.Contains("choice", McpKit.Fail(host, "dialog_add_option", "{\"graph\":\"g1\",\"choice\":\"greet\"}"));
        Assert.Contains("already exists", McpKit.Fail(host, "dialog_add_option", "{\"graph\":\"g1\",\"choice\":\"ask\",\"option\":{\"id\":\"yes\"}}"));
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_update_option", "{\"graph\":\"g1\",\"choice\":\"ask\",\"option\":{\"id\":\"ghost\"}}"));
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_remove_option", "{\"graph\":\"g1\",\"choice\":\"ask\",\"option_id\":\"ghost\"}"));
    }

    [Fact]
    public void SetEntryAndAutoLayout()
    {
        var (host, ws) = Setup();
        McpKit.Ok(host, "dialog_set_entry", "{\"graph\":\"g1\",\"id\":\"ask\"}");
        Assert.Equal("ask", McpKit.ReadGraph(ws, "g1").EntryNodeId);
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_set_entry", "{\"graph\":\"g1\",\"id\":\"ghost\"}"));
        McpKit.Ok(host, "dialog_auto_layout", "{\"graph\":\"g1\"}");
        Assert.Equal(5, McpKit.ReadGraph(ws, "g1").Layout.Count);
        Assert.Contains("positive", McpKit.Fail(host, "dialog_auto_layout", "{\"graph\":\"g1\",\"column_width\":-1}"));
    }

    // ---- editor routing

    private static (DialogToolHost host, FakeEditorSurface editor, GraphEditor live, InMemoryWorkspace ws) WithEditor()
    {
        var ws = McpKit.Workspace();
        var editor = new FakeEditorSurface();
        var live = new GraphEditor(McpKit.ReadGraph(ws, "g1"));
        editor.Open_["g1"] = live;
        return (McpKit.Host(ws, editor), editor, live, ws);
    }

    [Fact]
    public void OpenGraphIsEditedLiveAndSavedThroughTheEditor()
    {
        var (host, editor, live, ws) = WithEditor();
        var before = ws.Read(ContentKind.Graph, "g1");
        var data = McpKit.Ok(host, "dialog_add_node", "{\"graph\":\"g1\",\"type\":\"end\",\"id\":\"fin\"}");
        Assert.Equal("editor", (string)data["via"]!);
        Assert.NotNull(live.Graph.FindNode("fin"));
        Assert.True(live.CanUndo);
        Assert.Equal(new[] { "g1" }, editor.Saved);
        Assert.Equal(before, ws.Read(ContentKind.Graph, "g1")); // the tool did not write; Save is the editor's job
    }

    [Fact]
    public void OpenGraphEditIsUndoableAsOneStep()
    {
        var (host, _, live, _) = WithEditor();
        McpKit.Ok(host, "dialog_update_node", "{\"graph\":\"g1\",\"node\":{\"id\":\"greet\",\"text\":\"Changed\"}}");
        live.Undo();
        Assert.Equal("Hello there", Assert.IsType<LineNode>(live.Graph.FindNode("greet")).Text.Fallback);
    }

    [Fact]
    public void EditorPathFailureDoesNotSave()
    {
        var (host, editor, live, _) = WithEditor();
        McpKit.Fail(host, "dialog_remove_node", "{\"graph\":\"g1\",\"id\":\"ghost\"}");
        Assert.Empty(editor.Saved);
        Assert.False(live.CanUndo);
    }

    [Fact]
    public void GraphsNotOpenFallBackToTheWorkspace()
    {
        var (host, editor, _, ws) = WithEditor();
        ws.Write(ContentKind.Graph, "other", McpKit.Serializer.Write(AuthoringFixture.Sample() with { Id = "other" }));
        var data = McpKit.Ok(host, "dialog_add_node", "{\"graph\":\"other\",\"type\":\"end\",\"id\":\"fin\"}");
        Assert.Equal("workspace", (string)data["via"]!);
        Assert.Empty(editor.Saved);
        Assert.NotNull(McpKit.ReadGraph(ws, "other").FindNode("fin"));
    }
}
