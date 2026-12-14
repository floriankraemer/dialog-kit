using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Builds the JSON tree of content objects. Optional fields that hold their default are omitted; key order is fixed.</summary>
internal static class ContentJsonWriter
{
    public static JsonObject Graph(DialogGraph g)
    {
        var o = new JsonObject { ["format"] = DialogGraph.CurrentFormat, ["id"] = g.Id };
        if (g.CharacterId is not null) o["character"] = g.CharacterId;
        o["entry"] = g.EntryNodeId;
        o["nodes"] = new JsonArray(g.Nodes.Select(n => (JsonNode?)Node(n)).ToArray());
        if (g.LocalVariables.Count > 0) o["variables"] = ParamBagJson.ToJson(g.LocalVariables);
        if (g.Layout.Count > 0)
        {
            var layout = new JsonObject();
            foreach (var kv in g.Layout.OrderBy(k => k.Key, StringComparer.Ordinal))
                layout[kv.Key] = new JsonArray(JsonValue.Create(kv.Value.X), JsonValue.Create(kv.Value.Y));
            o["layout"] = layout;
        }
        return o;
    }

    public static JsonObject Character(CharacterDef c)
    {
        var o = new JsonObject { ["format"] = DialogGraph.CurrentFormat, ["id"] = c.Id };
        if (!c.Name.IsEmpty) o["name"] = Text(c.Name);
        if (c.FactionId is not null) o["faction"] = c.FactionId;
        if (c.Tags.Count > 0) o["tags"] = Strings(c.Tags);
        if (c.DefaultDialogId is not null) o["default_dialog"] = c.DefaultDialogId;
        if (!c.Persona.IsEmpty) o["persona"] = WritePersona(c.Persona);
        if (c.Attributes.Count > 0) o["attributes"] = ParamBagJson.ToJson(c.Attributes);
        return o;
    }

    public static JsonObject Faction(FactionDef f)
    {
        var o = new JsonObject { ["format"] = DialogGraph.CurrentFormat, ["id"] = f.Id };
        if (!f.Name.IsEmpty) o["name"] = Text(f.Name);
        if (f.Relations.Count > 0)
        {
            var rel = new JsonObject();
            foreach (var kv in f.Relations.OrderBy(k => k.Key, StringComparer.Ordinal)) rel[kv.Key] = kv.Value;
            o["relations"] = rel;
        }
        if (f.Attributes.Count > 0) o["attributes"] = ParamBagJson.ToJson(f.Attributes);
        return o;
    }

    private static JsonObject WritePersona(Persona p)
    {
        var o = new JsonObject();
        Put(o, "description", p.Description);
        Put(o, "personality", p.Personality);
        Put(o, "speech_style", p.SpeechStyle);
        Put(o, "knowledge", p.Knowledge);
        Put(o, "secrets", p.Secrets);
        Put(o, "goals", p.Goals);
        Put(o, "boundaries", p.Boundaries);
        if (p.ExampleLines.Count > 0) o["example_lines"] = Strings(p.ExampleLines);
        return o;
    }

