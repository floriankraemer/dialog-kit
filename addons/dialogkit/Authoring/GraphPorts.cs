using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>An output port of a node as a view draws it. <see cref="Target"/> is null when unconnected.</summary>
public sealed record PortInfo(string PortId, string Label, string? Target);

/// <summary>
/// The output ports of nodes and the connections of a graph. Port ids: <c>next</c>, <c>option:&lt;optionId&gt;</c>,
/// <c>route:&lt;index&gt;</c>, <c>default</c> and <c>jump</c>.
/// </summary>
public static class GraphPorts
{
    public const string Next = "next";
    public const string Default = "default";
    public const string Jump = "jump";
    public const string OptionPrefix = "option:";
    public const string RoutePrefix = "route:";

    /// <summary>Ports of <paramref name="node"/>. A jump into another graph has no drawable target.</summary>
    public static IReadOnlyList<PortInfo> OutputsOf(DialogNode node) => OutputsOf(node, null);

    /// <summary>Like <see cref="OutputsOf(DialogNode)"/>, but a jump to <paramref name="graphId"/> counts as same-graph.</summary>
    public static IReadOnlyList<PortInfo> OutputsOf(DialogNode node, string? graphId) => node switch
    {
        LineNode n => Single(n.Next),
        AiLineNode n => Single(n.Next),
        ActionNode n => Single(n.Next),
        CustomNode n => Single(n.Next),
        ChoiceNode c => c.Options.Select(o => new PortInfo(OptionPrefix + o.Id, OptionLabel(o), o.Target)).ToList(),
        BranchNode b => BranchPorts(b),
        JumpNode j => new[] { new PortInfo(Jump, Jump, j.GraphId is null || j.GraphId == graphId ? j.NodeId : null) },
        _ => new List<PortInfo>(),
    };

    /// <summary>Every connected port whose target exists in <paramref name="graph"/>, in node and port order.</summary>
    public static IReadOnlyList<(string From, string Port, string To)> Connections(DialogGraph graph)
    {
        var ids = graph.Nodes.Select(n => n.Id).ToHashSet();
        var result = new List<(string, string, string)>();
        foreach (var node in graph.Nodes)
            foreach (var port in OutputsOf(node, graph.Id))
                if (port.Target is not null && ids.Contains(port.Target))
                    result.Add((node.Id, port.PortId, port.Target));
        return result;
    }

    private static IReadOnlyList<PortInfo> Single(string? target) => new[] { new PortInfo(Next, Next, target) };

    private static string OptionLabel(DialogOption o) =>
        o.Text.Fallback.Length > 0 ? o.Text.Fallback : o.Text.Key.Length > 0 ? o.Text.Key : o.Id;

    private static IReadOnlyList<PortInfo> BranchPorts(BranchNode b)
    {
        var ports = b.Routes
            .Select((r, i) => new PortInfo(RoutePrefix + i, ConditionFormatter.Format(r.Condition), r.Target.Length == 0 ? null : r.Target))
            .ToList();
        ports.Add(new PortInfo(Default, Default, b.DefaultTarget));
        return ports;
    }
}
