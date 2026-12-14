using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>Describes the built-in node kinds as parameter schemas, in the JSON field names of the dialog file format.</summary>
internal static class NodeTypeCatalog
{
    public sealed record Entry(string Type, string Description, ParamSchema Schema);

    private static readonly ParamSpec Id = new("id", ParamType.String, "Unique node id within the graph.");
    private static readonly ParamSpec Comment = new("comment", ParamType.String, "Author note, never shown to players.", false);
    private static readonly ParamSpec Next = new("next", ParamType.NodeRef, "Id of the node that follows. Omit to end the dialog.", false);
    private static readonly ParamSpec Speaker = new("speaker", ParamType.String, "Character id, 'player' or 'narrator'. Omit for the graph's character.", false);
    private static readonly ParamSpec Voice = new("voice", ParamType.String, "Explicit audio file of the text (may contain {locale}). Default: resolved from the text key. AI-generated text is never voiced.", false);

    public static IReadOnlyList<Entry> BuiltIns { get; } = new[]
    {
        Make(NodeKinds.Line, "A spoken line. Shows its text and continues at 'next'.",
            Speaker, Text("text", "Line text: a string or {\"key\",\"text\"}.", true), Voice, Next),
        Make(NodeKinds.Choice, "The player picks one option.",
            Text("prompt", "Optional text shown above the options.", false),
            new ParamSpec("prompt_voice", ParamType.String, "Explicit audio file of the prompt (may contain {locale}). Default: resolved from the prompt key.", false),
            new ParamSpec("options", ParamType.Any, "Array of options: {id, text, voice, if, visibility (hide|show_disabled), disabled_reason, effects, events, to, once}.")),
        Make(NodeKinds.Branch, "Invisible routing: the first route whose condition holds wins, else 'default'.",
            new ParamSpec("routes", ParamType.Any, "Array of {\"if\": <condition>, \"to\": node id}, evaluated in order."),
            new ParamSpec("default", ParamType.NodeRef, "Node used when no route matches.", false)),
        Make(NodeKinds.Action, "Applies effects and publishes events, then continues at 'next'.",
            new ParamSpec("effects", ParamType.Any, "Array of {\"type\": <effect type>, \"params\": {...}}. See dialog_list_effect_types.", false),
            new ParamSpec("events", ParamType.Any, "Array of {\"name\": ..., \"payload\": {...}}.", false), Next),
        Make(NodeKinds.Jump, "Continues in another graph and/or at another node.",
            new ParamSpec("graph", ParamType.DialogRef, "Target graph. Omit for this graph.", false),
            new ParamSpec("node", ParamType.NodeRef, "Target node. Omit for the entry node of the target graph.", false)),
        Make(NodeKinds.AiLine, "A line written by an AI from the character persona and the instruction. Falls back to authored text.",
            Speaker,
            new ParamSpec("instruction", ParamType.String, "What the line should achieve."),
            Text("fallback", "Text used when no AI is available or it fails.", true),
            Voice,
            new ParamSpec("max_tokens", ParamType.Integer, "Upper bound for the generated line.", false) { Default = 200 }, Next),
        Make(NodeKinds.End, "Ends the dialog with an optional outcome and events.",
            new ParamSpec("outcome", ParamType.String, "Free outcome id the game can react to.", false),
            new ParamSpec("events", ParamType.Any, "Array of {\"name\": ..., \"payload\": {...}}.", false)),
        Make(NodeKinds.Custom, "A node run by a registered node handler. Use the handler ids listed with kind 'custom'.",
            new ParamSpec("handler", ParamType.String, "Id of the registered node handler."),
            new ParamSpec("params", ParamType.Any, "Parameters of the handler.", false), Next),
    };

    private static ParamSpec Text(string name, string description, bool required) => new(name, ParamType.Any, description, required);

    private static Entry Make(string kind, string description, params ParamSpec[] specs)
    {
        var all = new List<ParamSpec> { Id, new("type", ParamType.Enum, "Node type.") { Choices = new[] { kind } } };
        all.AddRange(specs);
        all.Add(Comment);
        return new Entry(kind, description, new ParamSchema(all));
    }
}
