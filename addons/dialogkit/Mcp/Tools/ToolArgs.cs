using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>Typed access to tool arguments. Problems are reported as <see cref="DialogException"/> naming the argument.</summary>
internal sealed class ToolArgs
{
    private readonly JsonObject _json;

    public ToolArgs(JsonObject json) => _json = json;

    /// <summary>True when the argument is present and not null.</summary>
    public bool Has(string name) => _json[name] is not null;

    public string Str(string name)
    {
        var value = OptStr(name);
        return string.IsNullOrWhiteSpace(value) ? throw new DialogException($"Argument '{name}' is required.") : value;
    }

    public string? OptStr(string name) => _json[name] switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => throw new DialogException($"Argument '{name}' must be a string."),
    };

    public bool? OptBool(string name) => _json[name] switch
    {
        null => null,
        JsonValue v when v.TryGetValue<bool>(out var b) => b,
        _ => throw new DialogException($"Argument '{name}' must be true or false."),
    };

    public double? OptDouble(string name) => _json[name] switch
    {
        null => null,
        JsonValue v when v.TryGetValue<double>(out var d) => d,
        _ => throw new DialogException($"Argument '{name}' must be a number."),
    };

    /// <summary>A required JSON object. A string holding a JSON object is accepted too, since some clients stringify nested arguments.</summary>
    public JsonObject Obj(string name) => OptObj(name) ?? throw new DialogException($"Argument '{name}' is required.");

    public JsonObject? OptObj(string name)
    {
        var node = _json[name];
        if (node is JsonValue v && v.TryGetValue<string>(out var text))
        {
            try { node = JsonNode.Parse(text); }
            catch (JsonException) { throw new DialogException($"Argument '{name}' must be a JSON object."); }
        }
        return node switch
        {
            null => null,
            JsonObject o => (JsonObject)o.DeepClone(),
            _ => throw new DialogException($"Argument '{name}' must be a JSON object."),
        };
    }

    /// <summary>An optional array of strings; empty when absent.</summary>
    public IReadOnlyList<string> Strings(string name) => _json[name] switch
    {
        null => new List<string>(),
        JsonArray a when a.All(n => n is JsonValue v && v.TryGetValue<string>(out _)) => a.Select(n => (string)n!).ToList(),
        _ => throw new DialogException($"Argument '{name}' must be an array of strings."),
    };

    public JsonNode? Raw(string name) => _json[name];
}
