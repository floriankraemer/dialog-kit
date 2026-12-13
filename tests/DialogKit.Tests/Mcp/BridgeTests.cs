using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using DialogKit.Mcp;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class BridgeDispatcherTests
{
    private static JsonObject Handle(BridgeDispatcher d, string line) => (JsonObject)JsonNode.Parse(d.HandleLine(line))!;

    [Fact]
    public void ToolCallsReturnIsErrorDataAndText()
    {
        var d = new BridgeDispatcher(McpKit.Host());
        var r = Handle(d, "{\"id\":7,\"method\":\"dialog_get_faction\",\"params\":{\"id\":\"town\"}}");
        Assert.Equal(7, (int)r["id"]!);
        Assert.True((bool)r["ok"]!);
        Assert.False((bool)r["result"]!["isError"]!);
        Assert.Equal("town", (string)r["result"]!["data"]!["id"]!);
        Assert.False(string.IsNullOrEmpty((string)r["result"]!["text"]!));
    }

    [Fact]
    public void ToolErrorsAreOkResponsesWithIsErrorSet()
    {
        var r = Handle(new BridgeDispatcher(McpKit.Host()), "{\"id\":1,\"method\":\"dialog_get_faction\",\"params\":{\"id\":\"ghost\"}}");
        Assert.True((bool)r["ok"]!);
        Assert.True((bool)r["result"]!["isError"]!);
        Assert.Contains("ghost", (string)r["result"]!["text"]!);
    }

    [Fact]
    public void ListToolsReturnsTheHostList()
    {
        var host = McpKit.Host();
        var r = Handle(new BridgeDispatcher(host), "{\"id\":\"a\",\"method\":\"list_tools\"}");
        Assert.Equal("a", (string)r["id"]!);
        Assert.Equal(host.ListTools().Count, ((JsonArray)r["result"]!).Count);
    }

    [Fact]
    public void UnknownMethodBecomesAnErrorResultNotAProtocolError()
    {
        var r = Handle(new BridgeDispatcher(McpKit.Host()), "{\"id\":2,\"method\":\"dialog_nope\"}");
        Assert.True((bool)r["ok"]!);
        Assert.True((bool)r["result"]!["isError"]!);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"id\":1}")]
    [InlineData("{\"id\":1,\"method\":5}")]
    [InlineData("{\"id\":1,\"method\":\"x\",\"params\":3}")]
    [InlineData("")]
    public void MalformedRequestsGetProtocolErrors(string line)
    {
        var r = Handle(new BridgeDispatcher(McpKit.Host()), line);
        Assert.False((bool)r["ok"]!);
        Assert.False(string.IsNullOrEmpty((string)r["error"]!));
    }

    [Fact]
    public void MalformedRequestKeepsAReadableId()
    {
        var r = Handle(new BridgeDispatcher(McpKit.Host()), "{\"id\":9}");
        Assert.Equal(9, (int)r["id"]!);
    }

    [Fact]
    public void OversizedLinesAreRejected()
    {
        var line = "{\"id\":1,\"method\":\"list_tools\",\"params\":{\"pad\":\"" + new string('x', BridgeDispatcher.MaxLineLength) + "\"}}";
        var r = Handle(new BridgeDispatcher(McpKit.Host()), line);
        Assert.False((bool)r["ok"]!);
        Assert.Contains("too long", (string)r["error"]!);
    }

    [Fact]
    public void ResponsesAreSingleLines()
    {
        var text = new BridgeDispatcher(McpKit.Host()).HandleLine("{\"id\":1,\"method\":\"dialog_get_dialog\",\"params\":{\"id\":\"g1\"}}");
        Assert.DoesNotContain('\n', text);
    }
}

