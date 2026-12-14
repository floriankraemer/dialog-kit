using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Mcp;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class DialogToolHostTests
{
    private sealed class StubTool : IDialogMcpTool
    {
        private readonly Func<JsonObject, JsonNode?> _run;
        public StubTool(string name, Func<JsonObject, JsonNode?> run) { Name = name; _run = run; }
        public string Name { get; }
        public string Description => "stub";
        public JsonObject InputSchema => new() { ["type"] = "object", ["properties"] = new JsonObject() };
        public bool ReadOnly => true;
        public JsonNode? Invoke(JsonObject arguments, DialogToolContext context) => _run(arguments);
    }

    private sealed class Contributor : IDialogMcpToolContributor
    {
        public IEnumerable<IDialogMcpTool> GetTools() => new[] { new StubTool("dialog_ext_ping", _ => new JsonObject { ["pong"] = true }) };
    }

    [Fact]
    public void ListToolsUsesMcpShape()
    {
        var tools = McpKit.Host().ListTools();
        Assert.NotEmpty(tools);
        foreach (var t in tools.Cast<JsonObject>())
        {
            Assert.StartsWith("dialog_", (string)t["name"]!);
            Assert.False(string.IsNullOrWhiteSpace((string?)t["description"]));
            Assert.Equal("object", (string?)t["inputSchema"]!["type"]);
            Assert.NotNull(t["inputSchema"]!["properties"]);
            Assert.NotNull(t["annotations"]!["readOnlyHint"]);
        }
    }

    [Fact]
    public void EveryDefaultToolHasConsistentSchema()
    {
        var tools = DialogToolCatalog.CreateDefault();
        Assert.Equal(tools.Count, tools.Select(t => t.Name).Distinct().Count());
        foreach (var tool in tools)
        {
            var props = (JsonObject)tool.InputSchema["properties"]!;
            foreach (var p in props)
                Assert.False(string.IsNullOrWhiteSpace((string?)p.Value!["description"]), $"{tool.Name}.{p.Key} needs a description");
            if (tool.InputSchema["required"] is JsonArray req)
                foreach (var r in req) Assert.True(props.ContainsKey((string)r!), $"{tool.Name} requires unknown '{r}'");
        }
    }

    [Fact]
    public void CatalogContainsTheDocumentedTools()
    {
        var names = DialogToolCatalog.CreateDefault().Select(t => t.Name).ToHashSet();
        var expected = new[]
        {
            "list_content", "get_character", "upsert_character", "get_faction", "upsert_faction", "get_dialog", "upsert_dialog", "delete_content",
            "add_node", "update_node", "remove_node", "rename_node", "connect", "add_option", "update_option", "remove_option", "set_entry", "auto_layout",
            "list_condition_types", "list_effect_types", "list_node_types", "validate", "describe_graph",
            "sim_set_context", "sim_start", "sim_advance", "sim_choose", "sim_refresh", "sim_state",
            "missing_voice", "export_voice_script",
            "export_localization", "missing_translations", "build_persona_prompt", "ai_generate_line",
            "editor_status", "editor_open", "editor_focus_node", "editor_undo", "editor_redo",
        };
        foreach (var n in expected) Assert.Contains("dialog_" + n, names);
        Assert.Equal(expected.Length, names.Count);
    }

    [Fact]
    public void UnknownToolIsAnError()
    {
        var r = McpKit.Call(McpKit.Host(), "dialog_nope");
        Assert.True(r.IsError);
        Assert.Contains("dialog_nope", r.Text);
    }

    [Fact]
    public void NullArgumentsAreTreatedAsEmpty()
    {
        var r = McpKit.Host().Call("dialog_list_content", null);
        Assert.False(r.IsError);
    }

    [Fact]
    public void DialogAndArgumentExceptionsBecomeErrorsWithoutStackTraces()
    {
        var host = new DialogToolHost(McpKit.Context(), new IDialogMcpTool[]
        {
            new StubTool("dialog_x_dialog", _ => throw new DialogException("bad content")),
            new StubTool("dialog_x_arg", _ => throw new ArgumentException("bad arg")),
            new StubTool("dialog_x_boom", _ => throw new InvalidOperationException("boom")),
        });
        foreach (var (tool, text) in new[] { ("dialog_x_dialog", "bad content"), ("dialog_x_arg", "bad arg"), ("dialog_x_boom", "boom") })
        {
            var r = host.Call(tool, new JsonObject());
            Assert.True(r.IsError);
            Assert.Contains(text, r.Text);
            Assert.DoesNotContain(" at ", r.Text);
            Assert.DoesNotContain("Exception:", r.Text);
        }
    }

    [Fact]
    public void ExtraToolsAndContributorsAreListedAndCallable()
    {
        var host = new DialogToolHost(McpKit.Context(),
            new IDialogMcpTool[] { new StubTool("dialog_x_one", _ => new JsonObject { ["v"] = 1 }) },
            new IDialogMcpToolContributor[] { new Contributor() });
        var names = host.ListTools().Select(t => (string)t!["name"]!).ToList();
        Assert.Contains("dialog_x_one", names);
        Assert.Contains("dialog_ext_ping", names);
        Assert.Equal(1, (int)host.Call("dialog_x_one", null).Data!["v"]!);
        Assert.True((bool)host.Call("dialog_ext_ping", null).Data!["pong"]!);
    }

    [Fact]
    public void DuplicateToolNamesAreRejected()
    {
        Assert.Throws<DialogException>(() => new DialogToolHost(McpKit.Context(), new IDialogMcpTool[] { new StubTool("dialog_validate", _ => null) }));
    }

    [Fact]
    public void SuccessTextIsTheDataAsJson()
    {
        var r = McpKit.Call(McpKit.Host(), "dialog_list_content");
        Assert.Equal(r.Data!.ToJsonString(), r.Text);
    }

    [Fact]
    public void MissingRequiredArgumentIsReported()
    {
        var msg = McpKit.Fail(McpKit.Host(), "dialog_get_character");
        Assert.Contains("id", msg);
    }
}
