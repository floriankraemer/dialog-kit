using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>
/// Graph editing tools. Every tool runs one <see cref="GraphEditor"/> operation through <see cref="GraphEditPath"/>,
/// so edits reach an open editor live and are one undo step, or are written to the workspace when the graph is closed.
/// </summary>
internal static class GraphEditTools
{
    private const string GraphArg = "Id of the dialog graph to edit.";
    private const string NodeFormat = "Node JSON as in the dialog file format (see docs/data-format.md). Text fields accept a plain string or {\"key\",\"text\"}. Voice-over: line and ai_line take \"voice\", choice takes \"prompt_voice\" (explicit audio path, may contain {locale}; otherwise resolved from the text key).";

    public static IEnumerable<IDialogMcpTool> Create()
    {
        yield return Define("add_node",
            "Adds a node to a dialog. Optionally fills its fields from a JSON fragment. The first node of an empty graph becomes the entry.",
            ToolSchema.Object(new[] { "graph", "type" },
                ("graph", ToolSchema.String(GraphArg)),
                ("type", ToolSchema.String("Node kind.", NodeKinds.All.ToArray())),
                ("id", ToolSchema.String("Node id. Generated like line_1 when omitted.")),
                ("handler", ToolSchema.String("Handler id of a registered node handler. Required for type custom.")),
                ("node", ToolSchema.FreeObject(NodeFormat + " 'type' and 'id' are set by the other arguments.")),
                ("position", ToolSchema.Object(null, ("x", ToolSchema.Number("Horizontal editor position.")), ("y", ToolSchema.Number("Vertical editor position."))).Described("Editor position of the new node. Default: right of the selected or last node."))),
            AddNode);

        yield return Define("update_node",
            "Changes fields of a node. The fragment is merged over the current node: given keys replace the old values, null removes a key, other keys stay. The node type cannot change.",
            ToolSchema.Object(new[] { "graph", "node" },
                ("graph", ToolSchema.String(GraphArg)),
                ("node", ToolSchema.FreeObject(NodeFormat + " 'id' is required and selects the node."))),
            UpdateNode);

        yield return Define("remove_node",
            "Removes a node and clears every connection that pointed to it. The entry node cannot be removed unless it is the last node.",
            ToolSchema.Object(new[] { "graph", "id" },
                ("graph", ToolSchema.String(GraphArg)),
                ("id", ToolSchema.String("Id of the node to remove."))),
            (a, e) =>
            {
                var id = a.Str("id");
                e.RemoveNode(id);
                return new JsonObject { ["removed"] = id };
            });

        yield return Define("rename_node",
            "Changes a node id and every reference to it (connections, jumps, layout, entry).",
            ToolSchema.Object(new[] { "graph", "id", "new_id" },
                ("graph", ToolSchema.String(GraphArg)),
                ("id", ToolSchema.String("Current node id.")),
                ("new_id", ToolSchema.String("New node id. Must not exist yet."))),
            (a, e) =>
            {
                e.RenameNode(a.Str("id"), a.Str("new_id"));
                return null;
            });

        yield return Define("connect",
            "Connects an output port of a node to a target node, or disconnects it when 'to' is null. Ports: next, option:<option id>, route:<index>, default, jump. Use dialog_describe_graph to see ports.",
            ToolSchema.Object(new[] { "graph", "from", "port" },
                ("graph", ToolSchema.String(GraphArg)),
                ("from", ToolSchema.String("Id of the source node.")),
                ("port", ToolSchema.String("Output port id of the source node.")),
                ("to", ToolSchema.NullableString("Id of the target node, or null to disconnect."))),
            (a, e) =>
            {
                e.Connect(a.Str("from"), a.Str("port"), a.OptStr("to"));
                return null;
            });

        yield return Define("add_option",
            "Adds an option to a choice node. Without an id one is generated (opt_1, ...). Option ids are unique within the graph.",
            ToolSchema.Object(new[] { "graph", "choice" },
                ("graph", ToolSchema.String(GraphArg)),
                ("choice", ToolSchema.String("Id of the choice node.")),
                ("option", ToolSchema.FreeObject("Option JSON: id, text, voice (audio path override, may contain {locale}), if, visibility, disabled_reason, effects, events, to, once."))),
            (a, e) =>
            {
                var option = a.OptObj("option");
                var added = e.AddOption(a.Str("choice"), option is null ? null : DialogJsonFragments.ReadOption(WithId(option)));
                return new JsonObject { ["option_id"] = added };
            });

        yield return Define("update_option",
            "Changes fields of an option. The fragment is merged over the current option (null removes a key).",
            ToolSchema.Object(new[] { "graph", "choice", "option" },
                ("graph", ToolSchema.String(GraphArg)),
                ("choice", ToolSchema.String("Id of the choice node.")),
                ("option", ToolSchema.FreeObject("Option JSON. 'id' is required and selects the option."))),
            UpdateOption);

        yield return Define("remove_option",
            "Removes an option from a choice node.",
            ToolSchema.Object(new[] { "graph", "choice", "option_id" },
                ("graph", ToolSchema.String(GraphArg)),
                ("choice", ToolSchema.String("Id of the choice node.")),
                ("option_id", ToolSchema.String("Id of the option to remove."))),
            (a, e) =>
            {
                var id = a.Str("option_id");
                e.RemoveOption(a.Str("choice"), id);
                return new JsonObject { ["removed"] = id };
            });

        yield return Define("set_entry",
            "Makes a node the one the dialog starts at.",
            ToolSchema.Object(new[] { "graph", "id" },
                ("graph", ToolSchema.String(GraphArg)),
                ("id", ToolSchema.String("Id of the new entry node."))),
            (a, e) =>
            {
                e.SetEntry(a.Str("id"));
                return null;
            });

        yield return Define("auto_layout",
            "Arranges all nodes in columns by distance from the entry node.",
            ToolSchema.Object(new[] { "graph" },
                ("graph", ToolSchema.String(GraphArg)),
                ("column_width", ToolSchema.Number("Distance between columns. Default 320.")),
                ("row_height", ToolSchema.Number("Distance between rows. Default 180."))),
            (a, e) =>
            {
                e.AutoLayout((float)(a.OptDouble("column_width") ?? GraphEditor.DefaultColumnWidth), (float)(a.OptDouble("row_height") ?? 180));
                return null;
            });
    }

