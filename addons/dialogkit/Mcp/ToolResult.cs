using System.Text.Json.Nodes;

namespace DialogKit.Mcp;

/// <summary>Outcome of a tool call: a failure flag, the JSON data of a success and a text for clients that only show text.</summary>
/// <param name="IsError">True when the call failed; <paramref name="Text"/> then holds the message.</param>
/// <param name="Data">JSON result of a successful call.</param>
/// <param name="Text">The data as compact JSON, or the error message.</param>
public sealed record ToolResult(bool IsError, JsonNode? Data, string Text)
{
    /// <summary>A successful result whose text is the data as JSON.</summary>
    public static ToolResult Success(JsonNode? data) => new(false, data, data?.ToJsonString() ?? "null");

    /// <summary>A failed result.</summary>
    public static ToolResult Error(string message) => new(true, null, message);
}
