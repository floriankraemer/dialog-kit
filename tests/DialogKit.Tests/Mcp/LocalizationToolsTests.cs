using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Localization;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class LocalizationToolsTests
{
    private static InMemoryWorkspace Unkeyed()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "plain", McpKit.Serializer.Write(new DialogGraph
        {
            Id = "plain", EntryNodeId = "a",
            Nodes = new DialogNode[] { new LineNode { Id = "a", Text = new LocalizedText("", "Plain line") } },
        }));
        return ws;
    }

    [Fact]
    public void ExportAssignsKeysWritesThemBackAndCreatesCsv()
    {
        var ws = Unkeyed();
        var data = McpKit.Ok(McpKit.Host(ws), "dialog_export_localization", "{\"locales\":[\"de\"]}");
        Assert.Equal("i18n/dialog.csv", (string)data["path"]!);
        var addedKeys = ((JsonArray)data["added"]!).Select(n => (string)n!).ToList();
        Assert.Contains(LocalizationKeys.Line("plain", "a"), addedKeys);
        Assert.Contains(LocalizationKeys.Character("npc"), addedKeys);
        Assert.Contains("plain", ((JsonArray)data["graphs_updated"]!).Select(n => (string)n!));

        var line = (LineNode)McpKit.ReadGraph(ws, "plain").FindNode("a")!;
        Assert.Equal(LocalizationKeys.Line("plain", "a"), line.Text.Key);

        var table = CsvLocalizationReader.Read(ws.ReadFile("i18n/dialog.csv")!);
        Assert.Equal(new[] { "en", "de" }, table.Locales);
        Assert.Equal("Plain line", table.Find("en", LocalizationKeys.Line("plain", "a")));
        Assert.Equal("", table.Find("de", LocalizationKeys.Line("plain", "a")));
        Assert.Equal("Npc", table.Find("en", LocalizationKeys.Character("npc")));
    }

    [Fact]
    public void ExportMergesWithExistingTranslationsAndReportsObsoleteKeys()
    {
        var ws = Unkeyed();
        var host = McpKit.Host(ws);
        McpKit.Ok(host, "dialog_export_localization", "{\"locales\":[\"de\"]}");
        var key = LocalizationKeys.Line("plain", "a");
        var csv = ws.ReadFile("i18n/dialog.csv")!.Replace(key + ",Plain line,", key + ",Plain line,Einfach");
        ws.WriteFile("i18n/dialog.csv", csv + "old.key,Gone,Weg\n");

        var data = McpKit.Ok(host, "dialog_export_localization", "{\"locales\":[\"de\"]}");
        Assert.Empty((JsonArray)data["added"]!);
        Assert.Contains("old.key", ((JsonArray)data["obsolete"]!).Select(n => (string)n!));
        var table = CsvLocalizationReader.Read(ws.ReadFile("i18n/dialog.csv")!);
        Assert.Equal("Einfach", table.Find("de", key));
        Assert.Equal("Weg", table.Find("de", "old.key"));
    }

    [Fact]
    public void ExportHonoursPathAndSourceLocaleAndDoesNotRewriteCleanGraphs()
    {
        var ws = Unkeyed();
        var host = McpKit.Host(ws);
        var first = McpKit.Ok(host, "dialog_export_localization", "{\"path\":\"loc/out.csv\",\"source_locale\":\"fr\"}");
        Assert.Equal("loc/out.csv", (string)first["path"]!);
        Assert.Equal("fr", CsvLocalizationReader.Read(ws.ReadFile("loc/out.csv")!).Locales[0]);
        var second = McpKit.Ok(host, "dialog_export_localization", "{\"path\":\"loc/out.csv\",\"source_locale\":\"fr\"}");
        Assert.Empty((JsonArray)second["graphs_updated"]!);
    }

    [Fact]
    public void ExportRoutesKeyAssignmentThroughOpenEditors()
    {
        var ws = Unkeyed();
        var editor = new FakeEditorSurface();
        var live = new DialogKit.Authoring.GraphEditor(McpKit.ReadGraph(ws, "plain"));
        editor.Open_["plain"] = live;
        McpKit.Ok(McpKit.Host(ws, editor), "dialog_export_localization");
        Assert.Equal(LocalizationKeys.Line("plain", "a"), ((LineNode)live.Graph.FindNode("a")!).Text.Key);
        Assert.Contains("plain", editor.Saved);
        Assert.Single(ws.ReadFile("i18n/dialog.csv")!.Split('\n'), l => l.StartsWith(LocalizationKeys.Line("plain", "a")));
    }

    [Fact]
    public void ExportRejectsBadPaths()
    {
        var host = McpKit.Host(Unkeyed());
        Assert.NotEmpty(McpKit.Fail(host, "dialog_export_localization", "{\"path\":\"../out.csv\"}"));
        Assert.NotEmpty(McpKit.Fail(host, "dialog_export_localization", "{\"path\":\"out.txt\"}"));
    }

    [Fact]
    public void MissingTranslationsListsKeysPerLocale()
    {
        var ws = Unkeyed();
        var host = McpKit.Host(ws);
        McpKit.Ok(host, "dialog_export_localization", "{\"locales\":[\"de\"]}");
        var key = LocalizationKeys.Line("plain", "a");
        ws.WriteFile("i18n/dialog.csv", ws.ReadFile("i18n/dialog.csv")!.Replace(key + ",Plain line,", key + ",Plain line,Einfach"));

        var data = McpKit.Ok(host, "dialog_missing_translations", "{\"locales\":[\"de\",\"fr\"]}");
        var de = ((JsonArray)data["missing"]!["de"]!).Select(n => (string)n!).ToList();
        Assert.DoesNotContain(key, de);
        Assert.NotEmpty(de);
        Assert.Contains(key, ((JsonArray)data["missing"]!["fr"]!).Select(n => (string)n!));
        Assert.Equal(de.Count, (int)data["counts"]!["de"]!);
    }

    [Fact]
    public void MissingTranslationsDefaultsToCsvLocalesWithoutSourceAndReportsUnkeyedTexts()
    {
        var ws = Unkeyed();
        var host = McpKit.Host(ws);
        McpKit.Ok(host, "dialog_export_localization", "{\"locales\":[\"de\"]}");
        var data = McpKit.Ok(host, "dialog_missing_translations");
        Assert.Equal(new[] { "de" }, ((JsonObject)data["missing"]!).Select(kv => kv.Key));
        Assert.Contains("missing", McpKit.Fail(McpKit.Host(Unkeyed()), "dialog_missing_translations"), System.StringComparison.OrdinalIgnoreCase);
    }
}
