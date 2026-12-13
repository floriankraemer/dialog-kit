using System.Collections.Generic;
using System.Linq;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class LocalizationExporterTests
{
    private static LocalizationTable Existing() => new(
        new[] { "en", "de" },
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en"] = new Dictionary<string, string> { ["old.en"] = "Old source", ["kept"] = "Kept en", ["gone"] = "Gone en" },
            ["de"] = new Dictionary<string, string> { ["old.en"] = "Alt Quelle", ["kept"] = "Behalten", ["gone"] = "Weg" },
        });

    private static LocalizationEntry Entry(string key, string text) => new(key, text, "graph g, node n");

    [Fact]
    public void AddsNewKeysAndReportsThemAsAdded()
    {
        var result = LocalizationExporter.Merge(Existing(), new[] { Entry("new.key", "Brand new") }, "en", new[] { "de" });

        Assert.Equal(new[] { "new.key" }, result.Added);
        Assert.Equal("Brand new", result.Table.Find("en", "new.key"));
        Assert.Equal("", result.Table.Find("de", "new.key"));
    }

    [Fact]
    public void SourceLocaleIsOverwrittenWithSourceText()
    {
        var result = LocalizationExporter.Merge(Existing(), new[] { Entry("old.en", "Fresh source") }, "en", new[] { "de" });

        Assert.Equal("Fresh source", result.Table.Find("en", "old.en"));
        Assert.Equal("Alt Quelle", result.Table.Find("de", "old.en"));
        Assert.Empty(result.Added);
    }

    [Fact]
    public void KeepsExistingTranslationsOfOtherLocales()
    {
        var result = LocalizationExporter.Merge(Existing(), new[] { Entry("kept", "Kept en") }, "en", new[] { "de", "fr" });

        Assert.Equal("Behalten", result.Table.Find("de", "kept"));
        Assert.Equal("", result.Table.Find("fr", "kept"));
    }

    [Fact]
    public void LocalesStartWithSourceAndAreDeduplicated()
    {
        var result = LocalizationExporter.Merge(Existing(), new[] { Entry("kept", "Kept en") }, "en", new[] { "en", "de", "fr" });

        Assert.Equal(new[] { "en", "de", "fr" }, result.Table.Locales);
    }

    [Fact]
    public void ObsoleteKeysAreKeptAndListed()
    {
        var result = LocalizationExporter.Merge(Existing(), new[] { Entry("kept", "Kept en") }, "en", new[] { "de" });

        Assert.Equal(new[] { "gone", "old.en" }.OrderBy(k => k).ToArray(), result.Obsolete.OrderBy(k => k).ToArray());
        Assert.Equal("Weg", result.Table.Find("de", "gone"));
        Assert.Equal("Gone en", result.Table.Find("en", "gone"));
    }

    [Fact]
    public void EveryEntryKeyIsInResultTable()
    {
        var entries = new[] { Entry("a", "A"), Entry("b", "B") };

        var result = LocalizationExporter.Merge(Existing(), entries, "en", new[] { "de" });

        Assert.Contains("a", result.Table.Keys);
        Assert.Contains("b", result.Table.Keys);
        Assert.DoesNotContain("a", result.Obsolete);
        Assert.DoesNotContain("b", result.Obsolete);
    }

    [Fact]
    public void MergeIntoEmptyTableAddsEverythingAsAdded()
    {
        var empty = new LocalizationTable(new List<string>(), new Dictionary<string, IReadOnlyDictionary<string, string>>());

        var result = LocalizationExporter.Merge(empty, new[] { Entry("x", "X"), Entry("y", "Y") }, "en", new[] { "de" });

        Assert.Equal(new[] { "x", "y" }, result.Added);
        Assert.Empty(result.Obsolete);
        Assert.Equal("Y", result.Table.Find("en", "y"));
    }

    [Fact]
    public void DoesNotMutateExistingTable()
    {
        var existing = Existing();

        LocalizationExporter.Merge(existing, new[] { Entry("old.en", "Changed") }, "en", new[] { "de" });

        Assert.Equal("Old source", existing.Find("en", "old.en"));
    }
}
