using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Mcp;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class McpStdioServerTests
{
    private sealed class FakeBackend : IMcpBackend
    {
        public List<(string Name, JsonObject? Args)> Calls { get; } = new();
        public Func<string, JsonObject?, ToolResult> Handler { get; set; } = (_, _) => new ToolResult(false, new JsonObject { ["ok"] = true }, "{\"ok\":true}");

        public JsonArray ListTools() => new(new JsonObject
        {
            ["name"] = "dialog_fake", ["description"] = "d",
            ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            ["annotations"] = new JsonObject { ["readOnlyHint"] = true },
        });

        public ToolResult CallTool(string name, JsonObject? arguments)
        {
            Calls.Add((name, arguments));
            return Handler(name, arguments);
        }
    }

    private static List<JsonObject> Run(IMcpBackend backend, params string[] lines)
    {
        var output = new StringWriter();
        new McpStdioServer(new StringReader(string.Join("\n", lines) + "\n"), output, backend).Run();
        return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => (JsonObject)JsonNode.Parse(l)!).ToList();
    }

    private static JsonObject One(string request, IMcpBackend? backend = null) => Assert.Single(Run(backend ?? new FakeBackend(), request));

    [Fact]
    public void InitializeEchoesASupportedVersionAndAdvertisesTools()
    {
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2024-11-05\",\"capabilities\":{},\"clientInfo\":{\"name\":\"c\",\"version\":\"1\"}}}");
        Assert.Equal("2.0", (string)r["jsonrpc"]!);
        Assert.Equal(1, (int)r["id"]!);
        var result = (JsonObject)r["result"]!;
        Assert.Equal("2024-11-05", (string)result["protocolVersion"]!);
        Assert.NotNull(result["capabilities"]!["tools"]);
        Assert.Equal("dialogkit", (string)result["serverInfo"]!["name"]!);
        Assert.False(string.IsNullOrEmpty((string)result["serverInfo"]!["version"]!));
    }

    [Fact]
    public void InitializeFallsBackToTheLatestVersionForUnknownClients()
    {
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"1999-01-01\"}}");
        Assert.Equal(McpStdioServer.SupportedVersions[0], (string)r["result"]!["protocolVersion"]!);
        var noParams = One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}");
        Assert.Equal(McpStdioServer.SupportedVersions[0], (string)noParams["result"]!["protocolVersion"]!);
    }

    [Fact]
    public void NotificationsGetNoReply()
    {
        Assert.Empty(Run(new FakeBackend(), "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/whatever\"}"));
    }

    [Fact]
    public void PingReturnsAnEmptyObject()
    {
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":\"p\",\"method\":\"ping\"}");
        Assert.Equal("p", (string)r["id"]!);
        Assert.Empty((JsonObject)r["result"]!);
    }

    [Fact]
    public void ToolsListComesFromTheBackend()
    {
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}");
        Assert.Equal("dialog_fake", (string)r["result"]!["tools"]![0]!["name"]!);
    }

    [Fact]
    public void ToolsCallReturnsTextAndStructuredContent()
    {
        var backend = new FakeBackend();
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"dialog_fake\",\"arguments\":{\"a\":1}}}", backend);
        var result = (JsonObject)r["result"]!;
        Assert.False((bool)result["isError"]!);
        Assert.Equal("text", (string)result["content"]![0]!["type"]!);
        Assert.Equal("{\"ok\":true}", (string)result["content"]![0]!["text"]!);
        Assert.True((bool)result["structuredContent"]!["ok"]!);
        Assert.Equal("dialog_fake", backend.Calls.Single().Name);
        Assert.Equal(1, (int)backend.Calls.Single().Args!["a"]!);
    }

    [Fact]
    public void ToolsCallWrapsNonObjectDataAndOmitsStructuredContentOnErrors()
    {
        var backend = new FakeBackend { Handler = (_, _) => new ToolResult(false, new JsonArray(1, 2), "[1,2]") };
        var wrapped = (JsonObject)One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"x\"}}", backend)["result"]!;
        Assert.Equal(2, ((JsonArray)wrapped["structuredContent"]!["result"]!).Count);

        backend.Handler = (_, _) => new ToolResult(true, null, "went wrong");
        var failed = (JsonObject)One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"x\"}}", backend)["result"]!;
        Assert.True((bool)failed["isError"]!);
        Assert.Equal("went wrong", (string)failed["content"]![0]!["text"]!);
        Assert.Null(failed["structuredContent"]);
    }

    [Fact]
    public void BackendExceptionsBecomeErrorResults()
    {
        var backend = new FakeBackend { Handler = (_, _) => throw new InvalidOperationException("kaput") };
        var result = (JsonObject)One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"x\"}}", backend)["result"]!;
        Assert.True((bool)result["isError"]!);
        Assert.Contains("kaput", (string)result["content"]![0]!["text"]!);
    }

    [Fact]
    public void ToolsCallWithoutNameIsInvalidParams()
    {
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{}}");
        Assert.Equal(-32602, (int)r["error"]!["code"]!);
    }

    [Fact]
    public void UnknownMethodIsMethodNotFound()
    {
        var r = One("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"resources/list\"}");
        Assert.Equal(4, (int)r["id"]!);
        Assert.Equal(-32601, (int)r["error"]!["code"]!);
    }

    [Fact]
    public void ParseErrorHasNullId()
    {
        var r = One("{ nope");
        Assert.Equal(-32700, (int)r["error"]!["code"]!);
        Assert.Null(r["id"]);
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("42")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1}")]
    public void NonRequestsAreInvalidRequests(string line)
    {
        Assert.Equal(-32600, (int)One(line)["error"]!["code"]!);
    }

    [Fact]
    public void BlankLinesAreIgnoredAndEveryReplyIsOneLine()
    {
        var output = new StringWriter();
        new McpStdioServer(new StringReader("\n\n{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n   \n"), output, new FakeBackend()).Run();
        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Single(lines);
    }

    [Fact]
    public void ServesManyRequestsInOrderOverTheRealLocalBackend()
    {
        var backend = new LocalBackend(McpKit.Workspace());
        var replies = Run(backend,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}",
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"dialog_sim_start\",\"arguments\":{\"graph\":\"g1\"}}}",
            "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"dialog_sim_advance\",\"arguments\":{}}}",
            "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"dialog_editor_status\",\"arguments\":{}}}");
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, replies.Select(r => (int)r["id"]!));
        Assert.True(((JsonArray)replies[1]["result"]!["tools"]!).Count > 30);
        Assert.Equal("Hello there", (string)replies[2]["result"]!["structuredContent"]!["step"]!["text"]!);
        Assert.Equal("choice", (string)replies[3]["result"]!["structuredContent"]!["step"]!["kind"]!);
        Assert.True((bool)replies[4]["result"]!["isError"]!);
    }
}

public class McpStdioServerLineCapTests
{
    private sealed class NoBackend : IMcpBackend
    {
        public JsonArray ListTools() => new();
        public ToolResult CallTool(string name, JsonObject? arguments) => ToolResult.Error("n/a");
    }

    [Fact]
    public void OversizeLineGetsInvalidRequestAndTheNextLineIsStillServed()
    {
        var big = new string('x', BridgeDispatcher.MaxLineLength + 10);
        var input = big + "\n{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\"}\n";
        var output = new StringWriter();
        new McpStdioServer(new StringReader(input), output, new NoBackend()).Run();
        var replies = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => (JsonObject)JsonNode.Parse(l)!).ToList();
        Assert.Equal(2, replies.Count);
        Assert.Equal(-32600, (int)replies[0]["error"]!["code"]!);
        Assert.Equal(7, (int)replies[1]["id"]!);
        Assert.NotNull(replies[1]["result"]);
    }
}
