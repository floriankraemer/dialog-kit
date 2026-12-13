using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Mcp;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class EditorToolsTests
{
    [Theory]
    [InlineData("dialog_editor_status", "{}")]
    [InlineData("dialog_editor_open", "{\"graph\":\"g1\"}")]
    [InlineData("dialog_editor_focus_node", "{\"node\":\"greet\"}")]
    [InlineData("dialog_editor_undo", "{}")]
    [InlineData("dialog_editor_redo", "{}")]
    public void WithoutEditorEveryToolFails(string tool, string args)
    {
        Assert.Equal("No editor attached", McpKit.Fail(McpKit.Host(), tool, args));
    }

    [Fact]
    public void StatusOpenFocusUndoRedoForwardToTheSurface()
    {
        var editor = new FakeEditorSurface();
        var host = McpKit.Host(editor: editor);
        Assert.Null(McpKit.Ok(host, "dialog_editor_status")["open_graph"]);

        Assert.Equal("g1", (string)McpKit.Ok(host, "dialog_editor_open", "{\"graph\":\"g1\"}")["opened"]!);
        Assert.Equal(new[] { "g1" }, editor.Opened);
        Assert.Equal("g1", (string)McpKit.Ok(host, "dialog_editor_status")["open_graph"]!);

        Assert.Equal("greet", (string)McpKit.Ok(host, "dialog_editor_focus_node", "{\"node\":\"greet\"}")["focused"]!);
        Assert.Equal(new[] { "greet" }, editor.Focused);

        Assert.True((bool)McpKit.Ok(host, "dialog_editor_undo")["undone"]!);
        editor.UndoResult = false;
        Assert.False((bool)McpKit.Ok(host, "dialog_editor_redo")["redone"]!);
    }

    [Fact]
    public void OpenValidatesTheGraphId()
    {
        var host = McpKit.Host(editor: new FakeEditorSurface());
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_editor_open", "{\"graph\":\"ghost\"}"));
        Assert.Contains("valid id", McpKit.Fail(host, "dialog_editor_open", "{\"graph\":\"../x\"}"));
    }
}
