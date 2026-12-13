using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Mcp;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// MCP tools that look into running dialogs of a game: <c>dialog_runtime_sessions</c> and <c>dialog_runtime_choose</c>.
/// They act on every <see cref="DialogRunner"/> in the scene tree group <see cref="DialogRunner.GroupName"/>.
/// </summary>
public sealed class DialogRuntimeTools : IDialogMcpToolContributor
{
    private readonly Func<IEnumerable<DialogRunner>> _runners;

    /// <param name="runners">Supplies the runners to inspect (the runtime bridge passes the scene tree group).</param>
    public DialogRuntimeTools(Func<IEnumerable<DialogRunner>> runners) => _runners = runners ?? throw new ArgumentNullException(nameof(runners));

    /// <inheritdoc />
    public IEnumerable<IDialogMcpTool> GetTools()
    {
        yield return new Tool("dialog_runtime_sessions",
            "Lists the dialog sessions running in the game: runner path, graph, node, character, current step and transcript.",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }, true,
            (_, _) => new JsonObject { ["sessions"] = new JsonArray(_runners().Select(r => (JsonNode?)Describe(r)).ToArray()) });

        yield return new Tool("dialog_runtime_choose",
            "Picks an option in a running dialog, as the player would. Identify the runner by path or index (see dialog_runtime_sessions).",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["runner"] = new JsonObject { ["type"] = new JsonArray("string", "integer"), ["description"] = "Runner path or index; optional when only one dialog is running." },
                    ["option"] = new JsonObject { ["type"] = "string", ["description"] = "Id of an enabled option." },
                },
                ["required"] = new JsonArray("option"),
            }, false, Choose);
    }

    private JsonNode? Choose(JsonObject args, DialogToolContext _)
    {
        var option = args["option"]?.GetValue<string>();
        if (string.IsNullOrEmpty(option)) throw new DialogException("Argument 'option' is required.");
        var runner = Pick(args["runner"]);
        if (runner.Session?.Current is not ChoiceStep choice) throw new DialogException("The dialog is not waiting for a choice.");
        var entry = choice.Options.FirstOrDefault(o => o.Id == option) ?? throw new DialogException($"Option '{option}' does not exist at node '{choice.NodeId}'.");
        if (!entry.Enabled) throw new DialogException($"Option '{option}' is disabled: {entry.DisabledReason}");
        runner.Choose(option);
        return Describe(runner);
    }

    private DialogRunner Pick(JsonNode? selector)
    {
        var all = _runners().ToList();
        if (all.Count == 0) throw new DialogException("No dialog runner is active.");
        if (selector is null) return all.Count == 1 ? all[0] : throw new DialogException("Several runners exist; pass 'runner' (path or index).");
        if (selector is JsonValue v)
        {
            if (v.TryGetValue<int>(out var index))
                return index >= 0 && index < all.Count ? all[index] : throw new DialogException($"No runner with index {index}.");
            if (v.TryGetValue<string>(out var path))
                return all.FirstOrDefault(r => PathOf(r) == path) ?? throw new DialogException($"No runner at '{path}'.");
        }
        throw new DialogException("'runner' must be a path or an index.");
    }

    private static string PathOf(Node node) => node.IsInsideTree() ? node.GetPath().ToString() : node.Name.ToString();

    private static JsonObject Describe(DialogRunner runner)
    {
        var json = new JsonObject { ["runner"] = PathOf(runner), ["running"] = runner.IsRunning };
        if (runner.Session is not { } session) return json;
        var snapshot = session.Snapshot();
        json["session"] = snapshot.SessionId;
        json["graph"] = snapshot.GraphId;
        json["node"] = snapshot.NodeId ?? session.Current?.NodeId;
        json["character"] = snapshot.CharacterId;
        json["finished"] = session.IsFinished;
        json["step"] = session.Current is { } step ? SimulationTools.StepJson(step) : null;
        json["transcript"] = new JsonArray(snapshot.Transcript.Select(e => (JsonNode?)new JsonObject
        {
            ["speaker"] = e.SpeakerId, ["text"] = e.Text, ["node"] = e.NodeId, ["option"] = e.OptionId,
        }).ToArray());
        return json;
    }

    private sealed class Tool : IDialogMcpTool
    {
        private readonly Func<JsonObject, DialogToolContext, JsonNode?> _run;

        public Tool(string name, string description, JsonObject schema, bool readOnly, Func<JsonObject, DialogToolContext, JsonNode?> run)
        {
            Name = name;
            Description = description;
            InputSchema = schema;
            ReadOnly = readOnly;
            _run = run;
        }

        public string Name { get; }
        public string Description { get; }
        public JsonObject InputSchema { get; }
        public bool ReadOnly { get; }
        public JsonNode? Invoke(JsonObject arguments, DialogToolContext context) => _run(arguments, context);
    }
}
