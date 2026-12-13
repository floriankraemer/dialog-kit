using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>
/// Reads and writes single pieces of a dialog (node, option, condition, effects, events) in the same JSON
/// format as whole files. Used by the graph editor's JSON fields and by MCP tools that take fragments.
/// </summary>
public static class DialogJsonFragments
{
    public static JsonObject WriteNode(DialogNode node) => ContentJsonWriter.Node(node);
    public static DialogNode ReadNode(JsonNode? json, string path = "node") => ContentJsonReader.Node(JsonNodeReader.Of(json, path));

    public static JsonObject WriteOption(DialogOption option) => ContentJsonWriter.Option(option);
    public static DialogOption ReadOption(JsonNode? json, string path = "option") => ContentJsonReader.Option(JsonNodeReader.Of(json, path));

    public static JsonNode WriteCondition(ConditionExpr condition) => ContentJsonWriter.Condition(condition);
    public static ConditionExpr ReadCondition(JsonNode? json, string path = "if") => ContentJsonReader.Condition(json, path);

    /// <summary>Writes effects as a JSON array (empty array when there are none).</summary>
    public static JsonArray WriteEffects(IReadOnlyList<EffectDef> effects) => Extract(o => ContentJsonWriter.PutEffects(o, effects), "effects");
    /// <summary>Reads an effects array. Error paths are reported below <paramref name="parentPath"/>.</summary>
    public static IReadOnlyList<EffectDef> ReadEffects(JsonNode? array, string parentPath = "$") =>
        ContentJsonReader.Effects(JsonNodeReader.Of(Wrap("effects", array), parentPath));

    /// <summary>Writes events as a JSON array (empty array when there are none).</summary>
    public static JsonArray WriteEvents(IReadOnlyList<EventDef> events) => Extract(o => ContentJsonWriter.PutEvents(o, events), "events");
    /// <summary>Reads an events array. Error paths are reported below <paramref name="parentPath"/>.</summary>
    public static IReadOnlyList<EventDef> ReadEvents(JsonNode? array, string parentPath = "$") =>
        ContentJsonReader.Events(JsonNodeReader.Of(Wrap("events", array), parentPath));

    private static JsonArray Extract(System.Action<JsonObject> put, string key)
    {
        var o = new JsonObject();
        put(o);
        return o[key] is JsonArray a ? (JsonArray)a.DeepClone() : new JsonArray();
    }

    private static JsonObject Wrap(string key, JsonNode? array) => new() { [key] = array?.DeepClone() ?? new JsonArray() };
}
