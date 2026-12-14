using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Localization;

namespace DialogKit.Mcp;

/// <summary>Tools around voice-over: coverage of audio files and the recording script. Thin wrappers over the Localization builders.</summary>
internal static class VoiceTools
{
    private const string PatternDescription = "Voice file pattern with {locale}, {key}, {speaker}, {graph}, {node}, {option}; res:// is the project root. Default res://voice/{locale}/{key}; .ogg, .wav and .mp3 are tried unless the pattern ends in an extension.";
    private const string DialogDescription = "Only this dialog. Default: all dialogs.";

    public static IEnumerable<IDialogMcpTool> Create()
    {
        yield return DelegateTool.Define("missing_voice",
            "Lists every voiced text (line text, ai_line fallback, choice prompt, option text) with key, speaker, graph, node and option, and the locales in which no audio file resolves. Needs a host that can check project files (stdio: DIALOGKIT_PROJECT_DIR). Per-node 'voice' overrides are honoured.",
            ToolSchema.Object(new[] { "locales" },
                ("locales", ToolSchema.Strings("Locales to check, e.g. [\"en\",\"de_AT\"]. A locale also tries its language part (de_AT then de) and the fallback locale.")),
                ("pattern", ToolSchema.String(PatternDescription)),
                ("fallback_locale", ToolSchema.String("Locale tried last when a file is missing in the checked one.")),
                ("dialog_id", ToolSchema.String(DialogDescription))),
            true, (a, ctx) => Missing(a, ctx));

        yield return DelegateTool.Define("export_voice_script",
            "Returns a recording script as CSV text (key,speaker,graph,node,option,text,voice_path) for one locale. The text is translated from the localization CSV (i18n/dialog.csv) when it exists, else the authored text. voice_path is the existing audio file, else where the recording belongs.",
            ToolSchema.Object(new[] { "locale" },
                ("locale", ToolSchema.String("Locale of the script, e.g. de.")),
                ("dialog_id", ToolSchema.String(DialogDescription)),
                ("pattern", ToolSchema.String(PatternDescription))),
            true, (a, ctx) => Export(a, ctx));
    }

    private static IReadOnlyList<VoicedText> Texts(ToolArgs a, DialogToolContext ctx)
    {
        var db = ContentAccess.Load(ctx).Database;
        var graphs = db.Graphs.ToList();
        if (a.OptStr("dialog_id") is { Length: > 0 } id)
        {
            graphs = graphs.Where(g => g.Id == id).ToList();
            if (graphs.Count == 0) throw new DialogException($"Dialog '{id}' does not exist.");
        }
        return VoicedTextCollector.Collect(graphs);
    }

    private static JsonObject Missing(ToolArgs a, DialogToolContext ctx)
    {
        var locales = a.Strings("locales").Where(l => l.Length > 0).Distinct().ToList();
        if (locales.Count == 0) throw new DialogException("Argument 'locales' needs at least one locale.");
        var files = ctx.ProjectFiles ?? throw new DialogException("This host cannot check project files. Set DIALOGKIT_PROJECT_DIR for the stdio server, or use the editor bridge.");
        var pattern = a.OptStr("pattern") is { Length: > 0 } p ? p : ConventionVoiceResolver.DefaultPattern;
        var texts = Texts(a, ctx);
        var missing = VoiceCoverage.Find(texts, locales, files.Exists, pattern, a.OptStr("fallback_locale") is { Length: > 0 } f ? f : null);

        var counts = new JsonObject();
        foreach (var l in locales) counts[l] = missing.Count(m => m.Locales.Contains(l));
        return new JsonObject
        {
            ["pattern"] = pattern,
            ["locales"] = ContentAccess.ToArray(locales),
            ["total"] = texts.Count,
            ["counts"] = counts,
            ["missing"] = new JsonArray(missing.Select(m => (JsonNode?)new JsonObject
            {
                ["key"] = m.Text.Key,
                ["speaker"] = m.Text.SpeakerId,
                ["graph"] = m.Text.GraphId,
                ["node"] = m.Text.NodeId,
                ["option"] = m.Text.OptionId,
                ["text"] = m.Text.Text,
                ["locales"] = ContentAccess.ToArray(m.Locales),
            }).ToArray()),
        };
    }

    private static JsonObject Export(ToolArgs a, DialogToolContext ctx)
    {
        var locale = a.Str("locale");
        var pattern = a.OptStr("pattern") is { Length: > 0 } p ? p : ConventionVoiceResolver.DefaultPattern;
        var texts = Texts(a, ctx);
        var csv = ctx.Workspace.ReadFile(LocalizationTools.DefaultPath);
        ILocalizer? localizer = csv is null ? null : new InMemoryLocalizer(CsvLocalizationReader.Read(csv));
        var script = VoiceScriptBuilder.Build(texts, locale, localizer, ctx.ProjectFiles is { } files ? files.Exists : null, pattern);
        return new JsonObject { ["locale"] = locale, ["count"] = texts.Count, ["translated"] = localizer is not null, ["csv"] = script };
    }
}
