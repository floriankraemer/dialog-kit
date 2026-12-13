using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DialogKit.Mcp;

/// <summary>
/// MCP server over line-delimited JSON-RPC 2.0 (the stdio transport). Reads one message per line from the input and writes
/// one line per reply to the output. It supports initialize, ping, tools/list and tools/call; the tools come from an
/// <see cref="IMcpBackend"/>. Nothing but protocol messages is written to the output.
/// </summary>
public sealed class McpStdioServer
{
    /// <summary>Protocol versions this server accepts, newest first.</summary>
    public static readonly IReadOnlyList<string> SupportedVersions = new[] { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };

    public const string ServerName = "dialogkit";
    public const string ServerVersion = "0.1.0";

    private const int ParseError = -32700;
    private const int InvalidRequest = -32600;
    private const int MethodNotFound = -32601;
    private const int InvalidParams = -32602;
    private const int InternalError = -32603;

    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly IMcpBackend _backend;

    public McpStdioServer(TextReader input, TextWriter output, IMcpBackend backend)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    /// <summary>Serves requests until the input ends.</summary>
    public void Run()
    {
        while (ReadBoundedLine(out var tooLong) is { } line)
        {
            var reply = tooLong
                ? Error(null, InvalidRequest, $"Invalid request: the line is longer than {BridgeDispatcher.MaxLineLength} characters.")
                : string.IsNullOrWhiteSpace(line) ? null : Handle(line);
            if (reply is null) continue;
            _output.Write(reply.ToJsonString());
            _output.Write('\n');
            _output.Flush();
        }
    }

    /// <summary>
    /// Reads up to the next newline but keeps at most <see cref="BridgeDispatcher.MaxLineLength"/> characters;
    /// the rest of an oversize line is skipped. Returns null at the end of input.
    /// </summary>
    private string? ReadBoundedLine(out bool tooLong)
    {
        tooLong = false;
        var sb = new System.Text.StringBuilder();
        var sawAny = false;
        int c;
        while ((c = _input.Read()) >= 0)
        {
            sawAny = true;
            if (c == '\n') break;
            if (tooLong) continue;
            if (sb.Length >= BridgeDispatcher.MaxLineLength)
            {
                tooLong = true;
                sb.Clear();
                continue;
            }
            sb.Append((char)c);
        }
        if (!sawAny) return null;
        if (!tooLong && sb.Length > 0 && sb[^1] == '\r') sb.Length--;
        return sb.ToString();
    }

    private JsonObject? Handle(string line)
    {
        JsonNode? parsed;
        try { parsed = JsonNode.Parse(line); }
        catch (JsonException) { return Error(null, ParseError, "Parse error: the message is not valid JSON."); }

        if (parsed is not JsonObject message) return Error(null, InvalidRequest, "Invalid request: expected a JSON object.");
        var id = message["id"]?.DeepClone();
        var isNotification = !message.ContainsKey("id");
        if (message["method"] is not JsonValue m || !m.TryGetValue<string>(out var method))
            return isNotification ? null : Error(id, InvalidRequest, "Invalid request: 'method' is missing.");
        if (isNotification) return null; // notifications such as notifications/initialized need no reply

        try
        {
            return method switch
            {
                "initialize" => Result(id, Initialize(message["params"] as JsonObject)),
                "ping" => Result(id, new JsonObject()),
                "tools/list" => Result(id, new JsonObject { ["tools"] = _backend.ListTools() }),
                "tools/call" => CallTool(id, message["params"] as JsonObject),
                _ => Error(id, MethodNotFound, $"Method not found: {method}"),
            };
        }
        catch (Exception e)
        {
            return Error(id, InternalError, "Internal error: " + e.Message);
        }
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var requested = parameters?["protocolVersion"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && SupportedVersions.Contains(requested) ? requested : SupportedVersions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = ServerVersion },
        };
    }

    private JsonObject CallTool(JsonNode? id, JsonObject? parameters)
    {
        if (parameters?["name"] is not JsonValue n || !n.TryGetValue<string>(out var name) || name.Length == 0)
            return Error(id, InvalidParams, "Invalid params: 'name' is required.");
        if (parameters["arguments"] is not (null or JsonObject))
            return Error(id, InvalidParams, "Invalid params: 'arguments' must be an object.");

        ToolResult result;
        try { result = _backend.CallTool(name, parameters["arguments"] as JsonObject); }
        catch (Exception e) { result = ToolResult.Error($"{name} failed: {e.Message}"); }

        var content = new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = result.Text }),
            ["isError"] = result.IsError,
        };
        if (!result.IsError && result.Data is { } data)
            content["structuredContent"] = data is JsonObject ? data.DeepClone() : new JsonObject { ["result"] = data.DeepClone() };
        return Result(id, content);
    }

    private static JsonObject Result(JsonNode? id, JsonNode result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    private static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };
}
