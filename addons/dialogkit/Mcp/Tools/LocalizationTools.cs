using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Localization;
using DialogKit.Serialization;

namespace DialogKit.Mcp;

/// <summary>Tools that extract translatable text into Godot translation CSV and report missing translations.</summary>
internal static class LocalizationTools
{
    public const string DefaultPath = "i18n/dialog.csv";
    private const string PathDescription = "CSV file below the content root, '/' separated, ending in .csv. Default i18n/dialog.csv.";

    public static IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("export_localization",
            "Gives every text a localization key (written back into the dialogs, characters and factions) and merges all keyed texts into a Godot translation CSV. Existing translations are kept; keys no longer used stay in the file and are reported as obsolete.",
            ToolSchema.Object(null,
                ("path", ToolSchema.String(PathDescription)),
                ("source_locale", ToolSchema.String("Locale of the authored texts; the first CSV column. Default en.")),
                ("locales", ToolSchema.Strings("Translation locales to have columns for, e.g. [\"de\",\"fr\"]."))),
            false, (a, ctx) => Export(a.OptStr("path") ?? DefaultPath, a.OptStr("source_locale") ?? "en", a.Strings("locales"), ctx));

        yield return DelegateTool.Define("missing_translations",
            "Lists the keys that have no translation in the CSV, per locale. Texts without a key are not covered; run dialog_export_localization first.",
            ToolSchema.Object(null,
                ("locales", ToolSchema.Strings("Locales to check. Default: all CSV columns except the first (the source locale).")),
                ("path", ToolSchema.String(PathDescription))),
            true, (a, ctx) => Missing(a.OptStr("path") ?? DefaultPath, a.Strings("locales"), ctx));
    }

    private static JsonObject Export(string path, string sourceLocale, IReadOnlyList<string> locales, DialogToolContext ctx)
    {
        var existingCsv = ctx.Workspace.ReadFile(path); // also rejects bad paths before anything is changed
        var s = ContentAccess.Serializer;
        var db = ContentAccess.Load(ctx).Database;

        var graphsUpdated = new List<string>();
        var graphs = new List<DialogGraph>();
        foreach (var graph in db.Graphs.ToList())
        {
            var assigned = LocalizationKeyAssigner.Assign(graph);
            var changed = assigned.Nodes.Where(n => Differs(graph.FindNode(n.Id)!, n)).ToList();
            if (changed.Count > 0)
            {
                GraphEditPath.Run(ctx, graph.Id, editor => editor.Batch("Assign localization keys", batch =>
                {
                    foreach (var node in changed) batch.ReplaceNode(node);
                }));
                graphsUpdated.Add(graph.Id);
            }
            graphs.Add(assigned);
        }

        var characters = new List<CharacterDef>();
        var charactersUpdated = new List<string>();
        foreach (var character in db.Characters)
        {
            var assigned = LocalizationKeyAssigner.Assign(character);
            if (s.Write(assigned) != s.Write(character))
            {
                ctx.Workspace.Write(ContentKind.Character, character.Id, s.Write(assigned));
                charactersUpdated.Add(character.Id);
            }
            characters.Add(assigned);
        }

        var factions = new List<FactionDef>();
        var factionsUpdated = new List<string>();
        foreach (var faction in db.Factions)
        {
            var assigned = LocalizationKeyAssigner.Assign(faction);
            if (s.Write(assigned) != s.Write(faction))
            {
                ctx.Workspace.Write(ContentKind.Faction, faction.Id, s.Write(assigned));
                factionsUpdated.Add(faction.Id);
            }
            factions.Add(assigned);
        }

        var collection = LocalizationEntryCollector.Collect(graphs, characters, factions);
        var existing = existingCsv is null ? Empty() : CsvLocalizationReader.Read(existingCsv);
        var merge = LocalizationExporter.Merge(existing, collection.Entries, sourceLocale, locales);
        ctx.Workspace.WriteFile(path, CsvLocalizationWriter.Write(merge.Table));

        return new JsonObject
        {
            ["path"] = path,
            ["source_locale"] = sourceLocale,
            ["locales"] = ContentAccess.ToArray(merge.Table.Locales),
            ["entry_count"] = collection.Entries.Count,
            ["added"] = ContentAccess.ToArray(merge.Added),
            ["obsolete"] = ContentAccess.ToArray(merge.Obsolete),
            ["conflicts"] = new JsonArray(collection.Conflicts.Select(c => (JsonNode?)new JsonObject
            {
                ["key"] = c.Key,
                ["texts"] = ContentAccess.ToArray(c.Occurrences.Select(o => o.SourceText).Distinct()),
            }).ToArray()),
            ["graphs_updated"] = ContentAccess.ToArray(graphsUpdated),
            ["characters_updated"] = ContentAccess.ToArray(charactersUpdated),
            ["factions_updated"] = ContentAccess.ToArray(factionsUpdated),
        };
    }

    private static JsonObject Missing(string path, IReadOnlyList<string> locales, DialogToolContext ctx)
    {
        var csv = ctx.Workspace.ReadFile(path);
        var table = csv is null ? null : CsvLocalizationReader.Read(csv);
        if (locales.Count == 0)
        {
            if (table is null)
                throw new DialogException($"The translation table '{path}' is missing. Run dialog_export_localization first, or pass locales.");
            locales = table.Locales.Skip(1).ToList();
        }

        var db = ContentAccess.Load(ctx).Database;
        var entries = LocalizationEntryCollector.Collect(db.Graphs, db.Characters, db.Factions).Entries;
        var missing = MissingTranslations.Find(entries, new InMemoryLocalizer(table ?? Empty()), locales);

        var byLocale = new JsonObject();
        var counts = new JsonObject();
        foreach (var locale in locales.Distinct())
        {
            var keys = missing.Where(m => m.Locale == locale).Select(m => m.Key).ToList();
            byLocale[locale] = ContentAccess.ToArray(keys);
            counts[locale] = keys.Count;
        }
        return new JsonObject { ["path"] = path, ["missing"] = byLocale, ["counts"] = counts };
    }

    private static bool Differs(DialogNode before, DialogNode after) =>
        DialogJsonFragments.WriteNode(before).ToJsonString() != DialogJsonFragments.WriteNode(after).ToJsonString();

    private static LocalizationTable Empty() => new(new List<string>(), new Dictionary<string, IReadOnlyDictionary<string, string>>());
}
