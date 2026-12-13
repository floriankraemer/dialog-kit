using System.Linq;
using DialogKit.Core;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class LocalizationEntryCollectorTests
{
    private static DialogGraph Graph(string id, params DialogNode[] nodes) => new()
    {
        Id = id,
        EntryNodeId = nodes[0].Id,
        Nodes = nodes,
    };

    [Fact]
    public void CollectsEveryTextKindWithContext()
    {
        var graph = Graph(
            "merchant_intro",
            new LineNode { Id = "greet", Text = new LocalizedText("dlg.merchant_intro.greet", "Welcome!") },
            new ChoiceNode
            {
                Id = "ask",
                Prompt = new LocalizedText("dlg.merchant_intro.ask.prompt", "What do you need?"),
                Options = new[]
                {
                    new DialogOption
                    {
                        Id = "buy",
                        Text = new LocalizedText("dlg.merchant_intro.ask.buy", "Buy"),
                        DisabledReason = new LocalizedText("dlg.merchant_intro.ask.buy.disabled", "Too poor"),
                    },
                },
            },
            new AiLineNode { Id = "ai", Fallback = new LocalizedText("dlg.merchant_intro.ai", "Hello.") });
        var character = new CharacterDef { Id = "mira", Name = new LocalizedText("chr.mira.name", "Mira") };
        var faction = new FactionDef { Id = "guild", Name = new LocalizedText("fac.guild.name", "Guild") };

        var result = LocalizationEntryCollector.Collect(new[] { graph }, new[] { character }, new[] { faction });

        Assert.Empty(result.Conflicts);
        var byKey = result.Entries.ToDictionary(e => e.Key);
        Assert.Equal(7, byKey.Count);
        Assert.Equal(new LocalizationEntry("dlg.merchant_intro.greet", "Welcome!", "graph merchant_intro, node greet"), byKey["dlg.merchant_intro.greet"]);
        Assert.Equal("What do you need?", byKey["dlg.merchant_intro.ask.prompt"].SourceText);
        Assert.Equal("graph merchant_intro, node ask, option buy", byKey["dlg.merchant_intro.ask.buy"].Context);
        Assert.Equal("Too poor", byKey["dlg.merchant_intro.ask.buy.disabled"].SourceText);
        Assert.Equal("Hello.", byKey["dlg.merchant_intro.ai"].SourceText);
        Assert.Equal("Mira", byKey["chr.mira.name"].SourceText);
        Assert.Equal("Guild", byKey["fac.guild.name"].SourceText);
    }

    [Fact]
    public void SkipsTextsWithoutKey()
    {
        var graph = Graph("g", new LineNode { Id = "n", Text = new LocalizedText("", "Unkeyed") });

        var result = LocalizationEntryCollector.Collect(new[] { graph });

        Assert.Empty(result.Entries);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void MergesDuplicateKeysWithSameText()
    {
        var a = Graph("g", new LineNode { Id = "n", Text = new LocalizedText("shared.key", "Same") });
        var b = Graph("h", new LineNode { Id = "m", Text = new LocalizedText("shared.key", "Same") });

        var result = LocalizationEntryCollector.Collect(new[] { a, b });

        Assert.Single(result.Entries);
        Assert.Equal("Same", result.Entries[0].SourceText);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void ReportsDuplicateKeysWithDifferentTextAsConflict()
    {
        var a = Graph("g", new LineNode { Id = "n", Text = new LocalizedText("shared.key", "Hello") });
        var b = Graph("h", new LineNode { Id = "m", Text = new LocalizedText("shared.key", "Hi") });

        var result = LocalizationEntryCollector.Collect(new[] { a, b });

        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal("shared.key", conflict.Key);
        Assert.Equal(new[] { "Hello", "Hi" }, conflict.Occurrences.Select(o => o.SourceText));
        Assert.Equal(new[] { "graph g, node n", "graph h, node m" }, conflict.Occurrences.Select(o => o.Context));
        Assert.Equal("shared.key", Assert.Single(result.Entries).Key);
    }

    [Fact]
    public void NoInputsProduceNoEntries()
    {
        var result = LocalizationEntryCollector.Collect(System.Array.Empty<DialogGraph>());

        Assert.Empty(result.Entries);
        Assert.Empty(result.Conflicts);
    }
}
