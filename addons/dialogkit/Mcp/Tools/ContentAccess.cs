using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Shared reading helpers for the tool groups: loading content, resolving kinds, rendering issues.</summary>
internal static class ContentAccess
{
    public static readonly DialogJsonSerializer Serializer = new();

    /// <summary>Maps the tool argument value ("character", "faction", "dialog" or "graph") to a kind.</summary>
    public static ContentKind ParseKind(string value) => value.Trim().ToLowerInvariant() switch
    {
        "character" => ContentKind.Character,
        "faction" => ContentKind.Faction,
        "dialog" or "graph" => ContentKind.Graph,
        _ => throw new DialogException($"Unknown kind '{value}'. Use character, faction or dialog."),
    };

    /// <summary>
    /// Loads the workspace. Graphs that are open in the editor are replaced by the editor's current state, so tools see
    /// unsaved edits.
    /// </summary>
    public static LoadResult Load(DialogToolContext ctx)
    {
        var load = WorkspaceContent.Load(ctx.Workspace, Serializer);
        if (ctx.Editor is { } editor)
            foreach (var id in load.Database.Graphs.Select(g => g.Id).ToList())
                if (editor.GetOpenEditor(id) is { } live) load.Database.AddOrReplace(live.Graph);
        return load;
    }

    /// <summary>The graph as it is now: the open editor's state, else the stored file.</summary>
    /// <exception cref="DialogException">The graph does not exist or cannot be read.</exception>
    public static DialogGraph CurrentGraph(DialogToolContext ctx, string graphId)
    {
        if (ctx.Editor?.GetOpenEditor(graphId) is { } live) return live.Graph;
        var text = ctx.Workspace.Read(ContentKind.Graph, graphId) ?? throw new DialogException($"Graph '{graphId}' does not exist.");
        return Serializer.ReadGraph(text);
    }

    /// <summary>Validates one graph against the whole workspace (with live editor state).</summary>
    public static IReadOnlyList<ValidationIssue> ValidateGraph(DialogToolContext ctx, DialogGraph graph)
    {
        var db = Load(ctx).Database;
        db.AddOrReplace(graph);
        return new DialogValidator().ValidateGraph(graph, db, ctx.Registry);
    }

    public static JsonObject IssueJson(ValidationIssue issue)
    {
        var json = new JsonObject
        {
            ["severity"] = issue.Severity.ToString().ToLowerInvariant(),
            ["code"] = issue.Code,
            ["message"] = issue.Message,
        };
        if (issue.GraphId is not null) json["graph"] = issue.GraphId;
        if (issue.NodeId is not null) json["node"] = issue.NodeId;
        if (issue.OptionId is not null) json["option"] = issue.OptionId;
        if (issue.CharacterId is not null) json["character"] = issue.CharacterId;
        if (issue.FactionId is not null) json["faction"] = issue.FactionId;
        return json;
    }

    /// <summary>Counts for the result of a tool: total, errors.</summary>
    public static (int Total, int Errors) Count(IReadOnlyList<ValidationIssue> issues) =>
        (issues.Count, issues.Count(i => i.Severity == IssueSeverity.Error));

    public static JsonArray ToArray(IEnumerable<string> values) => new(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());

    public static string ReadableName(LocalizedText text, string fallback) => text.Fallback.Length > 0 ? text.Fallback : fallback;
}
