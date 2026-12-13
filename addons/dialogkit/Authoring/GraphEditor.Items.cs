using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Authoring;

public sealed partial class GraphEditor
{
    // ---- options

    /// <summary>Adds an option to a choice and returns its id. Option ids are unique within the whole graph.</summary>
    public string AddOption(string choiceId, DialogOption? option = null)
    {
        var g = _graph;
        var choice = RequireChoice(g, choiceId);
        var used = AllOptionIds(g);
        var candidate = option ?? new DialogOption { Id = "" };
        var generate = string.IsNullOrWhiteSpace(candidate.Id);
        var id = generate ? NextOptionId(used) : candidate.Id;
        if (!generate && used.Contains(id)) throw new DialogException($"An option '{id}' already exists in graph '{g.Id}'.");
        RequireTarget(g, candidate.Target);
        var added = candidate with { Id = id };
        Edit($"Add option '{id}' to '{choiceId}'", Related(choiceId, added.Target),
            graph => ReplaceInGraph(graph, choice with { Options = choice.Options.Append(added).ToList() }));
        return id;
    }

    /// <summary>Replaces the option with the same id inside the choice.</summary>
    public void ReplaceOption(string choiceId, DialogOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        var g = _graph;
        var choice = RequireChoice(g, choiceId);
        RequireOption(choice, option.Id);
        RequireTarget(g, option.Target);
        Edit($"Edit option '{option.Id}'", Related(choiceId, option.Target),
            graph => ReplaceInGraph(graph, choice with { Options = choice.Options.Select(o => o.Id == option.Id ? option : o).ToList() }));
    }

    public void RemoveOption(string choiceId, string optionId)
    {
        var choice = RequireChoice(_graph, choiceId);
        RequireOption(choice, optionId);
        Edit($"Remove option '{optionId}'", new[] { choiceId },
            graph => ReplaceInGraph(graph, choice with { Options = choice.Options.Where(o => o.Id != optionId).ToList() }));
    }

    /// <summary>Moves an option to <paramref name="newIndex"/> (0 to count - 1).</summary>
    public void MoveOption(string choiceId, string optionId, int newIndex)
    {
        var choice = RequireChoice(_graph, choiceId);
        var option = RequireOption(choice, optionId);
        if (newIndex < 0 || newIndex >= choice.Options.Count)
            throw new DialogException($"Index {newIndex} is out of range for the {choice.Options.Count} options of '{choiceId}'.");
        var list = choice.Options.Where(o => o.Id != optionId).ToList();
        list.Insert(newIndex, option);
        Edit($"Move option '{optionId}'", new[] { choiceId }, graph => ReplaceInGraph(graph, choice with { Options = list }));
    }

    // ---- routes

    /// <summary>Appends a route to a branch. A null target adds an unconnected route.</summary>
    public void AddRoute(string branchId, ConditionExpr condition, string? target)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var g = _graph;
        var branch = RequireBranch(g, branchId);
        RequireTarget(g, target);
        Edit($"Add route to '{branchId}'", Related(branchId, target),
            graph => ReplaceInGraph(graph, branch with { Routes = branch.Routes.Append(new BranchRoute(condition, target ?? "")).ToList() }));
    }

    public void ReplaceRoute(string branchId, int index, BranchRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        var g = _graph;
        var branch = RequireBranch(g, branchId);
        RequireRouteIndex(branch, index);
        RequireTarget(g, route.Target);
        Edit($"Edit route {index} of '{branchId}'", Related(branchId, route.Target),
            graph => ReplaceInGraph(graph, branch with { Routes = branch.Routes.Select((r, i) => i == index ? route : r).ToList() }));
    }

    public void RemoveRoute(string branchId, int index)
    {
        var branch = RequireBranch(_graph, branchId);
        RequireRouteIndex(branch, index);
        Edit($"Remove route {index} of '{branchId}'", new[] { branchId },
            graph => ReplaceInGraph(graph, branch with { Routes = branch.Routes.Where((_, i) => i != index).ToList() }));
    }

    // ---- helpers

    private static IEnumerable<string> Related(string nodeId, string? target) =>
        string.IsNullOrEmpty(target) ? new[] { nodeId } : new[] { nodeId, target };

    private static ChoiceNode RequireChoice(DialogGraph g, string id) =>
        RequireNode(g, id) as ChoiceNode ?? throw new DialogException($"Node '{id}' is not a choice node.");

    private static BranchNode RequireBranch(DialogGraph g, string id) =>
        RequireNode(g, id) as BranchNode ?? throw new DialogException($"Node '{id}' is not a branch node.");

    private static DialogOption RequireOption(ChoiceNode choice, string optionId) =>
        choice.Options.FirstOrDefault(o => o.Id == optionId)
        ?? throw new DialogException($"Choice '{choice.Id}' has no option '{optionId}'.");

    private static void RequireRouteIndex(BranchNode branch, int index)
    {
        if (index < 0 || index >= branch.Routes.Count)
            throw new DialogException($"Branch '{branch.Id}' has no route {index} (it has {branch.Routes.Count}).");
    }

    private static HashSet<string> AllOptionIds(DialogGraph g) =>
        g.Nodes.OfType<ChoiceNode>().SelectMany(c => c.Options).Select(o => o.Id).ToHashSet();

    private static string NextOptionId(ISet<string> used)
    {
        for (var n = 1; ; n++)
        {
            var id = $"opt_{n}";
            if (used.Add(id)) return id;
        }
    }
}
