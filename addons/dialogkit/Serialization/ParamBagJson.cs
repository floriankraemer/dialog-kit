using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Conversion between <see cref="ParamBag"/> values and JSON.</summary>
internal static class ParamBagJson
{
    public static JsonObject ToJson(ParamBag bag)
    {
        var o = new JsonObject();
        foreach (var kv in bag) o[kv.Key] = ValueToJson(kv.Value);
        return o;
    }

    private static JsonNode? ValueToJson(object? v) => v switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        double d => JsonValue.Create(d),
        ParamBag pb => ToJson(pb),
        IReadOnlyList<object?> list => ListToJson(list),
        _ => JsonValue.Create(v.ToString()),
    };

    private static JsonArray ListToJson(IReadOnlyList<object?> list)
    {
        var a = new JsonArray();
        foreach (var item in list) a.Add(ValueToJson(item));
        return a;
    }

    public static ParamBag FromJson(JsonNode? node, string path)
    {
        if (node is null) return ParamBag.Empty;
        if (node is not JsonObject o) throw new DialogFormatException(path, "Expected an object.");
        var d = new Dictionary<string, object?>();
        foreach (var kv in o) d[kv.Key] = ValueFromJson(kv.Value, path + "." + kv.Key);
        return new ParamBag(d);
    }

    private static object? ValueFromJson(JsonNode? n, string path)
    {
        switch (n)
        {
            case null: return null;
            case JsonObject: return FromJson(n, path);
            case JsonArray a:
                var list = new List<object?>();
                for (var i = 0; i < a.Count; i++) list.Add(ValueFromJson(a[i], $"{path}[{i}]"));
                return list.AsReadOnly();
            case JsonValue v:
                return v.GetValueKind() switch
                {
                    JsonValueKind.String => v.GetValue<string>(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Number => v.GetValue<double>(),
                    _ => throw new DialogFormatException(path, "Unsupported value."),
                };
            default: throw new DialogFormatException(path, "Unsupported value.");
        }
    }
}
