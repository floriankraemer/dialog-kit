using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Tools that describe what can be authored (handler types) and what exists (validation, graph overview).</summary>
internal static class IntrospectionTools
{
    public static IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("list_condition_types",
            "Lists the condition handlers (for 'if' fields) with description and parameter JSON schema, including those from extensions.",
            ToolSchema.Object(null), true,
            (_, ctx) => Types(ctx.Registry.Conditions.Cast<IHandlerInfo>()));

        yield return DelegateTool.Define("list_effect_types",
            "Lists the effect handlers (for 'effects' fields) with description and parameter JSON schema, including those from extensions.",
            ToolSchema.Object(null), true,
            (_, ctx) => Types(ctx.Registry.Effects.Cast<IHandlerInfo>()));

        yield return DelegateTool.Define("list_node_types",
            "Lists the node types of dialog graphs with description and JSON schema: the built-in kinds and the custom node handlers.",
            ToolSchema.Object(null), true, (_, ctx) => NodeTypes(ctx));

        yield return DelegateTool.Define("validate",
            "Runs the validator on one dialog or on all content and returns the issues (dangling targets, unknown handlers, parse errors ...).",
            ToolSchema.Object(null, ("graph", ToolSchema.String("Id of a dialog to check. Omit to check everything."))),
            true, (a, ctx) => Validate(a.OptStr("graph"), ctx));

        yield return DelegateTool.Define("describe_graph",
            "Compact overview of a dialog: every node with a one-line summary and its output ports, plus all connections. Reflects unsaved edits of an open editor.",
            ToolSchema.Object(new[] { "graph" }, ("graph", ToolSchema.String("Id of the dialog."))),
            true, (a, ctx) => Describe(a.Str("graph"), ctx));
    }

    private static JsonObject Types(IEnumerable<IHandlerInfo> handlers) => new()
    {
        ["types"] = new JsonArray(handlers.OrderBy(h => h.Type, System.StringComparer.Ordinal).Select(h => (JsonNode?)Entry(h.Type, h.Description, h.Schema)).ToArray()),
    };

    private static JsonObject Entry(string type, string description, ParamSchema schema) => new()
    {
        ["type"] = type,
        ["description"] = description,
        ["schema"] = ParamSchemaJson.ToJsonSchema(schema),
    };

    private static JsonObject NodeTypes(DialogToolContext ctx)
    {
        var types = new JsonArray();
        foreach (var e in NodeTypeCatalog.BuiltIns)
        {
            var entry = Entry(e.Type, e.Description, e.Schema);
            entry["kind"] = "builtin";
            types.Add(entry);
        }
        foreach (var h in ctx.Registry.NodeHandlers.OrderBy(h => h.Type, System.StringComparer.Ordinal))
        {
            var entry = Entry(h.Type, h.Description, h.Schema);
            entry["kind"] = "custom";
            entry["usage"] = $"{{\"type\":\"custom\",\"handler\":\"{h.Type}\",\"params\":{{...}},\"next\":\"<node id>\"}}";
            types.Add(entry);
        }
        return new JsonObject { ["types"] = types };
    }

    private static JsonObject Validate(string? graphId, DialogToolContext ctx)
    {
        IReadOnlyList<ValidationIssue> issues;
        if (graphId is null)
        {
            var load = ContentAccess.Load(ctx);
            issues = load.Issues.Concat(new DialogValidator().ValidateAll(load.Database, ctx.Registry)).ToList();
        }
        else
        {
            issues = ContentAccess.ValidateGraph(ctx, ContentAccess.CurrentGraph(ctx, graphId));
        }
        var errors = issues.Count(i => i.Severity == IssueSeverity.Error);
        return new JsonObject
        {
            ["issue_count"] = issues.Count,
            ["error_count"] = errors,
            ["warning_count"] = issues.Count(i => i.Severity == IssueSeverity.Warning),
            ["issues"] = new JsonArray(issues.Select(i => (JsonNode?)ContentAccess.IssueJson(i)).ToArray()),
        };
    }

    private static JsonObject Describe(string graphId, DialogToolContext ctx)
    {
        var graph = ContentAccess.CurrentGraph(ctx, graphId);
        var nodes = new JsonArray();
        foreach (var node in graph.Nodes)
        {
            var entry = new JsonObject
            {
                ["id"] = node.Id,
                ["type"] = node.Kind,
                ["summary"] = NodeSummary.Describe(node),
            };
            if (node.Comment.Length > 0) entry["comment"] = node.Comment;
            if (graph.Layout.TryGetValue(node.Id, out var p)) entry["position"] = new JsonObject { ["x"] = p.X, ["y"] = p.Y };
            entry["ports"] = new JsonArray(GraphPorts.OutputsOf(node, graph.Id)
                .Select(port => (JsonNode?)new JsonObject { ["port"] = port.PortId, ["label"] = port.Label, ["target"] = port.Target }).ToArray());
            nodes.Add(entry);
        }
        var connections = GraphPorts.Connections(graph)
            .Select(c => (JsonNode?)new JsonObject { ["from"] = c.From, ["port"] = c.Port, ["to"] = c.To }).ToArray();
        return new JsonObject
        {
            ["id"] = graph.Id,
            ["character"] = graph.CharacterId,
            ["entry"] = graph.EntryNodeId,
            ["nodes"] = nodes,
            ["connections"] = new JsonArray(connections),
            ["issue_count"] = ContentAccess.ValidateGraph(ctx, graph).Count,
        };
    }
}
