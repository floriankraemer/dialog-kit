using System.Linq;
using System.Text.Json.Nodes;

namespace DialogKit.Mcp;

/// <summary>Small builders for the JSON Schema fragments of tool input schemas.</summary>
internal static class ToolSchema
{
    /// <summary>An object schema. <paramref name="required"/> must name properties in <paramref name="properties"/>.</summary>
    public static JsonObject Object(string[]? required, params (string Name, JsonObject Schema)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, schema) in properties) props[name] = schema;
        var json = new JsonObject { ["type"] = "object", ["properties"] = props };
        if (required is { Length: > 0 }) json["required"] = new JsonArray(required.Select(r => (JsonNode?)JsonValue.Create(r)).ToArray());
        return json;
    }

    /// <summary>Adds a description to a schema and returns it.</summary>
    public static JsonObject Described(this JsonObject schema, string description)
    {
        schema["description"] = description;
        return schema;
    }

    public static JsonObject String(string description, params string[] allowed)
    {
        var json = new JsonObject { ["type"] = "string", ["description"] = description };
        if (allowed.Length > 0) json["enum"] = new JsonArray(allowed.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray());
        return json;
    }

    public static JsonObject NullableString(string description) =>
        new() { ["type"] = new JsonArray("string", "null"), ["description"] = description };

    public static JsonObject Number(string description) => new() { ["type"] = "number", ["description"] = description };

    public static JsonObject Boolean(string description) => new() { ["type"] = "boolean", ["description"] = description };

    /// <summary>A free-form JSON object.</summary>
    public static JsonObject FreeObject(string description) =>
        new() { ["type"] = "object", ["description"] = description, ["additionalProperties"] = true };

    public static JsonObject Array(string description, JsonObject items) =>
        new() { ["type"] = "array", ["description"] = description, ["items"] = items };

    /// <summary>A string array.</summary>
    public static JsonObject Strings(string description) => Array(description, new JsonObject { ["type"] = "string" });

    /// <summary>A map from ids to numbers.</summary>
    public static JsonObject NumberMap(string description) =>
        new() { ["type"] = "object", ["description"] = description, ["additionalProperties"] = new JsonObject { ["type"] = "number" } };
}
