using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class GraphEditorOperationTests
{
    private static GraphEditor Editor() => new(AuthoringFixture.Sample());

    // ---- AddNode

    [Fact]
    public void AddNodeGeneratesUniqueIds()
    {
        var e = Editor();
        Assert.Equal("line_1", e.AddNode(NodeKinds.Line));
        Assert.Equal("line_2", e.AddNode(NodeKinds.Line));
        Assert.Equal(7, e.Graph.Nodes.Count);
        Assert.IsType<LineNode>(e.Graph.FindNode("line_1"));
    }

    [Fact]
    public void AddNodeUsesGivenId()
    {
        var e = Editor();
        Assert.Equal("hello", e.AddNode(NodeKinds.Line, "hello"));
        Assert.NotNull(e.Graph.FindNode("hello"));
    }

    [Fact]
    public void AddNodeRejectsDuplicateAndBlankIds()
    {
        var e = Editor();
        Assert.Throws<DialogException>(() => e.AddNode(NodeKinds.Line, "greet"));
        Assert.Throws<DialogException>(() => e.AddNode(NodeKinds.Line, "bad id"));
        Assert.Throws<DialogException>(() => e.AddNode("nonsense"));
    }

    [Fact]
    public void AddNodeCustomRequiresType()
    {
        var e = Editor();
        Assert.Throws<DialogException>(() => e.AddNode(NodeKinds.Custom));
        var id = e.AddNode(NodeKinds.Custom, null, null, "shop");
        Assert.Equal("shop", ((CustomNode)e.Graph.FindNode(id)!).Type);
    }

    [Fact]
    public void AddNodeGivenPositionIsStored()
    {
        var e = Editor();
        var id = e.AddNode(NodeKinds.Line, position: new NodePosition(5, 6));
        Assert.Equal(new NodePosition(5, 6), e.Graph.Layout[id]);
    }

    [Fact]
    public void AddNodeWithoutPositionGoesRightOfLastNode()
    {
        var e = new GraphEditor(AuthoringFixture.Sample() with
        {
            Layout = new Dictionary<string, NodePosition> { ["bye"] = new(100, 40) },
        });
        var id = e.AddNode(NodeKinds.Line);
        Assert.Equal(new NodePosition(420, 40), e.Graph.Layout[id]);
    }

    [Fact]
    public void AddNodeWithoutPositionGoesRightOfSelectedNode()
    {
        var e = Editor();
        e.SelectedNodeId = "ask";
        var id = e.AddNode(NodeKinds.Line);
        Assert.Equal(new NodePosition(640, 0), e.Graph.Layout[id]);
    }

    [Fact]
    public void AddingFirstNodeMakesItTheEntry()
    {
        var e = new GraphEditor(AuthoringFixture.Empty());
        var id = e.AddNode(NodeKinds.Line);
        Assert.Equal(id, e.Graph.EntryNodeId);
        Assert.Equal(new NodePosition(0, 0), e.Graph.Layout[id]);
    }

    [Fact]
    public void AddedChoiceGetsGraphUniqueOptionId()
    {
        var e = Editor();
        var idA = e.AddNode(NodeKinds.Choice);
        var idB = e.AddNode(NodeKinds.Choice);
        var a = (ChoiceNode)e.Graph.FindNode(idA)!;
        var b = (ChoiceNode)e.Graph.FindNode(idB)!;
        Assert.Equal("opt_1", a.Options.Single().Id);
        Assert.Equal("opt_2", b.Options.Single().Id);
    }

    // ---- ReplaceNode

    [Fact]
    public void ReplaceNodeSwapsDefinitionKeepingPosition()
    {
        var e = Editor();
        e.ReplaceNode(new LineNode { Id = "greet", Text = new LocalizedText("k", "Changed"), Next = "bye" });
        Assert.Equal("Changed", ((LineNode)e.Graph.FindNode("greet")!).Text.Fallback);
        Assert.Equal(new NodePosition(0, 0), e.Graph.Layout["greet"]);
    }

    [Fact]
    public void ReplaceNodeUnknownIdThrows() =>
        Assert.Throws<DialogException>(() => Editor().ReplaceNode(new LineNode { Id = "zzz" }));

    // ---- RemoveNode

    [Fact]
    public void RemoveNodeClearsAllReferences()
    {
        var e = Editor();
        e.RemoveNode("bye");
        Assert.Null(e.Graph.FindNode("bye"));
        var choice = (ChoiceNode)e.Graph.FindNode("ask")!;
        Assert.Null(choice.Options.Single(o => o.Id == "no").Target);
        Assert.Equal("deal", choice.Options.Single(o => o.Id == "yes").Target);
        var branch = (BranchNode)e.Graph.FindNode("route")!;
        Assert.Null(branch.DefaultTarget);
        Assert.Equal("", branch.Routes.Single().Target);
    }

    [Fact]
    public void RemoveNodeClearsNextAndJumpAndLayout()
    {
        var e = Editor();
        e.AddNode(NodeKinds.Jump, "j");
        e.SetJump("j", null, "ask");
        e.RemoveNode("ask");
        Assert.Null(((LineNode)e.Graph.FindNode("greet")!).Next);
        Assert.Null(((JumpNode)e.Graph.FindNode("j")!).NodeId);
        Assert.False(e.Graph.Layout.ContainsKey("ask"));
    }

    [Fact]
    public void RemoveEntryRefusedUnlessOnlyNode()
    {
        var e = Editor();
        var ex = Assert.Throws<DialogException>(() => e.RemoveNode("greet"));
        Assert.Contains("entry", ex.Message);

        var single = new GraphEditor(AuthoringFixture.Empty());
        var id = single.AddNode(NodeKinds.Line);
        single.RemoveNode(id);
        Assert.Empty(single.Graph.Nodes);
        Assert.Equal("", single.Graph.EntryNodeId);
    }

    [Fact]
    public void RemoveUnknownNodeThrows() =>
        Assert.Throws<DialogException>(() => Editor().RemoveNode("zzz"));

    // ---- RenameNode

    [Fact]
    public void RenameNodeUpdatesEveryReference()
    {
        var e = Editor();
        e.AddNode(NodeKinds.Jump, "j");
        e.SetJump("j", null, "bye");
        e.RenameNode("bye", "farewell");
        Assert.Null(e.Graph.FindNode("bye"));
        Assert.NotNull(e.Graph.FindNode("farewell"));
        var choice = (ChoiceNode)e.Graph.FindNode("ask")!;
        Assert.Equal("farewell", choice.Options.Single(o => o.Id == "no").Target);
        var branch = (BranchNode)e.Graph.FindNode("route")!;
        Assert.Equal("farewell", branch.DefaultTarget);
        Assert.Equal("farewell", branch.Routes.Single().Target);
        Assert.Equal("farewell", ((JumpNode)e.Graph.FindNode("j")!).NodeId);
    }

    [Fact]
    public void RenameEntryAndLayoutFollow()
    {
        var e = Editor();
        e.RenameNode("greet", "start");
        Assert.Equal("start", e.Graph.EntryNodeId);
        Assert.Equal(new NodePosition(0, 0), e.Graph.Layout["start"]);
        Assert.False(e.Graph.Layout.ContainsKey("greet"));
    }

    [Fact]
    public void RenameKeepsCrossGraphJumpsUntouched()
    {
        var e = Editor();
        e.AddNode(NodeKinds.Jump, "j");
        e.SetJump("j", "other", "bye");
        e.RenameNode("bye", "farewell");
        Assert.Equal("bye", ((JumpNode)e.Graph.FindNode("j")!).NodeId);
    }

    [Fact]
    public void RenameRejectsCollisionsAndUnknown()
    {
        var e = Editor();
        Assert.Throws<DialogException>(() => e.RenameNode("greet", "ask"));
        Assert.Throws<DialogException>(() => e.RenameNode("zzz", "x"));
        Assert.Throws<DialogException>(() => e.RenameNode("greet", ""));
    }

    // ---- Move / entry / character / locals

    [Fact]
    public void MoveNodeSetsLayout()
    {
        var e = Editor();
        e.MoveNode("deal", new NodePosition(9, 8));
        Assert.Equal(new NodePosition(9, 8), e.Graph.Layout["deal"]);
        Assert.Throws<DialogException>(() => e.MoveNode("zzz", new NodePosition(0, 0)));
    }

    [Fact]
    public void SetEntryValidates()
    {
        var e = Editor();
        e.SetEntry("ask");
        Assert.Equal("ask", e.Graph.EntryNodeId);
        Assert.Throws<DialogException>(() => e.SetEntry("zzz"));
    }

    [Fact]
    public void SetCharacterAndLocals()
    {
        var e = Editor();
        e.SetCharacter(null);
        Assert.Null(e.Graph.CharacterId);
        e.SetCharacter("other");
        Assert.Equal("other", e.Graph.CharacterId);
        e.SetLocalVariables(ParamBag.Of(("n", 1)));
        Assert.Equal(1, e.Graph.LocalVariables.GetInt("n"));
    }

    // ---- Connect

    [Fact]
    public void ConnectNextPort()
    {
        var e = Editor();
        e.Connect("greet", "next", "bye");
        Assert.Equal("bye", ((LineNode)e.Graph.FindNode("greet")!).Next);
        e.Connect("greet", "next", null);
        Assert.Null(((LineNode)e.Graph.FindNode("greet")!).Next);
    }

    [Fact]
    public void ConnectNextWorksForActionAiLineAndCustom()
    {
        var e = Editor();
        var ai = e.AddNode(NodeKinds.AiLine);
        var cu = e.AddNode(NodeKinds.Custom, null, null, "shop");
        e.Connect("deal", "next", "bye");
        e.Connect(ai, "next", "bye");
        e.Connect(cu, "next", "bye");
        Assert.Equal("bye", ((ActionNode)e.Graph.FindNode("deal")!).Next);
        Assert.Equal("bye", ((AiLineNode)e.Graph.FindNode(ai)!).Next);
        Assert.Equal("bye", ((CustomNode)e.Graph.FindNode(cu)!).Next);
    }

    [Fact]
    public void ConnectOptionPort()
    {
        var e = Editor();
        e.Connect("ask", "option:yes", "greet");
        Assert.Equal("greet", ((ChoiceNode)e.Graph.FindNode("ask")!).Options.First(o => o.Id == "yes").Target);
        e.Connect("ask", "option:yes", null);
        Assert.Null(((ChoiceNode)e.Graph.FindNode("ask")!).Options.First(o => o.Id == "yes").Target);
    }

    [Fact]
    public void ConnectRouteAndDefaultPorts()
    {
        var e = Editor();
        e.Connect("route", "route:0", "greet");
        e.Connect("route", "default", "ask");
        var b = (BranchNode)e.Graph.FindNode("route")!;
        Assert.Equal("greet", b.Routes[0].Target);
        Assert.Equal("ask", b.DefaultTarget);
        e.Connect("route", "default", null);
        e.Connect("route", "route:0", null);
        b = (BranchNode)e.Graph.FindNode("route")!;
        Assert.Null(b.DefaultTarget);
        Assert.Equal("", b.Routes[0].Target);
    }

    [Theory]
    [InlineData("zzz", "next", "bye")]
    [InlineData("greet", "next", "zzz")]
    [InlineData("greet", "option:yes", "bye")]
    [InlineData("ask", "option:nope", "bye")]
    [InlineData("ask", "next", "bye")]
    [InlineData("route", "route:5", "bye")]
    [InlineData("route", "route:x", "bye")]
    [InlineData("bye", "next", "greet")]
    [InlineData("greet", "bogus", "bye")]
    public void ConnectInvalidInputThrows(string from, string port, string to) =>
        Assert.Throws<DialogException>(() => Editor().Connect(from, port, to));

    [Fact]
    public void SetJumpUpdatesTargetAndValidatesSameGraphNode()
    {
        var e = Editor();
        e.AddNode(NodeKinds.Jump, "j");
        e.SetJump("j", null, "ask");
        Assert.Equal("ask", ((JumpNode)e.Graph.FindNode("j")!).NodeId);
        e.SetJump("j", "other", "anything");
        var j = (JumpNode)e.Graph.FindNode("j")!;
        Assert.Equal("other", j.GraphId);
        Assert.Equal("anything", j.NodeId);
        Assert.Throws<DialogException>(() => e.SetJump("j", null, "zzz"));
        Assert.Throws<DialogException>(() => e.SetJump("greet", null, "ask"));
    }

    // ---- Options

    [Fact]
    public void AddOptionGeneratesIdUniqueInGraph()
    {
        var e = Editor();
        var id = e.AddOption("ask");
        Assert.Equal("opt_1", id);
        Assert.Equal("opt_2", e.AddOption("ask"));
        Assert.Equal(4, ((ChoiceNode)e.Graph.FindNode("ask")!).Options.Count);
    }

    [Fact]
    public void AddOptionUsesGivenAndRejectsDuplicates()
    {
        var e = Editor();
        Assert.Equal("maybe", e.AddOption("ask", new DialogOption { Id = "maybe", Target = "bye" }));
        Assert.Throws<DialogException>(() => e.AddOption("ask", new DialogOption { Id = "yes" }));
        Assert.Throws<DialogException>(() => e.AddOption("greet"));
        Assert.Throws<DialogException>(() => e.AddOption("zzz"));
    }

    [Fact]
    public void AddOptionWithBlankIdGetsGeneratedOne()
    {
        var e = Editor();
        Assert.Equal("opt_1", e.AddOption("ask", new DialogOption { Id = "" }));
    }

    [Fact]
    public void ReplaceOptionRemoveAndMove()
    {
        var e = Editor();
        e.ReplaceOption("ask", new DialogOption { Id = "yes", Text = new LocalizedText("", "Sure"), Target = "bye" });
        var c = (ChoiceNode)e.Graph.FindNode("ask")!;
        Assert.Equal("Sure", c.Options[0].Text.Fallback);
        Assert.Throws<DialogException>(() => e.ReplaceOption("ask", new DialogOption { Id = "nope" }));

        e.MoveOption("ask", "no", 0);
        Assert.Equal(new[] { "no", "yes" }, ((ChoiceNode)e.Graph.FindNode("ask")!).Options.Select(o => o.Id));
        Assert.Throws<DialogException>(() => e.MoveOption("ask", "no", 2));
        Assert.Throws<DialogException>(() => e.MoveOption("ask", "no", -1));

        e.RemoveOption("ask", "no");
        Assert.Single(((ChoiceNode)e.Graph.FindNode("ask")!).Options);
        Assert.Throws<DialogException>(() => e.RemoveOption("ask", "no"));
    }

    // ---- Routes

    [Fact]
    public void AddReplaceRemoveRoute()
    {
        var e = Editor();
        e.AddRoute("route", AuthoringFixture.QuestActive("q2"), "ask");
        e.AddRoute("route", AuthoringFixture.QuestActive("q3"), null);
        var b = (BranchNode)e.Graph.FindNode("route")!;
        Assert.Equal(3, b.Routes.Count);
        Assert.Equal("ask", b.Routes[1].Target);
        Assert.Equal("", b.Routes[2].Target);

        e.ReplaceRoute("route", 0, new BranchRoute(AuthoringFixture.QuestActive("q9"), "greet"));
        Assert.Equal("greet", ((BranchNode)e.Graph.FindNode("route")!).Routes[0].Target);

        e.RemoveRoute("route", 1);
        Assert.Equal(2, ((BranchNode)e.Graph.FindNode("route")!).Routes.Count);
    }

    [Fact]
    public void RouteOperationsValidate()
    {
        var e = Editor();
        Assert.Throws<DialogException>(() => e.AddRoute("greet", AuthoringFixture.QuestActive(), null));
        Assert.Throws<DialogException>(() => e.AddRoute("route", AuthoringFixture.QuestActive(), "zzz"));
        Assert.Throws<DialogException>(() => e.ReplaceRoute("route", 3, new BranchRoute(AuthoringFixture.QuestActive(), "bye")));
        Assert.Throws<DialogException>(() => e.RemoveRoute("route", -1));
    }

    // ---- AutoLayout

    [Fact]
    public void AutoLayoutIsLayeredByDepth()
    {
        var e = Editor();
        e.AutoLayout();
        var l = e.Graph.Layout;
        Assert.Equal(new NodePosition(0, 0), l["greet"]);
        Assert.Equal(new NodePosition(320, 0), l["ask"]);
        Assert.Equal(new NodePosition(640, 0), l["deal"]);
        Assert.Equal(new NodePosition(640, 180), l["bye"]);
        Assert.Equal(new NodePosition(960, 0), l["route"]);
    }

    [Fact]
    public void AutoLayoutPutsUnreachableNodesInFinalColumn()
    {
        var e = Editor();
        e.AddNode(NodeKinds.Line, "orphan1");
        e.AddNode(NodeKinds.Line, "orphan2");
        e.AutoLayout(100, 50);
        var l = e.Graph.Layout;
        var maxReachableX = new[] { "greet", "ask", "deal", "route", "bye" }.Max(n => l[n].X);
        Assert.Equal(maxReachableX + 100, l["orphan1"].X);
        Assert.Equal(l["orphan1"].X, l["orphan2"].X);
        Assert.Equal(new NodePosition(l["orphan1"].X, 0), l["orphan1"]);
        Assert.Equal(new NodePosition(l["orphan1"].X, 50), l["orphan2"]);
    }

    [Fact]
    public void AutoLayoutIsDeterministic()
    {
        var a = Editor();
        var b = Editor();
        a.AutoLayout();
        b.AutoLayout();
        Assert.Equal(a.Graph.Layout.OrderBy(k => k.Key), b.Graph.Layout.OrderBy(k => k.Key));
        a.AutoLayout();
        Assert.Equal(b.Graph.Layout.OrderBy(k => k.Key), a.Graph.Layout.OrderBy(k => k.Key));
    }

    [Fact]
    public void AutoLayoutHandlesCyclesAndEmptyGraphs()
    {
        var e = Editor();
        e.Connect("deal", "next", "greet");
        e.AutoLayout();
        Assert.Equal(5, e.Graph.Layout.Count);
        new GraphEditor(AuthoringFixture.Empty()).AutoLayout();
    }
}
