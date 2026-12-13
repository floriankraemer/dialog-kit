using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Ai;

/// <summary>Finds the quests a graph refers to (conditions/effects with a <c>quest</c> parameter) so the prompt can state their status.</summary>
public static class RelevantQuestCollector
{
    private const string QuestParam = "quest";

    /// <summary>Distinct quest ids in first-seen order.</summary>
    public static IReadOnlyList<string> Collect(DialogGraph graph)
    {
        var ids = new List<string>();
        var seen = new HashSet<string>();
        void Add(ParamBag p)
        {
            var id = p.GetStringOrNull(QuestParam);
            if (!string.IsNullOrEmpty(id) && seen.Add(id)) ids.Add(id);
        }
        void Cond(ConditionExpr? c)
        {
            switch (c)
            {
                case LeafCondition l: Add(l.Params); break;
                case AllCondition a: foreach (var i in a.Items) Cond(i); break;
                case AnyCondition a: foreach (var i in a.Items) Cond(i); break;
                case NotCondition n: Cond(n.Item); break;
            }
        }
        void Effects(IEnumerable<EffectDef> effects) { foreach (var e in effects) Add(e.Params); }

        foreach (var node in graph.Nodes)
        {
            switch (node)
            {
                case BranchNode b:
                    foreach (var r in b.Routes) Cond(r.Condition);
                    break;
                case ChoiceNode c:
                    foreach (var o in c.Options) { Cond(o.Condition); Effects(o.Effects); }
                    break;
                case ActionNode a:
                    Effects(a.Effects);
                    break;
            }
        }
        return ids;
    }
}
