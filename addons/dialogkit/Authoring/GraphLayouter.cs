using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>
/// Layered layout: the column of a node is its breadth-first depth from the entry node, rows follow discovery order.
/// Unreachable nodes share a final column in graph order. The result depends only on the graph, so it is deterministic.
/// </summary>
internal static class GraphLayouter
{
    public static Dictionary<string, NodePosition> Compute(DialogGraph graph, float columnWidth, float rowHeight)
    {
        var successors = GraphPorts.Connections(graph)
            .GroupBy(c => c.From)
            .ToDictionary(g => g.Key, g => g.Select(c => c.To).ToList());

        var columns = new List<List<string>>();
        var placed = new HashSet<string>();
        if (graph.FindNode(graph.EntryNodeId) is not null)
        {
            var frontier = new List<string> { graph.EntryNodeId };
            placed.Add(graph.EntryNodeId);
            while (frontier.Count > 0)
            {
                columns.Add(frontier);
                var next = new List<string>();
                foreach (var id in frontier)
                    foreach (var target in successors.GetValueOrDefault(id) ?? new List<string>())
                        if (placed.Add(target)) next.Add(target);
                frontier = next;
            }
        }

        var unreachable = graph.Nodes.Select(n => n.Id).Where(id => !placed.Contains(id)).ToList();
        if (unreachable.Count > 0) columns.Add(unreachable);

        var layout = new Dictionary<string, NodePosition>();
        for (var col = 0; col < columns.Count; col++)
            for (var row = 0; row < columns[col].Count; row++)
                layout[columns[col][row]] = new NodePosition(col * columnWidth, row * rowHeight);
        return layout;
    }
}