    private static IDialogMcpTool Define(string name, string description, JsonObject schema, Func<ToolArgs, GraphEditor, JsonObject?> body) =>
        DelegateTool.Define(name, description, schema, false, (args, ctx) =>
        {
            var graph = args.Str("graph");
            JsonObject? extra = null;
            var outcome = GraphEditPath.Run(ctx, graph, editor => extra = body(args, editor));
            return GraphEditPath.Result(ctx, graph, outcome, extra);
        });

    private static JsonObject? AddNode(ToolArgs a, GraphEditor editor)
    {
        var kind = a.Str("type");
        var fragment = a.OptObj("node");
        var handler = a.OptStr("handler") ?? fragment?["handler"]?.GetValue<string>();
        var id = a.OptStr("id");
        NodePosition? position = null;
        if (a.OptObj("position") is { } p)
            position = new NodePosition((float)(Number(p, "x") ?? 0), (float)(Number(p, "y") ?? 0));

        var nodeId = "";
        editor.Batch($"Add {kind} node", batch =>
        {
            nodeId = batch.AddNode(kind, id, position, handler);
            if (fragment is null) return;
            fragment["type"] = kind;
            fragment["id"] = nodeId;
            batch.ReplaceNode(DialogJsonFragments.ReadNode(fragment));
        });
        return new JsonObject { ["id"] = nodeId };
    }

    private static JsonObject? UpdateNode(ToolArgs a, GraphEditor editor)
    {
        var fragment = a.Obj("node");
        var id = fragment["id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(id)) throw new DialogException("The node fragment needs an 'id'.");
        var existing = editor.Graph.FindNode(id) ?? throw new DialogException($"Node '{id}' does not exist in graph '{editor.Graph.Id}'.");
        if (fragment["type"] is JsonValue t && t.TryGetValue<string>(out var type) && type != existing.Kind)
            throw new DialogException($"The type of node '{id}' cannot change from {existing.Kind} to {type}. Remove the node and add a new one.");
        editor.ReplaceNode(DialogJsonFragments.ReadNode(Merge(DialogJsonFragments.WriteNode(existing), fragment)));
        return null;
    }

    private static JsonObject? UpdateOption(ToolArgs a, GraphEditor editor)
    {
        var choiceId = a.Str("choice");
        var fragment = a.Obj("option");
        var id = fragment["id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(id)) throw new DialogException("The option fragment needs an 'id'.");
        var choice = editor.Graph.FindNode(choiceId) as ChoiceNode ?? throw new DialogException($"Node '{choiceId}' is not a choice node.");
        var existing = choice.Options.FirstOrDefault(o => o.Id == id) ?? throw new DialogException($"Choice '{choiceId}' has no option '{id}'.");
        editor.ReplaceOption(choiceId, DialogJsonFragments.ReadOption(Merge(DialogJsonFragments.WriteOption(existing), fragment)));
        return null;
    }

    /// <summary>Copies the members of <paramref name="patch"/> over <paramref name="target"/>; null values remove members.</summary>
    private static JsonObject Merge(JsonObject target, JsonObject patch)
    {
        foreach (var (key, value) in patch.ToList())
        {
            if (value is null) target.Remove(key);
            else target[key] = value.DeepClone();
        }
        return target;
    }

    private static JsonObject WithId(JsonObject option)
    {
        if (option["id"] is null) option["id"] = "";
        return option;
    }

    private static double? Number(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
}
