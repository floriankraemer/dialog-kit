using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Renders a <see cref="ParamSchema"/> as a JSON Schema object (used for MCP tool input schemas).</summary>
public static class ParamSchemaJson
{
    public static JsonObject ToJsonSchema(ParamSchema schema)
    {
        var properties = new JsonObject();
        foreach (var p in schema.Params) properties[p.Name] = Property(p);

        var json = new JsonObject { ["type"] = "object", ["properties"] = properties };
        var required = schema.Params.Where(p => p.Required).Select(p => (JsonNode?)JsonValue.Create(p.Name)).ToArray();
        if (required.Length > 0) json["required"] = new JsonArray(required);
        return json;
    }

    private static JsonObject Property(ParamSpec p)
    {
        var o = new JsonObject();
        var type = p.Type switch
        {
            ParamType.Number => "number",
            ParamType.Integer => "integer",
            ParamType.Bool => "boolean",
            ParamType.Any => null,
            _ => "string",
        };
        if (type is not null) o["type"] = type;
        if (p.Description.Length > 0) o["description"] = p.Description;
        if (p.Type == ParamType.Enum && p.Choices.Count > 0)
            o["enum"] = new JsonArray(p.Choices.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray());
        if (p.Default is not null) o["default"] = JsonValues.ToNode(p.Default);
        return o;
    }
}
