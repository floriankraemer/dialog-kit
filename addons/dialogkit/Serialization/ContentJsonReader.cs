using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Builds content objects from parsed JSON, reporting errors with the JSON path of the offending value.</summary>
internal static class ContentJsonReader
{
    public static DialogGraph Graph(string text)
    {
        var r = Root(text);
        var layout = new Dictionary<string, NodePosition>();
        foreach (var (key, node, path) in r.Properties("layout"))
            layout[key] = Position(node, path);
        var nodes = new List<DialogNode>();
        foreach (var (node, path) in r.Array("nodes")) nodes.Add(Node(JsonNodeReader.Of(node, path)));
        return new DialogGraph
        {
            Id = r.String("id"),
            CharacterId = r.OptString("character"),
            EntryNodeId = r.String("entry"),
            Nodes = nodes,
            LocalVariables = ParamBagJson.FromJson(r.Raw("variables"), r.ChildPath("variables")),
            Layout = layout,
        };
    }

    public static CharacterDef Character(string text)
    {
        var r = Root(text);
        return new CharacterDef
        {
            Id = r.String("id"),
            Name = OptText(r, "name") ?? LocalizedText.Empty,
            FactionId = r.OptString("faction"),
            Tags = StringList(r, "tags"),
            DefaultDialogId = r.OptString("default_dialog"),
            Persona = r.OptObject("persona") is { } p ? ReadPersona(p) : Core.Persona.Empty,
            Attributes = ParamBagJson.FromJson(r.Raw("attributes"), r.ChildPath("attributes")),
        };
    }

    public static FactionDef Faction(string text)
    {
        var r = Root(text);
        var relations = new Dictionary<string, double>();
        foreach (var (key, node, path) in r.Properties("relations"))
            relations[key] = node is JsonValue v && v.TryGetValue<double>(out var d) ? d : throw new DialogFormatException(path, "Expected a number.");
        return new FactionDef
        {
            Id = r.String("id"),
            Name = OptText(r, "name") ?? LocalizedText.Empty,
            Relations = relations,
            Attributes = ParamBagJson.FromJson(r.Raw("attributes"), r.ChildPath("attributes")),
        };
    }

    private static JsonNodeReader Root(string text)
    {
        var r = JsonNodeReader.Parse(text);
        var format = r.Int("format", DialogGraph.CurrentFormat);
        if (format > DialogGraph.CurrentFormat)
            throw r.Fail("format", $"Format {format} is newer than the supported format {DialogGraph.CurrentFormat}.");
        return r;
    }

    private static NodePosition Position(JsonNode? node, string path)
    {
        if (node is JsonArray { Count: 2 } a && a[0] is JsonValue x && a[1] is JsonValue y
            && x.TryGetValue<float>(out var fx) && y.TryGetValue<float>(out var fy))
            return new NodePosition(fx, fy);
        throw new DialogFormatException(path, "Expected [x, y].");
    }

    private static Persona ReadPersona(JsonNodeReader p) => new()
    {
        Description = p.OptString("description") ?? "",
        Personality = p.OptString("personality") ?? "",
        SpeechStyle = p.OptString("speech_style") ?? "",
        Knowledge = p.OptString("knowledge") ?? "",
        Secrets = p.OptString("secrets") ?? "",
        Goals = p.OptString("goals") ?? "",
        Boundaries = p.OptString("boundaries") ?? "",
        ExampleLines = StringList(p, "example_lines"),
    };

    private static IReadOnlyList<string> StringList(JsonNodeReader r, string key) =>
        r.Array(key).Select(e => JsonNodeReader.StringValue(e.Node, e.Path)).ToList();

    private static LocalizedText? OptText(JsonNodeReader r, string key)
    {
        var n = r.Raw(key);
        return n is null ? null : Text(n, r.ChildPath(key));
    }

    private static LocalizedText Text(JsonNode? n, string path)
    {
        if (n is JsonValue) return new LocalizedText("", JsonNodeReader.StringValue(n, path));
        var o = JsonNodeReader.Of(n, path);
        return new LocalizedText(o.OptString("key") ?? "", o.OptString("text") ?? "");
    }

