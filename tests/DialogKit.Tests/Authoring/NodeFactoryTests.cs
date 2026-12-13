using DialogKit.Authoring;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class NodeFactoryTests
{
    [Theory]
    [InlineData(NodeKinds.Line, typeof(LineNode))]
    [InlineData(NodeKinds.Choice, typeof(ChoiceNode))]
    [InlineData(NodeKinds.Branch, typeof(BranchNode))]
    [InlineData(NodeKinds.Action, typeof(ActionNode))]
    [InlineData(NodeKinds.Jump, typeof(JumpNode))]
    [InlineData(NodeKinds.AiLine, typeof(AiLineNode))]
    [InlineData(NodeKinds.End, typeof(EndNode))]
    public void CreatesNodeOfKind(string kind, System.Type type)
    {
        var node = NodeFactory.Create(kind, "n1");
        Assert.IsType(type, node);
        Assert.Equal("n1", node.Id);
        Assert.Equal(kind, node.Kind);
    }

    [Fact]
    public void ChoiceStartsWithOneOption()
    {
        var c = (ChoiceNode)NodeFactory.Create(NodeKinds.Choice, "c");
        Assert.Equal("opt_1", Assert.Single(c.Options).Id);
    }

    [Fact]
    public void CustomNeedsType()
    {
        Assert.Throws<DialogException>(() => NodeFactory.Create(NodeKinds.Custom, "c"));
        var n = (CustomNode)NodeFactory.Create(NodeKinds.Custom, "c", "shop");
        Assert.Equal("shop", n.Type);
    }

    [Fact]
    public void UnknownKindThrows() => Assert.Throws<DialogException>(() => NodeFactory.Create("wat", "x"));
}

public class NodeSummaryTests
{
    [Fact]
    public void LineShowsSpeakerAndText()
    {
        var s = NodeSummary.Describe(new LineNode { Id = "l", Speaker = "player", Text = new LocalizedText("k", "Hi\nthere") });
        Assert.Contains("player", s);
        Assert.Contains("Hi there", s);
        Assert.Contains("\n", s);
    }

    [Fact]
    public void LongTextIsTruncated()
    {
        var s = NodeSummary.Describe(new LineNode { Id = "l", Text = new LocalizedText("k", new string('x', 500)) });
        Assert.True(s.Length < 200);
        Assert.Contains("…", s);
    }

    [Fact]
    public void EmptyTextIsMarked() =>
        Assert.Contains("(empty)", NodeSummary.Describe(new LineNode { Id = "l" }));

    [Fact]
    public void ActionListsEffectsAndEvents()
    {
        var s = NodeSummary.Describe(new ActionNode
        {
            Id = "a",
            Effects = new[] { new EffectDef("change_standing", ParamBag.Of(("delta", 5))) },
            Events = new[] { new EventDef("shop.open") },
        });
        Assert.Contains(EffectFormatter.Format(new EffectDef("change_standing", ParamBag.Of(("delta", 5)))), s);
        Assert.Contains("shop.open", s);
    }

    [Fact]
    public void EndShowsOutcome() =>
        Assert.Contains("done", NodeSummary.Describe(new EndNode { Id = "e", Outcome = "done" }));

    [Fact]
    public void ChoiceShowsPromptAndOptionCount()
    {
        var s = NodeSummary.Describe(new ChoiceNode
        {
            Id = "c",
            Prompt = new LocalizedText("p", "What now?"),
            Options = new[] { new DialogOption { Id = "a" }, new DialogOption { Id = "b" } },
        });
        Assert.Contains("What now?", s);
        Assert.Contains("2", s);
    }

    [Fact]
    public void BranchJumpAiAndCustomHaveSummaries()
    {
        Assert.Contains("1", NodeSummary.Describe(new BranchNode { Id = "b", Routes = new[] { new BranchRoute(AuthoringFixture.QuestActive(), "x") } }));
        Assert.Contains("other", NodeSummary.Describe(new JumpNode { Id = "j", GraphId = "other", NodeId = "n" }));
        Assert.Contains("Greet", NodeSummary.Describe(new AiLineNode { Id = "a", Instruction = "Greet the player" }));
        Assert.Contains("shop", NodeSummary.Describe(new CustomNode { Id = "c", Type = "shop" }));
    }
}
