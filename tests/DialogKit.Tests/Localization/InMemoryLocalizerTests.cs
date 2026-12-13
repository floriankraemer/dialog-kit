using System.Collections.Generic;
using System.Globalization;
using DialogKit.Core;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class InMemoryLocalizerTests
{
    private static InMemoryLocalizer Localizer() => new(new LocalizationTable(
        new[] { "de", "de_AT" },
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["de"] = new Dictionary<string, string>
            {
                ["both"] = "Hallo (de)",
                ["only.de"] = "Nur de",
                ["empty.at"] = "Fallback de",
                ["greet"] = "Hallo {name}, du hast {n} Gold {unknown}",
            },
            ["de_AT"] = new Dictionary<string, string>
            {
                ["both"] = "Servus (AT)",
                ["empty.at"] = "",
            },
        }));

    [Fact]
    public void PrefersExactLocaleThenBaseLocale()
    {
        var localizer = Localizer();

        Assert.Equal("Servus (AT)", localizer.Translate(new LocalizedText("both", "Source"), "de_AT"));
        Assert.Equal("Nur de", localizer.Translate(new LocalizedText("only.de", "Source"), "de_AT"));
    }

    [Fact]
    public void FallsBackToAuthoredTextWhenNoTranslationExists()
    {
        var localizer = Localizer();

        Assert.Equal("Authored", localizer.Translate(new LocalizedText("missing", "Authored"), "de_AT"));
        Assert.Equal("Authored", localizer.Translate(new LocalizedText("missing", "Authored"), "fr"));
    }

    [Fact]
    public void EmptyTranslationCountsAsMissing()
    {
        var localizer = Localizer();

        Assert.Equal("Fallback de", localizer.Translate(new LocalizedText("empty.at", "Source"), "de_AT"));
    }

    [Fact]
    public void TextWithoutKeyUsesFallback()
    {
        Assert.Equal("Plain", Localizer().Translate(new LocalizedText("", "Plain"), "de"));
    }

    [Fact]
    public void ReplacesKnownPlaceholdersAndLeavesUnknownOnes()
    {
        var args = new Dictionary<string, object?> { ["name"] = "Mira", ["n"] = 2.5 };

        var text = Localizer().Translate(new LocalizedText("greet", "Source"), "de", args);

        Assert.Equal("Hallo Mira, du hast 2.5 Gold {unknown}", text);
    }

    [Fact]
    public void PlaceholdersInFallbackAreReplaced()
    {
        var args = new Dictionary<string, object?> { ["name"] = "Ola" };

        Assert.Equal("Hi Ola", Localizer().Translate(new LocalizedText("", "Hi {name}"), "de", args));
    }

    [Fact]
    public void NumbersAreFormattedInvariantlyRegardlessOfCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var args = new Dictionary<string, object?> { ["n"] = 1234.5 };

            Assert.Equal("1234.5 Gold", Localizer().Translate(new LocalizedText("", "{n} Gold"), "de", args));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void NoArgsLeavesPlaceholdersAsIs()
    {
        Assert.Equal("Hi {name}", Localizer().Translate(new LocalizedText("", "Hi {name}"), "de"));
    }

    [Fact]
    public void HasKeyUsesLocaleChainButNotFallbackText()
    {
        var localizer = Localizer();

        Assert.True(localizer.HasKey("both", "de_AT"));
        Assert.True(localizer.HasKey("only.de", "de_AT"));
        Assert.True(localizer.HasKey("empty.at", "de_AT"));
        Assert.False(localizer.HasKey("missing", "de_AT"));
        Assert.False(localizer.HasKey("only.de", "fr"));
        Assert.False(localizer.HasKey("", "de"));
    }
}
