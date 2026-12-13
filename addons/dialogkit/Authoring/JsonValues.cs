using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Conversion between <see cref="ParamBag"/> value-set objects and JSON nodes.</summary>
internal static class JsonValues
{
    public static object? FromNode(JsonNode? node) => node switch
    {
        null => null,
        JsonObject o => new ParamBag(o.Select(kv => new KeyValuePair<string, object?>(kv.Key, FromNode(kv.Value)))),
        JsonArray a => a.Select(FromNode).ToList().AsReadOnly(),
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.String => v.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => v.GetValue<double>(),
            _ => null,
        },
        _ => null,
    };

    public static JsonNode? ToNode(object? value) => ParamBag.Normalize(value) switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        double d => JsonValue.Create(d),
        ParamBag bag => new JsonObject(bag.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key, ToNode(kv.Value)))),
        IReadOnlyList<object?> list => new JsonArray(list.Select(ToNode).ToArray()),
        var other => JsonValue.Create(other.ToString()),
    };
}
