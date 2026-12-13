using System.IO;
using DialogKit.Core;
using DialogKit.Localization;
using DialogKit.Tests.Guards;
using Xunit;

namespace DialogKit.Tests.Localization;

/// <summary>The addon's own translation table must cover every text the toolkit emits itself.</summary>
public class BuiltinTranslationsTests
{
    private static LocalizationTable Load() =>
        CsvLocalizationReader.Read(File.ReadAllText(Path.Combine(LayerGuardTests.RepoRoot(), "addons", "dialogkit", "i18n", "dialogkit.csv")));

    [Fact]
    public void HasEnglishAndGermanColumns() =>
        Assert.Equal(new[] { "en", "de" }, Load().Locales);

    [Fact]
    public void EveryDefaultTierIsTranslated()
    {
        var table = Load();
        foreach (var tier in StandingTiers.Default)
            foreach (var locale in new[] { "en", "de" })
                Assert.False(string.IsNullOrWhiteSpace(table.Find(locale, tier.Name.Key)), $"missing {locale}: {tier.Name.Key}");
    }

    [Fact]
    public void EnglishTierTextMatchesTheFallback()
    {
        var table = Load();
        foreach (var tier in StandingTiers.Default)
            Assert.Equal(tier.Name.Fallback, table.Find("en", tier.Name.Key));
    }

    [Theory]
    [InlineData("dialogkit.speaker.player")]
    [InlineData("dialogkit.speaker.narrator")]
    public void SpeakerNamesAreTranslated(string key)
    {
        var table = Load();
        Assert.False(string.IsNullOrWhiteSpace(table.Find("en", key)));
        Assert.False(string.IsNullOrWhiteSpace(table.Find("de", key)));
    }
}
