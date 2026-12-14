using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;

namespace DialogKit.Mcp;

/// <summary>Tools that play a dialog step by step against a configurable context (no game needed).</summary>
internal sealed class SimulationTools
{
    private static readonly string[] QuestStates = { "not_started", "active", "completed", "failed" };

    private readonly SimulationSession _session;

    public SimulationTools(SimulationSession session) => _session = session;

    public IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("sim_set_context",
            "Sets the world the simulated player is in. Values are merged into the current context and apply from the next dialog_sim_start. The context is also used by dialog_build_persona_prompt.",
            ToolSchema.Object(null,
                ("standing", ToolSchema.NumberMap("Personal standing by character id, e.g. {\"mara\": 25}.")),
                ("factions", ToolSchema.NumberMap("Faction standing by faction id.")),
                ("quests", ToolSchema.FreeObject("Quest states by quest id: not_started, active, completed or failed.")),
                ("objectives", ToolSchema.FreeObject("Objectives by quest id: {\"quest\": {\"objective\": true}}.")),
                ("variables", ToolSchema.Array("Variables to set.", ToolSchema.Object(new[] { "scope", "name", "value" },
                    ("scope", ToolSchema.String("Variable scope.", "global", "player", "character", "dialog")),
                    ("name", ToolSchema.String("Variable name.")),
                    ("value", new JsonObject { ["description"] = "Any JSON value." })))),
                ("locale", ToolSchema.String("Locale code, e.g. en.")),
                ("voice_pattern", ToolSchema.String("Voice file pattern with {locale}, {key}, {speaker}, {graph}, {node}, {option}. Default res://voice/{locale}/{key}.")),
                ("voice_fallback_locale", ToolSchema.String("Locale tried last when a voice file is missing in the current one.")),
                ("reset", ToolSchema.Boolean("Clear the whole context before applying the other values."))),
            false, (a, _) => SetContext(a));

        yield return DelegateTool.Define("sim_start",
            "Starts a dialog from its entry (or the given node) with fresh state and returns the first step. Uses the latest content, including unsaved edits of an open editor.",
            ToolSchema.Object(new[] { "graph" },
                ("graph", ToolSchema.String("Id of the dialog.")),
                ("node", ToolSchema.String("Start at this node instead of the entry."))),
            false, (a, ctx) => Start(a.Str("graph"), a.OptStr("node"), ctx));

        yield return DelegateTool.Define("sim_advance",
            "Continues after a line step and returns the next step.",
            ToolSchema.Object(null), false,
            (_, _) => StepResult(Blocking.Run(() => Started().AdvanceAsync())));

        yield return DelegateTool.Define("sim_choose",
            "Picks an enabled option of the current choice step and returns the next step.",
            ToolSchema.Object(new[] { "option" }, ("option", ToolSchema.String("Id of the option."))),
            false, (a, _) =>
            {
                var option = a.Str("option");
                return StepResult(Blocking.Run(() => Started().ChooseAsync(option)));
            });

        yield return DelegateTool.Define("sim_refresh",
            "Re-renders the current step against the current simulated state (conditions, placeholders, voice) without effects, events, visits or AI calls, and returns it. Use it after dialog_sim_set_context changed quests, standing or variables while a step is shown.",
            ToolSchema.Object(null), false,
            (_, _) => StepResult(Started().Refresh()));

