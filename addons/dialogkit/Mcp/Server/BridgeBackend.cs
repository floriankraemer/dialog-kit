using System;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>Forwards every call to the editor bridge, so the open editor applies it (live and undoable).</summary>
public sealed class BridgeBackend : IMcpBackend
{
    private readonly IBridgeClient _client;
    private readonly int _port;

    /// <param name="client">Transport to the bridge.</param>
    /// <param name="port">Port shown in the "not reachable" message.</param>
    public BridgeBackend(IBridgeClient client, int port)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _port = port;
    }

    /// <summary>
    /// The bridge's tool list, so tools added by editor-side extensions appear. When the bridge is down the built-in list is
    /// returned instead; calls then fail with a message that says how to start the editor.
    /// </summary>
    public JsonArray ListTools()
    {
        try
        {
            var response = _client.Send(BridgeDispatcher.ListToolsMethod, null);
            if (response is { Ok: true, Result: JsonArray tools }) return (JsonArray)tools.DeepClone();
        }
        catch (BridgeUnavailableException)
        {
            // fall back below
        }
        return OfflineList();
    }

    public ToolResult CallTool(string name, JsonObject? arguments)
    {
        BridgeResponse response;
        try
        {
            response = _client.Send(name, arguments);
        }
        catch (BridgeUnavailableException)
        {
            return ToolResult.Error($"DialogKit editor bridge not reachable on {BridgeClient.Host}:{_port} — start Godot with DIALOGKIT_MCP_PORT set");
        }
        if (!response.Ok) return ToolResult.Error("The editor bridge rejected the request: " + response.Error);
        if (response.Result is not JsonObject result) return ToolResult.Error("The editor bridge sent an invalid result.");
        var text = result["text"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        var isError = result["isError"] is JsonValue e && e.TryGetValue<bool>(out var b) && b;
        return new ToolResult(isError, isError ? null : result["data"]?.DeepClone(), text);
    }

    private static JsonArray OfflineList()
    {
        var context = new DialogToolContext { Workspace = new InMemoryWorkspace(), Registry = DialogExtensionRegistry.CreateWithBuiltins() };
        using var host = new DialogToolHost(context);
        return host.ListTools();
    }
}
