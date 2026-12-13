#if TOOLS
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Editor;
using DialogKit.Mcp;

namespace DialogKit.GodotTests;

public class TestEditorBridge
{
    public void Run(T t)
    {
        ToolsUseTheLiveEditor(t);
        Settings(t);
    }

    private static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static void ToolsUseTheLiveEditor(T t)
    {
        using var f = new PanelFixture();
        using var host = EditorBridgeHost.Create(f.Panel, f.Workspace, DialogExtensionRegistry.CreateWithBuiltins(), null);

        var status = host.Call("dialog_editor_status", null);
        t.Check(!status.IsError && status.Data?["openGraph"] is null, "status without an open graph");

        var open = host.Call("dialog_editor_open", Args("{\"graph\":\"town\"}"));
        t.Check(!open.IsError, "dialog_editor_open succeeds");
        t.Eq(f.Panel.OpenGraphId, "town", "the panel shows the opened dialog");
        t.Eq(host.Call("dialog_editor_status", null).Data?["openGraph"]?.GetValue<string>(), "town", "status names the open dialog");

        var editor = f.Panel.CurrentEditor!;
        var before = editor.Graph.Nodes.Count;
        var add = host.Call("dialog_add_node", Args("{\"graph\":\"town\",\"type\":\"line\",\"id\":\"extra\"}"));
        t.Check(!add.IsError, "dialog_add_node succeeds: " + add.Text);
        t.Eq(add.Data?["via"]?.GetValue<string>(), "editor", "the edit goes through the editor");
        t.Eq(f.Panel.CurrentEditor!.Graph.Nodes.Count, before + 1, "the panel's document has the node");
        t.Check(f.Panel.CurrentEditor!.Graph.Nodes.Any(n => n.Id == "extra"), "the new node is in the panel's document");
        t.Check(f.Panel.View.GetGraphNode("extra") is not null, "the new node is drawn");

        var undo = host.Call("dialog_editor_undo", null);
        t.Check(undo.Data?["undone"]?.GetValue<bool>() == true, "undo reports success");
        t.Eq(f.Panel.CurrentEditor!.Graph.Nodes.Count, before, "undo restores the document");
        t.Check(f.Panel.View.GetGraphNode("extra") is null, "and the view");

        var focus = host.Call("dialog_editor_focus_node", Args("{\"node\":\"ask\"}"));
        t.Check(!focus.IsError && f.Panel.CurrentEditor!.SelectedNodeId == "ask", "focus selects the node");
        t.Check(host.Call("dialog_editor_open", Args("{\"graph\":\"nope\"}")).IsError, "opening an unknown dialog fails");
    }

    private static void Settings(T t)
    {
        DialogKitPlugin.RegisterSettings();
        t.Check(Godot.ProjectSettings.HasSetting(DialogKitPlugin.McpPortSetting), "bridge port setting registered");
        t.Eq(Godot.ProjectSettings.GetSetting(DialogKitPlugin.McpPortSetting).AsInt32(), 0, "the bridge is off by default");
    }
}
#endif
