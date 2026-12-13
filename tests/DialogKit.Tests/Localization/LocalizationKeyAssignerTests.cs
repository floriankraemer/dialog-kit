using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.Localization;
using Xunit;

namespace DialogKit.Tests.Localization;

public class LocalizationKeyAssignerTests
{
    private static DialogGraph Graph(params DialogNode[] nodes) => new()
    {
        Id = "merchant_intro",
        EntryNodeId = "greet",
        Nodes = nodes,
    };

    [Fact]
    public void AssignsLineKey()
    {
        var graph = Graph(new LineNode { Id = "greet", Text = new LocalizedText("", "Welcome!") });

        var result = LocalizationKeyAssigner.Assign(graph);

        var line = Assert.IsType<LineNode>(result.FindNode("greet"));
        Assert.Equal(new LocalizedText("dlg.merchant_intro.greet", "Welcome!"), line.Text);
    }

    [Fact]
    public void AssignsChoicePromptOptionAndDisabledReasonKeys()
    {
        var choice = new ChoiceNode
        {
            Id = "ask",
            Prompt = new LocalizedText("", "What do you need?"),
            Options = new[]
            {
                new DialogOption { Id = "buy", Text = new LocalizedText("", "Buy"), DisabledReason = new LocalizedText("", "Too poor") },
                new DialogOption { Id = "bye", Text = new LocalizedText("", "Bye") },
            },
        };

        var result = LocalizationKeyAssigner.Assign(Graph(choice));

        var c = Assert.IsType<ChoiceNode>(result.FindNode("ask"));
        Assert.Equal("dlg.merchant_intro.ask.prompt", c.Prompt!.Key);
        Assert.Equal("What do you need?", c.Prompt.Fallback);
        Assert.Equal("dlg.merchant_intro.ask.buy", c.Options[0].Text.Key);
        Assert.Equal("dlg.merchant_intro.ask.buy.disabled", c.Options[0].DisabledReason!.Key);
        Assert.Equal("dlg.merchant_intro.ask.bye", c.Options[1].Text.Key);
        Assert.Null(c.Options[1].DisabledReason);
    }

    [Fact]
    public void ChoiceWithoutPromptStaysWithoutPrompt()
    {
        var choice = new ChoiceNode { Id = "ask", Prompt = null };

        var result = LocalizationKeyAssigner.Assign(Graph(choice));

        Assert.Null(Assert.IsType<ChoiceNode>(result.FindNode("ask")).Prompt);
    }

    [Fact]
    public void AssignsAiLineFallbackKeyLikeLineText()
    {
        var ai = new AiLineNode
        {
            Id = "ai",
            Instruction = "Greet the player",
            Fallback = new LocalizedText("", "Hello, traveller."),
        };

        var result = LocalizationKeyAssigner.Assign(Graph(ai));

        var node = Assert.IsType<AiLineNode>(result.FindNode("ai"));
        Assert.Equal(new LocalizedText("dlg.merchant_intro.ai", "Hello, traveller."), node.Fallback);
        Assert.Equal("Greet the player", node.Instruction);
    }

    [Fact]
    public void ExistingKeysAreKept()
    {
        var line = new LineNode { Id = "greet", Text = new LocalizedText("custom.greeting", "Welcome!") };
        var choice = new ChoiceNode
        {
            Id = "ask",
            Prompt = new LocalizedText("custom.prompt", "Need something?"),
            Options = new[] { new DialogOption { Id = "buy", Text = new LocalizedText("custom.buy", "Buy") } },
        };

        var result = LocalizationKeyAssigner.Assign(Graph(line, choice));

        Assert.Equal("custom.greeting", Assert.IsType<LineNode>(result.FindNode("greet")).Text.Key);
        var c = Assert.IsType<ChoiceNode>(result.FindNode("ask"));
        Assert.Equal("custom.prompt", c.Prompt!.Key);
        Assert.Equal("custom.buy", c.Options[0].Text.Key);
    }

    [Fact]
    public void TextWithoutFallbackGetsNoKey()
    {
        var line = new LineNode { Id = "greet", Text = new LocalizedText("", "") };

        var result = LocalizationKeyAssigner.Assign(Graph(line));

        Assert.Equal(LocalizedText.Empty, Assert.IsType<LineNode>(result.FindNode("greet")).Text);
    }

    [Fact]
    public void NodeKindsWithoutTextAreUntouched()
    {
        var branch = new BranchNode { Id = "b", DefaultTarget = "end" };
        var action = new ActionNode { Id = "a", Next = "b" };
        var jump = new JumpNode { Id = "j", GraphId = "other" };
        var end = new EndNode { Id = "end", Outcome = "done" };
        var graph = Graph(branch, action, jump, end);

        var result = LocalizationKeyAssigner.Assign(graph);

        Assert.Equal(branch, result.FindNode("b"));
        Assert.Equal(action, result.FindNode("a"));
        Assert.Equal(jump, result.FindNode("j"));
        Assert.Equal(end, result.FindNode("end"));
    }

    [Fact]
    public void ReturnsNewGraphAndLeavesInputUnchanged()
    {
        var line = new LineNode { Id = "greet", Text = new LocalizedText("", "Welcome!") };
        var graph = Graph(line);

        var result = LocalizationKeyAssigner.Assign(graph);

        Assert.NotSame(graph, result);
        Assert.Equal("", Assert.IsType<LineNode>(graph.FindNode("greet")).Text.Key);
        Assert.Equal("dlg.merchant_intro.greet", Assert.IsType<LineNode>(result.FindNode("greet")).Text.Key);
        Assert.Equal(graph.Id, result.Id);
        Assert.Equal(graph.EntryNodeId, result.EntryNodeId);
    }

    [Fact]
    public void AssignsCharacterNameKey()
    {
        var character = new CharacterDef { Id = "mira", Name = new LocalizedText("", "Mira") };

        var result = LocalizationKeyAssigner.Assign(character);

        Assert.Equal(new LocalizedText("chr.mira.name", "Mira"), result.Name);
        Assert.Equal("mira", result.Id);
    }

    [Fact]
    public void AssignsFactionNameKey()
    {
        var faction = new FactionDef { Id = "guild", Name = new LocalizedText("", "Merchant Guild") };

        var result = LocalizationKeyAssigner.Assign(faction);

        Assert.Equal(new LocalizedText("fac.guild.name", "Merchant Guild"), result.Name);
    }

    [Fact]
    public void KeepsExistingCharacterAndFactionKeys()
    {
        var character = new CharacterDef { Id = "mira", Name = new LocalizedText("npc.mira", "Mira") };
        var faction = new FactionDef { Id = "guild", Name = new LocalizedText("grp.guild", "Guild") };

        Assert.Equal("npc.mira", LocalizationKeyAssigner.Assign(character).Name.Key);
        Assert.Equal("grp.guild", LocalizationKeyAssigner.Assign(faction).Name.Key);
    }

    [Fact]
    public void EmptyCharacterNameStaysEmpty()
    {
        var character = new CharacterDef { Id = "nobody" };

        Assert.Equal(LocalizedText.Empty, LocalizationKeyAssigner.Assign(character).Name);
    }
}
