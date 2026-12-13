using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>What a graph edit produced: the new graph, the nodes it touched and which route it took.</summary>
internal sealed record GraphEditOutcome(DialogGraph Graph, IReadOnlyList<string> Affected, string Via);

/// <summary>
/// The one way MCP tools change graphs. When the graph is open in the editor the operation runs on the live
/// <see cref="GraphEditor"/> (visible and undoable there) and the editor saves it. Otherwise the graph is loaded from the
/// workspace, edited with a fresh <see cref="GraphEditor"/> and written back. A failing operation changes nothing.
/// </summary>
internal static class GraphEditPath
{
    public const string ViaEditor = "editor";
    public const string ViaWorkspace = "workspace";

    public static GraphEditOutcome Run(DialogToolContext ctx, string graphId, Action<GraphEditor> edit)
    {
        var live = ctx.Editor?.GetOpenEditor(graphId);
        var editor = live ?? new GraphEditor(ContentAccess.CurrentGraph(ctx, graphId));
        var affected = new List<string>();
        void OnChanged(GraphChange change) => affected.AddRange(change.AffectedNodeIds);

        editor.Changed += OnChanged;
        try
        {
            edit(editor);
        }
        finally
        {
            editor.Changed -= OnChanged;
        }

        if (live is not null) ctx.Editor!.Save(graphId);
        else ctx.Workspace.Write(ContentKind.Graph, graphId, ContentAccess.Serializer.Write(editor.Graph));
        return new GraphEditOutcome(editor.Graph, affected.Distinct().ToList(), live is not null ? ViaEditor : ViaWorkspace);
    }

    /// <summary>
    /// The standard tool result of an edit: <c>graph</c>, <c>via</c>, <c>changed</c> (JSON of the touched nodes that still
    /// exist), <c>issue_count</c> and <c>error_count</c>, plus the members of <paramref name="extra"/>.
    /// </summary>
    public static JsonObject Result(DialogToolContext ctx, string graphId, GraphEditOutcome outcome, JsonObject? extra = null)
    {
        var changed = outcome.Affected
            .Select(id => outcome.Graph.FindNode(id))
            .OfType<DialogNode>()
            .Select(n => (JsonNode?)DialogJsonFragments.WriteNode(n))
            .ToArray();
        var (total, errors) = ContentAccess.Count(ContentAccess.ValidateGraph(ctx, outcome.Graph));
        var json = new JsonObject
        {
            ["graph"] = graphId,
            ["via"] = outcome.Via,
            ["changed"] = new JsonArray(changed),
            ["issue_count"] = total,
            ["error_count"] = errors,
        };
        if (extra is not null)
            foreach (var (key, value) in extra.ToList())
            {
                extra.Remove(key);
                json[key] = value;
            }
        return json;
    }
}
