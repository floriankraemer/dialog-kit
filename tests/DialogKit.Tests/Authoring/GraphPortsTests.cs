using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class GraphPortsTests
{
    private static DialogGraph G => AuthoringFixture.Sample();

    [Fact]
    public void LineHasNextPort()
    {
        var p = Assert.Single(GraphPorts.OutputsOf(G.FindNode("greet")!));
        Assert.Equal(new PortInfo("next", "next", "ask"), p);
    }

    [Fact]
    public void UnconnectedNextHasNullTarget() =>
        Assert.Null(Assert.Single(GraphPorts.OutputsOf(new LineNode { Id = "x" })).Target);

    [Fact]
    public void ChoicePortsUseOptionTextAndFallBackToId()
    {
        var ports = GraphPorts.OutputsOf(G.FindNode("ask")!);
        Assert.Equal(new[] { "option:yes", "option:no" }, ports.Select(p => p.PortId));
        Assert.Equal(new[] { "Yes", "No" }, ports.Select(p => p.Label));
        Assert.Equal(new[] { "deal", "bye" }, ports.Select(p => p.Target));

        var bare = new ChoiceNode { Id = "c", Options = new[] { new DialogOption { Id = "o1" } } };
        Assert.Equal("o1", GraphPorts.OutputsOf(bare).Single().Label);
    }

    [Fact]
    public void BranchPortsUseConditionFormatterAndDefault()
    {
        var ports = GraphPorts.OutputsOf(G.FindNode("route")!);
        Assert.Equal(new[] { "route:0", "default" }, ports.Select(p => p.PortId));
        Assert.Equal(ConditionFormatter.Format(AuthoringFixture.QuestActive()), ports[0].Label);
        Assert.Equal("default", ports[1].Label);
        Assert.Equal("bye", ports[1].Target);
    }

    [Fact]
    public void UnconnectedRouteTargetReadsAsNull()
    {
        var b = new BranchNode { Id = "b", Routes = new[] { new BranchRoute(AuthoringFixture.QuestActive(), "") } };
        Assert.Null(GraphPorts.OutputsOf(b)[0].Target);
    }

    [Fact]
    public void EndHasNoPortsAndOtherKindsHaveNext()
    {
        Assert.Empty(GraphPorts.OutputsOf(G.FindNode("bye")!));
        Assert.Equal("next", GraphPorts.OutputsOf(G.FindNode("deal")!).Single().PortId);
        Assert.Equal("next", GraphPorts.OutputsOf(new AiLineNode { Id = "a" }).Single().PortId);
        Assert.Equal("next", GraphPorts.OutputsOf(new CustomNode { Id = "c", Type = "t" }).Single().PortId);
    }

    [Fact]
    public void JumpPortTargetsOnlySameGraphNodes()
    {
        Assert.Equal("ask", GraphPorts.OutputsOf(new JumpNode { Id = "j", NodeId = "ask" }).Single().Target);
        Assert.Null(GraphPorts.OutputsOf(new JumpNode { Id = "j", GraphId = "other", NodeId = "ask" }).Single().Target);
    }

    [Fact]
    public void ConnectionsListsEveryConnectedPort()
    {
        var c = GraphPorts.Connections(G);
        Assert.Equal(new (string, string, string)[]
        {
            ("greet", "next", "ask"),
            ("ask", "option:yes", "deal"),
            ("ask", "option:no", "bye"),
            ("deal", "next", "route"),
            ("route", "route:0", "bye"),
            ("route", "default", "bye"),
        }, c);
    }

    [Fact]
    public void ConnectionsSkipsDanglingTargetsAndIncludesSameGraphJumps()
    {
        var g = G with
        {
            Nodes = G.Nodes.Concat(new DialogNode[]
            {
                new JumpNode { Id = "j", GraphId = "g1", NodeId = "ask" },
                new LineNode { Id = "dangling", Next = "ghost" },
            }).ToList(),
        };
        var c = GraphPorts.Connections(g);
        Assert.Contains(("j", "jump", "ask"), c);
        Assert.DoesNotContain(c, x => x.From == "dangling");
    }
}
