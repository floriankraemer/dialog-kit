using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

/// <summary>Rewrites the references other nodes hold to a node (next, option targets, routes, default, same-graph jumps).</summary>
internal static class NodeReferences
{
    /// <summary>
    /// Points every reference to <paramref name="oldId"/> at <paramref name="newId"/>; null clears it.
    /// A cleared branch route keeps its condition with an empty target. Unchanged nodes are returned as the same instance.
    /// </summary>
    public static DialogNode Retarget(DialogNode node, string graphId, string oldId, string? newId) => node switch
    {
        LineNode n when n.Next == oldId => n with { Next = newId },
        AiLineNode n when n.Next == oldId => n with { Next = newId },
        ActionNode n when n.Next == oldId => n with { Next = newId },
        CustomNode n when n.Next == oldId => n with { Next = newId },
        JumpNode j when j.NodeId == oldId && (j.GraphId is null || j.GraphId == graphId) => j with { NodeId = newId },
        ChoiceNode c when c.Options.Any(o => o.Target == oldId) => c with
        {
            Options = c.Options.Select(o => o.Target == oldId ? o with { Target = newId } : o).ToList(),
        },
        BranchNode b when b.DefaultTarget == oldId || b.Routes.Any(r => r.Target == oldId) => b with
        {
            DefaultTarget = b.DefaultTarget == oldId ? newId : b.DefaultTarget,
            Routes = b.Routes.Select(r => r.Target == oldId ? r with { Target = newId ?? "" } : r).ToList(),
        },
        _ => node,
    };
}