    internal static JsonObject Node(DialogNode n)
    {
        var o = new JsonObject { ["id"] = n.Id, ["type"] = n.Kind };
        switch (n)
        {
            case LineNode l:
                PutOpt(o, "speaker", l.Speaker);
                o["text"] = Text(l.Text);
                PutOpt(o, "voice", l.Voice);
                PutOpt(o, "next", l.Next);
                break;
            case ChoiceNode c:
                if (c.Prompt is not null) o["prompt"] = Text(c.Prompt);
                PutOpt(o, "prompt_voice", c.PromptVoice);
                o["options"] = new JsonArray(c.Options.Select(x => (JsonNode?)Option(x)).ToArray());
                break;
            case BranchNode b:
                o["routes"] = new JsonArray(b.Routes.Select(r => (JsonNode?)new JsonObject { ["if"] = Condition(r.Condition), ["to"] = r.Target }).ToArray());
                PutOpt(o, "default", b.DefaultTarget);
                break;
            case ActionNode a:
                PutEffects(o, a.Effects);
                PutEvents(o, a.Events);
                PutOpt(o, "next", a.Next);
                break;
            case JumpNode j:
                PutOpt(o, "graph", j.GraphId);
                PutOpt(o, "node", j.NodeId);
                break;
            case AiLineNode ai:
                PutOpt(o, "speaker", ai.Speaker);
                o["instruction"] = ai.Instruction;
                if (!ai.Fallback.IsEmpty) o["fallback"] = Text(ai.Fallback);
                PutOpt(o, "voice", ai.Voice);
                if (ai.MaxTokens != 200) o["max_tokens"] = ai.MaxTokens;
                PutOpt(o, "next", ai.Next);
                break;
            case EndNode e:
                PutOpt(o, "outcome", e.Outcome);
                PutEvents(o, e.Events);
                break;
            case CustomNode cu:
                o["handler"] = cu.Type;
                if (cu.Params.Count > 0) o["params"] = ParamBagJson.ToJson(cu.Params);
                PutOpt(o, "next", cu.Next);
                break;
            default:
                throw new DialogException($"Cannot serialize node kind '{n.Kind}'.");
        }
        Put(o, "comment", n.Comment);
        return o;
    }

    internal static JsonObject Option(DialogOption x)
    {
        var o = new JsonObject { ["id"] = x.Id, ["text"] = Text(x.Text) };
        if (x.Condition is not null) o["if"] = Condition(x.Condition);
        if (x.Visibility == OptionVisibility.ShowDisabled) o["visibility"] = "show_disabled";
        PutOpt(o, "voice", x.Voice);
        if (x.DisabledReason is not null) o["disabled_reason"] = Text(x.DisabledReason);
        PutEffects(o, x.Effects);
        PutEvents(o, x.Events);
        PutOpt(o, "to", x.Target);
        if (x.OnceOnly) o["once"] = true;
        return o;
    }

    internal static JsonNode Condition(ConditionExpr c) => c switch
    {
        AllCondition a => new JsonObject { ["all"] = new JsonArray(a.Items.Select(Condition).ToArray()) },
        AnyCondition a => new JsonObject { ["any"] = new JsonArray(a.Items.Select(Condition).ToArray()) },
        NotCondition n => new JsonObject { ["not"] = Condition(n.Item) },
        LeafCondition l => WithParams(new JsonObject { ["type"] = l.Type }, l.Params, "params"),
        _ => throw new DialogException($"Cannot serialize condition '{c.GetType().Name}'."),
    };

    private static JsonObject WithParams(JsonObject o, ParamBag bag, string key)
    {
        if (bag.Count > 0) o[key] = ParamBagJson.ToJson(bag);
        return o;
    }

    internal static void PutEffects(JsonObject o, IReadOnlyList<EffectDef> effects)
    {
        if (effects.Count == 0) return;
        o["effects"] = new JsonArray(effects.Select(e => (JsonNode?)WithParams(new JsonObject { ["type"] = e.Type }, e.Params, "params")).ToArray());
    }

    internal static void PutEvents(JsonObject o, IReadOnlyList<EventDef> events)
    {
        if (events.Count == 0) return;
        o["events"] = new JsonArray(events.Select(e => (JsonNode?)WithParams(new JsonObject { ["name"] = e.Name }, e.Payload, "payload")).ToArray());
    }

    private static JsonObject Text(LocalizedText t) => new() { ["key"] = t.Key, ["text"] = t.Fallback };
    private static JsonArray Strings(IEnumerable<string> items) => new(items.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
    private static void Put(JsonObject o, string key, string value) { if (value.Length > 0) o[key] = value; }
    private static void PutOpt(JsonObject o, string key, string? value) { if (value is not null) o[key] = value; }
}
