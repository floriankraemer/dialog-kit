using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using DialogKit.Ai;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Tools around the AI character voice: show the persona prompt, generate a line and optionally write it into a node.</summary>
internal sealed class AiTools
{
    public const string NoProvider = "No AI provider configured (set DIALOGKIT_AI_PROVIDER)";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly SimulationSession _session;

    public AiTools(SimulationSession session) => _session = session;

    public IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("build_persona_prompt",
            "Returns the system prompt the AI gets for a character: persona, faction, standing tier and relevant quest states from the simulation context (dialog_sim_set_context), language and output rules.",
            ToolSchema.Object(new[] { "character" },
                ("character", ToolSchema.String("Id of the character.")),
                ("graph", ToolSchema.String("Dialog whose quests are mentioned. Default: the character's default dialog.")),
                ("locale", ToolSchema.String("Reply language. Default: the simulation locale."))),
            true, (a, ctx) => new JsonObject { ["prompt"] = BuildPrompt(a, ctx) });

        yield return DelegateTool.Define("ai_generate_line",
            "Asks the configured AI provider for one line in the character's voice. With apply_to the line is written into that line node's text or ai_line node's fallback. This calls the provider and can cost money.",
            ToolSchema.Object(new[] { "character", "instruction" },
                ("character", ToolSchema.String("Id of the character who speaks.")),
                ("instruction", ToolSchema.String("What the line should achieve, e.g. 'Greet the player and mention the missing caravan'.")),
                ("graph", ToolSchema.String("Dialog whose quests are mentioned. Default: the character's default dialog.")),
                ("locale", ToolSchema.String("Reply language. Default: the simulation locale.")),
                ("apply_to", ToolSchema.Object(new[] { "graph", "node" },
                    ("graph", ToolSchema.String("Dialog id.")),
                    ("node", ToolSchema.String("Id of a line or ai_line node."))).Described("Write the generated line into this node (its text, or its fallback for ai_line)."))),
            false, Generate);
    }

    private JsonNode? Generate(ToolArgs a, DialogToolContext ctx)
    {
        var ai = ctx.Ai ?? throw new DialogException(NoProvider);
        var instruction = a.Str("instruction");
        (string Graph, string Node)? target = a.OptObj("apply_to") is { } t ? CheckTarget(new ToolArgs(t), ctx) : null;

        var prompt = BuildPrompt(a, ctx);
        var request = new AiRequest(prompt, new[] { new AiMessage(AiRole.User, AiLineSynthesizer.BuildInstruction(instruction)) });
        var text = Complete(ai, request);

        var result = new JsonObject { ["text"] = text };
        if (target is { } apply)
        {
            var outcome = GraphEditPath.Run(ctx, apply.Graph, editor => editor.ReplaceNode(WithText(editor.Graph.FindNode(apply.Node)
                ?? throw new DialogException($"Node '{apply.Node}' no longer exists in graph '{apply.Graph}'."), text)));
            result["applied"] = new JsonObject { ["graph"] = apply.Graph, ["node"] = apply.Node, ["via"] = outcome.Via };
        }
        return result;
    }

    private static string Complete(IDialogAiProvider ai, AiRequest request)
    {
        using var cts = new CancellationTokenSource(Timeout);
        try
        {
            var response = Blocking.Run(() => ai.CompleteAsync(request, cts.Token));
            var line = AiLineSynthesizer.Clean(response.Text);
            return line.Length == 0 ? throw new DialogAiException("The AI returned an empty line.") : line;
        }
        catch (OperationCanceledException)
        {
            throw new DialogAiException($"The AI provider did not answer within {Timeout.TotalSeconds:0} seconds.");
        }
    }

    private static (string Graph, string Node) CheckTarget(ToolArgs apply, DialogToolContext ctx)
    {
        var graphId = apply.Str("graph");
        var nodeId = apply.Str("node");
        var node = ContentAccess.CurrentGraph(ctx, graphId).FindNode(nodeId)
            ?? throw new DialogException($"Node '{nodeId}' does not exist in graph '{graphId}'.");
        if (node is not (LineNode or AiLineNode))
            throw new DialogException($"Node '{nodeId}' is a {node.Kind} node. apply_to needs a line or ai_line node.");
        return (graphId, nodeId);
    }

    private static DialogNode WithText(DialogNode node, string text) => node switch
    {
        LineNode line => line with { Text = line.Text with { Fallback = text } },
        AiLineNode ai => ai with { Fallback = ai.Fallback with { Fallback = text } },
        _ => throw new DialogException($"Node '{node.Id}' cannot hold generated text."),
    };

    private string BuildPrompt(ToolArgs a, DialogToolContext ctx)
    {
        var db = ContentAccess.Load(ctx).Database;
        var characterId = a.Str("character");
        var character = db.GetCharacter(characterId) ?? throw new DialogException($"There is no character '{characterId}'.");
        var explicitGraph = a.OptStr("graph");
        var graph = explicitGraph is not null
            ? db.GetGraph(explicitGraph) ?? throw new DialogException($"Graph '{explicitGraph}' does not exist.")
            : character.DefaultDialogId is { } defaultId ? db.GetGraph(defaultId) : null;

        var store = new InMemoryStandingStore();
        foreach (var (id, value) in _session.Standing) store.SetCharacter(PreviewSimulator.PreviewPlayerId, id, value);
        foreach (var (id, value) in _session.FactionStanding) store.SetFaction(PreviewSimulator.PreviewPlayerId, id, value);
        var standing = new StandingService(store, new WeightedStandingPolicy(), StandingTiers.Default, db.GetFaction);
        var effective = standing.GetEffective(PreviewSimulator.PreviewPlayerId, character);
        var tier = standing.GetTier(effective);

        var questIds = (graph is null ? Array.Empty<string>() : RelevantQuestCollector.Collect(graph)).Concat(_session.Quests.Keys).Distinct();
        var quests = questIds
            .Select(id => new QuestContext(id, _session.Quests.TryGetValue(id, out var state) ? state : QuestState.NotStarted))
            .ToList();

        var faction = character.FactionId is null ? null : db.GetFaction(character.FactionId);
        var input = new PromptInput(
            ContentAccess.ReadableName(character.Name, character.Id),
            character.Persona,
            faction is null ? null : ContentAccess.ReadableName(faction.Name, faction.Id),
            effective,
            tier.Id,
            ContentAccess.ReadableName(tier.Name, tier.Id),
            quests,
            a.OptStr("locale") ?? _session.Locale,
            null);
        return new PersonaPromptBuilder().BuildSystemPrompt(input);
    }
}
