using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Tools that list, read, write and delete characters, factions and dialogs.</summary>
internal static class ContentTools
{
    private const string KindDescription = "Kind of content: character, faction or dialog.";

    public static IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("list_content",
            "Lists characters, factions and dialogs in the workspace with a short summary. Files that cannot be read are listed under 'problems'.",
            ToolSchema.Object(null, ("kind", ToolSchema.String("Only list this kind. Omit to list all.", "character", "faction", "dialog"))),
            true, (a, ctx) => List(a.OptStr("kind"), ctx));

        yield return Getter("get_character", "character", ContentKind.Character);
        yield return Upserter("upsert_character", "character", "Character JSON object: id, name, faction, tags, default_dialog, persona, attributes.", ContentKind.Character);
        yield return Getter("get_faction", "faction", ContentKind.Faction);
        yield return Upserter("upsert_faction", "faction", "Faction JSON object: id, name, relations, attributes.", ContentKind.Faction);
        yield return Getter("get_dialog", "dialog graph", ContentKind.Graph);
        yield return Upserter("upsert_dialog", "dialog", "Full dialog JSON object: id, character, entry, nodes, variables, layout. See docs/data-format.md.", ContentKind.Graph);

        yield return DelegateTool.Define("delete_content",
            "Deletes a character, faction or dialog file. It cannot be undone. Fails when the dialog is open in the editor with unsaved changes.",
            ToolSchema.Object(new[] { "kind", "id" },
                ("kind", ToolSchema.String(KindDescription, "character", "faction", "dialog")),
                ("id", ToolSchema.String("Id of the item."))),
            false, (a, ctx) =>
            {
                var kind = ContentAccess.ParseKind(a.Str("kind"));
                var id = a.Str("id");
                RejectDirtyEditor(ctx, kind, id);
                if (!ctx.Workspace.Delete(kind, id)) throw new DialogException($"There is no {Label(kind)} '{id}'.");
                return new JsonObject { ["deleted"] = true, ["kind"] = Label(kind), ["id"] = id };
            });
    }

    private static IDialogMcpTool Getter(string name, string noun, ContentKind kind) =>
        DelegateTool.Define(name, $"Returns the stored JSON of a {noun}.",
            ToolSchema.Object(new[] { "id" }, ("id", ToolSchema.String($"Id of the {noun}."))),
            true, (a, ctx) =>
            {
                var id = a.Str("id");
                var text = ctx.Workspace.Read(kind, id) ?? throw new DialogException($"There is no {Label(kind)} '{id}'.");
                return JsonNode.Parse(text);
            });

    private static IDialogMcpTool Upserter(string name, string argument, string argumentDescription, ContentKind kind) =>
        DelegateTool.Define(name, $"Creates or replaces a {Label(kind)} from JSON. The JSON is parsed and checked first; nothing is written when it cannot be parsed or a dialog has validation errors. Warnings are written and returned. Fails when the dialog is open in the editor with unsaved changes.",
            ToolSchema.Object(new[] { argument }, (argument, ToolSchema.FreeObject(argumentDescription))),
            false, (a, ctx) => Upsert(ctx, kind, a.Obj(argument)));

    private static JsonObject Upsert(DialogToolContext ctx, ContentKind kind, JsonObject json)
    {
        var text = json.ToJsonString();
        var s = ContentAccess.Serializer;
        string id;
        string canonical;
        DialogGraph? graph = null;
        switch (kind)
        {
            case ContentKind.Character:
                var character = s.ReadCharacter(text);
                id = character.Id;
                canonical = s.Write(character);
                break;
            case ContentKind.Faction:
                var faction = s.ReadFaction(text);
                id = faction.Id;
                canonical = s.Write(faction);
                break;
            default:
                graph = s.ReadGraph(text);
                id = graph.Id;
                canonical = s.Write(graph);
                break;
        }

        RejectDirtyEditor(ctx, kind, id);
        IReadOnlyList<ValidationIssue> issues = Array.Empty<ValidationIssue>();
        if (graph is not null)
        {
            issues = ContentAccess.ValidateGraph(ctx, graph);
            var errors = issues.Where(i => i.Severity == IssueSeverity.Error).ToList();
            if (errors.Count > 0)
                throw new DialogException($"Dialog '{id}' has {errors.Count} validation error(s); nothing was written. Issues: "
                    + new JsonArray(issues.Select(i => (JsonNode?)ContentAccess.IssueJson(i)).ToArray()).ToJsonString());
        }

        var created = ctx.Workspace.Read(kind, id) is null; // also validates the id before anything is written
        ctx.Workspace.Write(kind, id, canonical);
        var result = new JsonObject { ["id"] = id, ["created"] = created };
        if (graph is null) return result;

        ctx.Editor?.Refresh(id);
        result["issue_count"] = issues.Count;
        result["issues"] = new JsonArray(issues.Select(i => (JsonNode?)ContentAccess.IssueJson(i)).ToArray());
        return result;
    }

    /// <summary>An open editor with unsaved changes would later overwrite what we write, so refuse.</summary>
    private static void RejectDirtyEditor(DialogToolContext ctx, ContentKind kind, string id)
    {
        if (kind == ContentKind.Graph && ctx.Editor?.GetOpenEditor(id) is { IsDirty: true })
            throw new DialogException($"Dialog '{id}' has unsaved changes in the editor; save or use graph edit tools.");
    }

    private static JsonObject List(string? kindArg, DialogToolContext ctx)
    {
        ContentKind? only = kindArg is null ? null : ContentAccess.ParseKind(kindArg);
        var load = ContentAccess.Load(ctx);
        var db = load.Database;
        var result = new JsonObject();
        if (only is null or ContentKind.Character)
            result["characters"] = new JsonArray(db.Characters.Select(c => (JsonNode?)new JsonObject
            {
                ["id"] = c.Id,
                ["name"] = ContentAccess.ReadableName(c.Name, c.Id),
                ["faction"] = c.FactionId,
                ["default_dialog"] = c.DefaultDialogId,
            }).ToArray());
        if (only is null or ContentKind.Faction)
            result["factions"] = new JsonArray(db.Factions.Select(f => (JsonNode?)new JsonObject
            {
                ["id"] = f.Id,
                ["name"] = ContentAccess.ReadableName(f.Name, f.Id),
            }).ToArray());
        if (only is null or ContentKind.Graph)
            result["dialogs"] = new JsonArray(db.Graphs.Select(g => (JsonNode?)new JsonObject
            {
                ["id"] = g.Id,
                ["character"] = g.CharacterId,
                ["entry"] = g.EntryNodeId,
                ["node_count"] = g.Nodes.Count,
            }).ToArray());
        if (load.Issues.Count > 0)
            result["problems"] = new JsonArray(load.Issues.Select(i => (JsonNode?)ContentAccess.IssueJson(i)).ToArray());
        return result;
    }

    private static string Label(ContentKind kind) => kind == ContentKind.Graph ? "dialog" : kind.ToString().ToLowerInvariant();
}