    internal static DialogNode Node(JsonNodeReader r)
    {
        var id = r.String("id");
        var type = r.String("type");
        var comment = r.OptString("comment") ?? "";
        switch (type)
        {
            case NodeKinds.Line:
                return new LineNode { Id = id, Comment = comment, Speaker = r.OptString("speaker"), Text = OptText(r, "text") ?? LocalizedText.Empty, Voice = r.OptString("voice"), Next = r.OptString("next") };
            case NodeKinds.Choice:
                return new ChoiceNode
                {
                    Id = id, Comment = comment, Prompt = OptText(r, "prompt"), PromptVoice = r.OptString("prompt_voice"),
                    Options = r.Array("options").Select(e => Option(JsonNodeReader.Of(e.Node, e.Path))).ToList(),
                };
            case NodeKinds.Branch:
                return new BranchNode
                {
                    Id = id, Comment = comment, DefaultTarget = r.OptString("default"),
                    Routes = r.Array("routes").Select(e => Route(JsonNodeReader.Of(e.Node, e.Path))).ToList(),
                };
            case NodeKinds.Action:
                return new ActionNode { Id = id, Comment = comment, Effects = Effects(r), Events = Events(r), Next = r.OptString("next") };
            case NodeKinds.Jump:
                return new JumpNode { Id = id, Comment = comment, GraphId = r.OptString("graph"), NodeId = r.OptString("node") };
            case NodeKinds.AiLine:
                return new AiLineNode
                {
                    Id = id, Comment = comment, Speaker = r.OptString("speaker"), Instruction = r.OptString("instruction") ?? "",
                    Fallback = OptText(r, "fallback") ?? LocalizedText.Empty, MaxTokens = r.Int("max_tokens", 200), Voice = r.OptString("voice"), Next = r.OptString("next"),
                };
            case NodeKinds.End:
                return new EndNode { Id = id, Comment = comment, Outcome = r.OptString("outcome"), Events = Events(r) };
            case NodeKinds.Custom:
                return new CustomNode
                {
                    Id = id, Comment = comment, Type = r.String("handler"),
                    Params = ParamBagJson.FromJson(r.Raw("params"), r.ChildPath("params")), Next = r.OptString("next"),
                };
            default:
                throw r.Fail("type", $"Unknown node type '{type}'.");
        }
    }

    internal static DialogOption Option(JsonNodeReader r)
    {
        var visibility = r.OptString("visibility") ?? "hide";
        return new DialogOption
        {
            Id = r.String("id"),
            Text = OptText(r, "text") ?? LocalizedText.Empty,
            Condition = r.Has("if") ? Condition(r.Raw("if"), r.ChildPath("if")) : null,
            Visibility = visibility switch
            {
                "hide" => OptionVisibility.Hide,
                "show_disabled" => OptionVisibility.ShowDisabled,
                _ => throw r.Fail("visibility", "Expected \"hide\" or \"show_disabled\"."),
            },
            DisabledReason = OptText(r, "disabled_reason"),
            Effects = Effects(r),
            Events = Events(r),
            Voice = r.OptString("voice"),
            Target = r.OptString("to"),
            OnceOnly = r.Bool("once", false),
        };
    }

    private static BranchRoute Route(JsonNodeReader r)
    {
        if (!r.Has("if")) throw r.Fail("if", "Required condition is missing.");
        return new BranchRoute(Condition(r.Raw("if"), r.ChildPath("if")), r.String("to"));
    }

    internal static ConditionExpr Condition(JsonNode? node, string path)
    {
        var r = JsonNodeReader.Of(node, path);
        if (r.Has("all")) return new AllCondition(ConditionList(r, "all"));
        if (r.Has("any")) return new AnyCondition(ConditionList(r, "any"));
        if (r.Has("not")) return new NotCondition(Condition(r.Raw("not"), r.ChildPath("not")));
        if (r.Has("type")) return new LeafCondition(r.String("type"), ParamBagJson.FromJson(r.Raw("params"), r.ChildPath("params")));
        throw new DialogFormatException(path, "A condition needs one of \"all\", \"any\", \"not\" or \"type\".");
    }

    private static IReadOnlyList<ConditionExpr> ConditionList(JsonNodeReader r, string key) =>
        r.Array(key).Select(e => Condition(e.Node, e.Path)).ToList();

    internal static IReadOnlyList<EffectDef> Effects(JsonNodeReader r) =>
        r.Array("effects").Select(e =>
        {
            var o = JsonNodeReader.Of(e.Node, e.Path);
            return new EffectDef(o.String("type"), ParamBagJson.FromJson(o.Raw("params"), o.ChildPath("params")));
        }).ToList();

    internal static IReadOnlyList<EventDef> Events(JsonNodeReader r) =>
        r.Array("events").Select(e =>
        {
            var o = JsonNodeReader.Of(e.Node, e.Path);
            return new EventDef(o.String("name"), ParamBagJson.FromJson(o.Raw("payload"), o.ChildPath("payload")));
        }).ToList();
}