        yield return DelegateTool.Define("sim_state",
            "Shows the current step, the transcript, the published events and the context values of the simulation.",
            ToolSchema.Object(null), true, (_, _) => State());
    }

    private JsonObject SetContext(ToolArgs a)
    {
        // Parse and validate everything first; the session is only touched (reset, then apply) once all of it is valid.
        var apply = new List<Action>();
        foreach (var (id, value) in Entries(a, "standing")) { var n = Number(value, "standing", id); var i = id; apply.Add(() => _session.SetStanding(i, n)); }
        foreach (var (id, value) in Entries(a, "factions")) { var n = Number(value, "factions", id); var i = id; apply.Add(() => _session.SetFactionStanding(i, n)); }
        foreach (var (id, value) in Entries(a, "quests")) { var s = ParseQuestState(value, id); var i = id; apply.Add(() => _session.SetQuest(i, s)); }
        foreach (var (quest, value) in Entries(a, "objectives"))
        {
            if (value is not JsonObject objectives) throw new DialogException($"objectives.{quest} must be an object of objective ids to true/false.");
            foreach (var (objective, done) in objectives)
            {
                var flag = done is JsonValue v && v.TryGetValue<bool>(out var b) ? b : throw new DialogException($"objectives.{quest}.{objective} must be true or false.");
                var q = quest;
                var o = objective;
                apply.Add(() => _session.Simulator.SetObjective(q, o, flag));
            }
        }
        if (a.Raw("variables") is { } variables)
        {
            if (variables is not JsonArray list) throw new DialogException("Argument 'variables' must be an array.");
            foreach (var item in list.OfType<JsonObject>())
            {
                var scopeText = item["scope"]?.GetValue<string>() ?? "";
                if (!Enum.TryParse<VariableScope>(scopeText, true, out var scope)) throw new DialogException($"Unknown variable scope '{scopeText}'. Use global, player, character or dialog.");
                var name = item["name"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(name)) throw new DialogException("A variable needs a 'name'.");
                var value = JsonValues.FromNode(item["value"]);
                apply.Add(() => _session.Simulator.SetVariable(scope, name, value));
            }
        }
        var newLocale = a.OptStr("locale") is { Length: > 0 } locale ? locale : null;
        var reset = a.OptBool("reset") == true;

        if (reset) _session.Reset();
        foreach (var step in apply) step();
        if (newLocale is not null) _session.Locale = newLocale;
        if (a.OptStr("voice_pattern") is { Length: > 0 } pattern) _session.VoicePattern = pattern;
        if (a.OptStr("voice_fallback_locale") is { Length: > 0 } fallback) _session.VoiceFallbackLocale = fallback;

        return new JsonObject { ["locale"] = _session.Locale, ["context"] = ContextJson() };
    }

    private JsonObject Start(string graphId, string? nodeId, DialogToolContext ctx)
    {
        _session.UseContent(ContentAccess.Load(ctx).Database);
        _session.Simulator.Voice = ctx.ProjectFiles is { } files
            ? new ConventionVoiceResolver(files.Exists, _session.VoicePattern ?? ConventionVoiceResolver.DefaultPattern, _session.VoiceFallbackLocale)
            : null;
        var step = Blocking.Run(() => _session.Simulator.StartAsync(graphId, nodeId));
        return StepResult(step);
    }

    private PreviewSimulator Started() =>
        _session.Simulator.Current is null ? throw new DialogException("No simulation is running. Call dialog_sim_start first.") : _session.Simulator;

    private JsonObject StepResult(DialogStep step) => new() { ["step"] = StepJson(step), ["finished"] = _session.Simulator.IsFinished };

    private JsonObject State()
    {
        var sim = _session.Simulator;
        return new JsonObject
        {
            ["started"] = sim.Current is not null,
            ["finished"] = sim.IsFinished,
            ["locale"] = sim.Locale,
            ["step"] = sim.Current is { } step ? StepJson(step) : null,
            ["transcript"] = new JsonArray(sim.Transcript.Select(t => (JsonNode?)new JsonObject
            {
                ["speaker"] = t.SpeakerId, ["text"] = t.Text, ["node"] = t.NodeId, ["option"] = t.OptionId,
            }).ToArray()),
            ["events"] = new JsonArray(sim.Events.Events.Select(e => (JsonNode?)new JsonObject
            {
                ["name"] = e.Name, ["node"] = e.Context.NodeId, ["payload"] = JsonValues.ToNode(e.Payload),
            }).ToArray()),
            ["context"] = ContextJson(),
        };
    }

    private JsonObject ContextJson()
    {
        var json = new JsonObject();
        foreach (var (key, value) in _session.Simulator.ContextSummary()) json[key] = JsonValues.ToNode(value);
        return json;
    }

    /// <summary>Renders a step: kind line, choice or end plus its fields. Voice paths appear as <c>voice</c> / <c>prompt_voice</c> when present.</summary>
    internal static JsonObject StepJson(DialogStep step)
    {
        switch (step)
        {
            case LineStep l:
                var line = new JsonObject { ["kind"] = "line", ["node"] = l.NodeId, ["speaker"] = l.SpeakerId, ["text"] = l.Text, ["ai_generated"] = l.IsAiGenerated };
                if (l.VoicePath is not null) line["voice"] = l.VoicePath;
                return line;
            case ChoiceStep c:
                var choice = new JsonObject { ["kind"] = "choice", ["node"] = c.NodeId, ["prompt"] = c.Prompt };
                if (c.PromptVoicePath is not null) choice["prompt_voice"] = c.PromptVoicePath;
                choice["options"] = new JsonArray(c.Options.Select(o =>
                {
                    var option = new JsonObject { ["id"] = o.Id, ["text"] = o.Text, ["enabled"] = o.Enabled, ["reason"] = o.DisabledReason };
                    if (o.VoicePath is not null) option["voice"] = o.VoicePath;
                    return (JsonNode?)option;
                }).ToArray());
                return choice;
            case EndStep e:
                return new JsonObject { ["kind"] = "end", ["node"] = e.NodeId, ["outcome"] = e.Outcome };
            default:
                return new JsonObject { ["kind"] = "unknown", ["node"] = step.NodeId };
        }
    }

    private static IEnumerable<KeyValuePair<string, JsonNode?>> Entries(ToolArgs a, string name) => a.Raw(name) switch
    {
        null => Enumerable.Empty<KeyValuePair<string, JsonNode?>>(),
        JsonObject o => o.ToList(),
        _ => throw new DialogException($"Argument '{name}' must be an object."),
    };

    private static double Number(JsonNode? value, string group, string id) =>
        value is JsonValue v && v.TryGetValue<double>(out var d) ? d : throw new DialogException($"{group}.{id} must be a number (standing value).");

    private static QuestState ParseQuestState(JsonNode? value, string id)
    {
        var text = value is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        return Array.IndexOf(QuestStates, text) switch
        {
            0 => Core.QuestState.NotStarted,
            1 => Core.QuestState.Active,
            2 => Core.QuestState.Completed,
            3 => Core.QuestState.Failed,
            _ => throw new DialogException($"Unknown quest state '{text}' for quest '{id}'. Use not_started, active, completed or failed."),
        };
    }
}
