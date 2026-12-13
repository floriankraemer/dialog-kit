using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class IntrospectionToolsTests
{
    [Fact]
    public void ConditionAndEffectTypesComeFromTheRegistryWithSchemas()
    {
        var host = McpKit.Host();
        var conditions = (JsonArray)McpKit.Ok(host, "dialog_list_condition_types")["types"]!;
        var quest = conditions.Cast<JsonObject>().Single(t => (string)t["type"]! == "quest_state");
        Assert.False(string.IsNullOrEmpty((string)quest["description"]!));
        Assert.Equal("object", (string)quest["schema"]!["type"]!);
        Assert.NotNull(quest["schema"]!["properties"]!["quest"]);

        var effects = (JsonArray)McpKit.Ok(host, "dialog_list_effect_types")["types"]!;
        Assert.Contains(effects.Cast<JsonObject>(), t => (string)t["type"]! == "change_standing");
    }

    [Fact]
    public void NodeTypesListBuiltinKindsWithSchemas()
    {
        var types = ((JsonArray)McpKit.Ok(McpKit.Host(), "dialog_list_node_types")["types"]!).Cast<JsonObject>().ToList();
        foreach (var kind in NodeKinds.All.Where(k => k != NodeKinds.Custom))
        {
            var t = types.Single(x => (string)x["type"]! == kind);
            Assert.Equal("builtin", (string)t["kind"]!);
            Assert.False(string.IsNullOrEmpty((string)t["description"]!));
            Assert.Equal("object", (string)t["schema"]!["type"]!);
        }
        Assert.NotNull(types.Single(x => (string)x["type"]! == "line")["schema"]!["properties"]!["text"]);
    }

    private sealed class EchoNode : INodeHandler
    {
        public string Type => "echo";
        public string Description => "Echoes.";
        public ParamSchema Schema => ParamSchema.Of(new ParamSpec("message", ParamType.String, "What to echo."));
        public string? Execute(CustomNode node, DialogContext context) => node.Next;
    }

    [Fact]
    public void NodeTypesIncludeRegisteredCustomHandlers()
    {
        var registry = new DialogExtensionRegistry();
        registry.AddNode(new EchoNode());
        var ctx = new DialogToolContext { Workspace = McpKit.Workspace(), Registry = registry };
        var data = new DialogToolHost(ctx).Call("dialog_list_node_types", null).Data!;
        var echo = ((JsonArray)data["types"]!).Cast<JsonObject>().Single(t => (string)t["type"]! == "echo");
        Assert.Equal("custom", (string)echo["kind"]!);
        Assert.NotNull(echo["schema"]!["properties"]!["message"]);
    }

    [Fact]
    public void ValidateSingleGraphAndAll()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "bad", McpKit.Serializer.Write(new DialogGraph
        {
            Id = "bad", EntryNodeId = "a",
            Nodes = new DialogNode[] { new LineNode { Id = "a", Text = new LocalizedText("", "Hi"), Next = "ghost" } },
        }));
        var host = McpKit.Host(ws);
        var one = McpKit.Ok(host, "dialog_validate", "{\"graph\":\"bad\"}");
        Assert.True((int)one["error_count"]! >= 1);
        var issue = ((JsonArray)one["issues"]!).Cast<JsonObject>().First(i => (string)i["severity"]! == "error");
        Assert.False(string.IsNullOrEmpty((string)issue["code"]!));
        Assert.Equal("bad", (string)issue["graph"]!);

        var all = McpKit.Ok(host, "dialog_validate");
        Assert.True((int)all["issue_count"]! >= (int)one["issue_count"]!);
        Assert.Equal(((JsonArray)all["issues"]!).Count, (int)all["issue_count"]!);
    }

    [Fact]
    public void ValidateReportsParseErrorsAndUnknownGraph()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Character, "junk", "{");
        var host = McpKit.Host(ws);
        Assert.Contains(((JsonArray)McpKit.Ok(host, "dialog_validate")["issues"]!).Cast<JsonObject>(), i => (string)i["code"]! == "parse_error");
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_validate", "{\"graph\":\"ghost\"}"));
    }

    [Fact]
    public void DescribeGraphGivesNodesPortsAndConnections()
    {
        var data = McpKit.Ok(McpKit.Host(), "dialog_describe_graph", "{\"graph\":\"g1\"}");
        Assert.Equal("g1", (string)data["id"]!);
        Assert.Equal("greet", (string)data["entry"]!);
        Assert.Equal("npc", (string)data["character"]!);
        var nodes = ((JsonArray)data["nodes"]!).Cast<JsonObject>().ToList();
        Assert.Equal(5, nodes.Count);
        var ask = nodes.Single(n => (string)n["id"]! == "ask");
        Assert.Equal("choice", (string)ask["type"]!);
        Assert.Contains("option(s)", (string)ask["summary"]!);
        var ports = ((JsonArray)ask["ports"]!).Cast<JsonObject>().ToList();
        Assert.Contains(ports, p => (string)p["port"]! == "option:yes" && (string)p["target"]! == "deal");
        var connections = ((JsonArray)data["connections"]!).Cast<JsonObject>().ToList();
        Assert.Contains(connections, c => (string)c["from"]! == "greet" && (string)c["port"]! == "next" && (string)c["to"]! == "ask");
        Assert.Contains("ghost", McpKit.Fail(McpKit.Host(), "dialog_describe_graph", "{\"graph\":\"ghost\"}"));
    }

    [Fact]
    public void DescribeGraphUsesTheOpenEditorState()
    {
        var ws = McpKit.Workspace();
        var editor = new FakeEditorSurface();
        var live = new DialogKit.Authoring.GraphEditor(McpKit.ReadGraph(ws, "g1"));
        live.AddNode("end", "extra");
        editor.Open_["g1"] = live;
        var data = McpKit.Ok(McpKit.Host(ws, editor), "dialog_describe_graph", "{\"graph\":\"g1\"}");
        Assert.Contains(((JsonArray)data["nodes"]!).Cast<JsonObject>(), n => (string)n["id"]! == "extra");
    }
}
