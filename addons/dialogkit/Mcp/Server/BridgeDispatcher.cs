using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DialogKit.Mcp;

/// <summary>
/// The editor bridge protocol, without any transport. One request line in, one response line out.
/// Request: <c>{"id":1,"method":"dialog_validate","params":{...}}</c>. Method <c>list_tools</c> returns the tool list; every
/// other method is a tool name. Response: <c>{"id":1,"ok":true,"result":...}</c> or <c>{"id":1,"ok":false,"error":"..."}</c>.
/// A tool result is <c>{"isError":bool,"data":...,"text":"..."}</c>; a failing tool is still <c>ok:true</c>.
/// <c>ok:false</c> means the request itself was bad.
/// </summary>
public sealed class BridgeDispatcher
{
    /// <summary>Longest accepted request line, in characters.</summary>
    public const int MaxLineLength = 1024 * 1024;

    public const string ListToolsMethod = "list_tools";

    private readonly DialogToolHost _host;

    public BridgeDispatcher(DialogToolHost host) => _host = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>Handles one request line and returns the response as one line of JSON (no line break).</summary>
    public string HandleLine(string line)
    {
        if (line.Length > MaxLineLength)
            return Failure(null, $"Request line is too long (limit {MaxLineLength} characters).");

        JsonNode? id = null;
        try
        {
            if (JsonNode.Parse(line) is not JsonObject request) return Failure(null, "A request must be a JSON object.");
            id = request["id"]?.DeepClone();
            if (request["method"] is not JsonValue m || !m.TryGetValue<string>(out var method) || method.Length == 0)
                return Failure(id, "A request needs a string 'method'.");
            if (request["params"] is not (null or JsonObject)) return Failure(id, "'params' must be an object.");
            var parameters = request["params"] as JsonObject;

            if (method == ListToolsMethod) return Success(id, _host.ListTools());
            var result = _host.Call(method, parameters);
            return Success(id, new JsonObject
            {
                ["isError"] = result.IsError,
                ["data"] = result.Data?.DeepClone(),
                ["text"] = result.Text,
            });
        }
        catch (JsonException e)
        {
            return Failure(null, "Invalid JSON: " + e.Message);
        }
        catch (Exception e)
        {
            return Failure(id, "Bridge error: " + e.Message);
        }
    }

    private static string Success(JsonNode? id, JsonNode result) =>
        new JsonObject { ["id"] = id, ["ok"] = true, ["result"] = result }.ToJsonString();

    private static string Failure(JsonNode? id, string error) =>
        new JsonObject { ["id"] = id, ["ok"] = false, ["error"] = error }.ToJsonString();
}