public class BridgeClientTests
{
    /// <summary>Stream that serves a canned reply and records what was written.</summary>
    private sealed class ScriptedStream : Stream
    {
        private readonly MemoryStream _reply;
        public MemoryStream Sent { get; } = new();
        public ScriptedStream(string reply) => _reply = new MemoryStream(Encoding.UTF8.GetBytes(reply));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _reply.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => Sent.Write(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    [Fact]
    public void SendsOneLineAndParsesTheResponse()
    {
        var stream = new ScriptedStream("{\"id\":1,\"ok\":true,\"result\":{\"isError\":false,\"data\":{\"a\":1},\"text\":\"t\"}}\n");
        var client = new BridgeClient(() => stream);
        var response = client.Send("dialog_validate", new JsonObject { ["graph"] = "g1" });
        Assert.True(response.Ok);
        Assert.Equal(1, (int)response.Result!["data"]!["a"]!);
        var sent = Encoding.UTF8.GetString(stream.Sent.ToArray());
        Assert.EndsWith("\n", sent);
        var request = (JsonObject)JsonNode.Parse(sent)!;
        Assert.Equal("dialog_validate", (string)request["method"]!);
        Assert.Equal("g1", (string)request["params"]!["graph"]!);
        Assert.NotNull(request["id"]);
    }

    [Fact]
    public void ProtocolErrorsAreReturnedNotThrown()
    {
        var client = new BridgeClient(() => new ScriptedStream("{\"id\":1,\"ok\":false,\"error\":\"bad\"}\n"));
        var response = client.Send("x", null);
        Assert.False(response.Ok);
        Assert.Equal("bad", response.Error);
    }

    [Fact]
    public void ConnectionFailureAndEmptyOrBrokenRepliesAreUnavailable()
    {
        Assert.Throws<BridgeUnavailableException>(() => new BridgeClient(() => throw new IOException("refused")).Send("x", null));
        Assert.Throws<BridgeUnavailableException>(() => new BridgeClient(() => new ScriptedStream("")).Send("x", null));
        Assert.Throws<BridgeUnavailableException>(() => new BridgeClient(() => new ScriptedStream("garbage\n")).Send("x", null));
    }

    [Fact]
    public void NothingListeningOnThePortIsUnavailable()
    {
        var client = new BridgeClient(1, TimeSpan.FromSeconds(2));
        Assert.Throws<BridgeUnavailableException>(() => client.Send("list_tools", null));
    }
}

public class BridgeBackendTests
{
    private sealed class FakeClient : IBridgeClient
    {
        public Func<string, JsonObject?, BridgeResponse> Handler { get; set; } = (_, _) => throw new BridgeUnavailableException("down");
        public List<(string Method, JsonObject? Params)> Calls { get; } = new();
        public BridgeResponse Send(string method, JsonObject? parameters)
        {
            Calls.Add((method, parameters));
            return Handler(method, parameters);
        }
    }

    [Fact]
    public void CallsAreForwardedAndResultsMapped()
    {
        var client = new FakeClient
        {
            Handler = (_, _) => new BridgeResponse(true, new JsonObject { ["isError"] = false, ["data"] = new JsonObject { ["x"] = 1 }, ["text"] = "{\"x\":1}" }, null),
        };
        var result = new BridgeBackend(client, 4711).CallTool("dialog_validate", new JsonObject { ["graph"] = "g" });
        Assert.False(result.IsError);
        Assert.Equal(1, (int)result.Data!["x"]!);
        Assert.Equal("{\"x\":1}", result.Text);
        Assert.Equal("dialog_validate", client.Calls.Single().Method);
        Assert.Equal("g", (string)client.Calls.Single().Params!["graph"]!);
    }

    [Fact]
    public void ToolErrorsAndProtocolErrorsMapToErrorResults()
    {
        var failing = new FakeClient { Handler = (_, _) => new BridgeResponse(true, new JsonObject { ["isError"] = true, ["text"] = "no graph" }, null) };
        var r1 = new BridgeBackend(failing, 1).CallTool("t", null);
        Assert.True(r1.IsError);
        Assert.Equal("no graph", r1.Text);
        var protocol = new FakeClient { Handler = (_, _) => new BridgeResponse(false, null, "bad request") };
        var r2 = new BridgeBackend(protocol, 1).CallTool("t", null);
        Assert.True(r2.IsError);
        Assert.Contains("bad request", r2.Text);
    }

    [Fact]
    public void UnreachableBridgeGivesTheDocumentedMessage()
    {
        var result = new BridgeBackend(new FakeClient(), 4711).CallTool("dialog_validate", null);
        Assert.True(result.IsError);
        Assert.Equal("DialogKit editor bridge not reachable on 127.0.0.1:4711 — start Godot with DIALOGKIT_MCP_PORT set", result.Text);
    }

    [Fact]
    public void ListToolsComesFromTheBridgeWithAFallbackToTheBuiltInCatalog()
    {
        var remote = new JsonArray(new JsonObject { ["name"] = "dialog_ext_x", ["description"] = "d", ["inputSchema"] = new JsonObject() });
        var up = new FakeClient { Handler = (m, _) => new BridgeResponse(true, remote.DeepClone(), null) };
        Assert.Equal("dialog_ext_x", (string)new BridgeBackend(up, 1).ListTools()[0]!["name"]!);
        Assert.Equal("list_tools", up.Calls.Single().Method);

        var down = new BridgeBackend(new FakeClient(), 1).ListTools();
        Assert.Contains(down.Cast<JsonObject>(), t => (string)t["name"]! == "dialog_validate");
    }
}
