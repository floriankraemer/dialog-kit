using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class VoiceScriptTests
{
    private static DialogGraph G() => new()
    {
        Id = "g", CharacterId = "mira", EntryNodeId = "l",
        Nodes = new DialogNode[]
        {
            new LineNode { Id = "l", Text = new LocalizedText("k.l", "Hi, \"you\""), Next = "ai" },
            new AiLineNode { Id = "ai", Speaker = "borin", Fallback = new LocalizedText("k.ai", "fb"), Next = "c" },
            new ChoiceNode
            {
                Id = "c", Prompt = new LocalizedText("k.p", "Well?"), Options = new[]
                {
                    new DialogOption { Id = "a", Text = new LocalizedText("k.a", "A") },
                    new DialogOption { Id = "b", Text = new LocalizedText("k.b", "B"), Voice = "res://x/{locale}/b.ogg" },
                },
            },
            new ChoiceNode { Id = "c2", Options = new[] { new DialogOption { Id = "e" } } },
        },
    };

    [Fact]
    public void Collect_lists_all_texts_with_runtime_speakers()
    {
        var t = VoicedTextCollector.Collect(new[] { G() });
        Assert.Equal(new[] { "k.l", "k.ai", "k.p", "k.a", "k.b" }, t.Select(x => x.Key));
        Assert.Equal(new[] { "mira", "borin", "mira", "player", "player" }, t.Select(x => x.SpeakerId));
        Assert.Equal("a", t[3].OptionId);
        Assert.Equal("c", t[3].NodeId);
        Assert.Null(t[2].OptionId);
    }

    [Fact]
    public void Coverage_reports_missing_locales_only()
    {
        var texts = VoicedTextCollector.Collect(new[] { G() });
        var have = new HashSet<string> { "res://voice/en/k.l.ogg", "res://voice/de/k.l.ogg", "res://voice/en/k.p.wav", "res://x/en/b.ogg", "res://x/de/b.ogg" };
        var missing = VoiceCoverage.Find(texts, new[] { "en", "de_AT" }, have.Contains);
        Assert.DoesNotContain(missing, m => m.Text.Key == "k.l");
        Assert.DoesNotContain(missing, m => m.Text.Key == "k.b" && m.Locales.Contains("de_AT"));
        Assert.Equal(new[] { "de_AT" }, missing.Single(m => m.Text.Key == "k.p").Locales);
        Assert.Equal(new[] { "en", "de_AT" }, missing.Single(m => m.Text.Key == "k.a").Locales);
    }

    [Fact]
    public void Coverage_honours_fallback_locale()
    {
        var texts = VoicedTextCollector.Collect(new[] { G() }).Where(t => t.Key == "k.l");
        Assert.Empty(VoiceCoverage.Find(texts, new[] { "fr" }, p => p == "res://voice/en/k.l.ogg", fallbackLocale: "en"));
        Assert.Single(VoiceCoverage.Find(texts, new[] { "fr" }, p => p == "res://voice/en/k.l.ogg"));
    }

    [Fact]
    public void Script_has_header_escaping_and_paths()
    {
        var texts = VoicedTextCollector.Collect(new[] { G() });
        var csv = VoiceScriptBuilder.Build(texts, "en", exists: p => p == "res://voice/en/k.ai.wav");
        var lines = csv.TrimEnd('\n').Split('\n');
        Assert.Equal("key,speaker,graph,node,option,text,voice_path", lines[0]);
        Assert.Equal("k.l,mira,g,l,,\"Hi, \"\"you\"\"\",res://voice/en/k.l.ogg", lines[1]);
        Assert.EndsWith("res://voice/en/k.ai.wav", lines[2]);
        Assert.Equal("k.b,player,g,c,b,B,res://x/en/b.ogg", lines[5]);
        Assert.Equal(6, lines.Length);
    }

    [Fact]
    public void Script_translates_when_localizer_given()
    {
        var table = new LocalizationTable(new[] { "en", "de" }, new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en"] = new Dictionary<string, string> { ["k.a"] = "A" },
            ["de"] = new Dictionary<string, string> { ["k.a"] = "Ah" },
        });
        var texts = VoicedTextCollector.Collect(new[] { G() }).Where(t => t.Key is "k.a" or "k.b");
        var csv = VoiceScriptBuilder.Build(texts, "de", new InMemoryLocalizer(table));
        Assert.Contains("k.a,player,g,c,a,Ah,res://voice/de/k.a.ogg", csv);
        Assert.Contains("k.b,player,g,c,b,B,", csv);
    }
}
