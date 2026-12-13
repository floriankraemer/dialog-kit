using System.Collections.Generic;
using System.Linq;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class CsvLocalizationTests
{
    private static LocalizationTable Table(
        IReadOnlyList<string> locales,
        params (string Key, string[] Values)[] rows)
    {
        var columns = new Dictionary<string, Dictionary<string, string>>();
        foreach (var locale in locales) columns[locale] = new Dictionary<string, string>();
        foreach (var (key, values) in rows)
            for (var i = 0; i < locales.Count; i++)
                columns[locales[i]][key] = values[i];
        var texts = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        foreach (var (locale, column) in columns) texts[locale] = column;
        return new LocalizationTable(locales, texts);
    }

    [Fact]
    public void WritesGodotHeaderAndOrdinallySortedKeys()
    {
        var table = Table(new[] { "en", "de_AT" }, ("b.key", new[] { "B", "" }), ("a.key", new[] { "A", "Hallo" }));

        var csv = CsvLocalizationWriter.Write(table);

        Assert.Equal("keys,en,de_AT\na.key,A,Hallo\nb.key,B,\n", csv);
    }

    [Fact]
    public void QuotesCommasQuotesAndNewlines()
    {
        var table = Table(new[] { "en" }, ("k", new[] { "He said \"hi\", then\nleft" }));

        var csv = CsvLocalizationWriter.Write(table);

        Assert.Equal("keys,en\nk,\"He said \"\"hi\"\", then\nleft\"\n", csv);
    }

    [Fact]
    public void RoundTripsTrickyQuotingAndUnicode()
    {
        var values = new[]
        {
            "Grüße, Änderung ß — 「日本」 😀",
            "line one\r\nline two",
            "  leading and trailing  ",
            "\"quoted\" and, comma",
            "",
            "tab\there",
        };
        var table = Table(new[] { "en", "de", "ja" },
            ("k.1", new[] { values[0], "Übung", "日本語" }),
            ("k.2", new[] { values[1], "", "" }),
            ("k.3", new[] { values[2], values[3], "x" }),
            ("k.4", new[] { values[4], values[5], "," }));

        var read = CsvLocalizationReader.Read(CsvLocalizationWriter.Write(table));

        Assert.Equal(new[] { "en", "de", "ja" }, read.Locales);
        Assert.Equal(new[] { "k.1", "k.2", "k.3", "k.4" }, read.Keys);
        Assert.Equal(values[0], read.Find("en", "k.1"));
        Assert.Equal("Übung", read.Find("de", "k.1"));
        Assert.Equal("日本語", read.Find("ja", "k.1"));
        Assert.Equal(values[1], read.Find("en", "k.2"));
        Assert.Equal("", read.Find("de", "k.2"));
        Assert.Equal(values[2], read.Find("en", "k.3"));
        Assert.Equal(values[3], read.Find("de", "k.3"));
        Assert.Equal(values[4], read.Find("en", "k.4"));
        Assert.Equal(values[5], read.Find("de", "k.4"));
        Assert.Equal(",", read.Find("ja", "k.4"));
    }

    [Fact]
    public void ReadsCrLfLineEndingsAndIgnoresBlankTrailingLines()
    {
        var read = CsvLocalizationReader.Read("keys,en,de\r\nk,Hi,Hallo\r\n\r\n");

        Assert.Equal("Hallo", read.Find("de", "k"));
        Assert.Equal(new[] { "k" }, read.Keys);
    }

    [Fact]
    public void MissingTrailingCellsReadAsEmpty()
    {
        var read = CsvLocalizationReader.Read("keys,en,de\nk,Hi\n");

        Assert.Equal("", read.Find("de", "k"));
    }

    [Fact]
    public void ReadsQuotedFieldWithEmbeddedNewlineAndEscapedQuotes()
    {
        var read = CsvLocalizationReader.Read("keys,en\nk,\"a \"\"b\"\"\nc\"\n");

        Assert.Equal("a \"b\"\nc", read.Find("en", "k"));
    }

    [Fact]
    public void IgnoresByteOrderMark()
    {
        var read = CsvLocalizationReader.Read("﻿keys,en\nk,Hi\n");

        Assert.Equal(new[] { "en" }, read.Locales);
        Assert.Equal("Hi", read.Find("en", "k"));
    }

    [Fact]
    public void EmptyInputYieldsEmptyTable()
    {
        var read = CsvLocalizationReader.Read("");

        Assert.Empty(read.Locales);
        Assert.Empty(read.Keys);
    }

    [Theory]
    [InlineData("=SUM(A1)")]
    [InlineData("+1")]
    [InlineData("-2")]
    [InlineData("@cmd")]
    [InlineData("\tx")]
    [InlineData("\rx")]
    [InlineData("'=x")]
    [InlineData("''@x")]
    [InlineData("'plain")]
    [InlineData("it's")]
    [InlineData("a=b")]
    public void FormulaLikeCells_AreGuardedAndRoundTripLosslessly(string text)
    {
        var table = Table(new[] { "en" }, ("k", new[] { text }));
        var csv = CsvLocalizationWriter.Write(table);
        var first = CsvCodec_FirstDataCell(csv);
        if ("=+-@\t\r".Contains(text[0])) Assert.StartsWith("'", first);
        Assert.Equal(text, CsvLocalizationReader.Read(csv).Find("en", "k"));
    }

    private static string CsvCodec_FirstDataCell(string csv) => csv.Split('\n')[1].Split(',')[1].Trim('"');

    [Fact]
    public void DuplicateLocaleColumnThrowsNamingIt()
    {
        var e = Assert.Throws<DialogKit.Core.DialogException>(() => CsvLocalizationReader.Read("keys,en,de,en\na,1,2,3\n"));
        Assert.Contains("'en'", e.Message);
    }
}
