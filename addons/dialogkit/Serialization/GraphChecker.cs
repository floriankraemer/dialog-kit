using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;

namespace DialogKit.Serialization;

/// <summary>Runs all checks for one graph and collects the issues.</summary>
internal sealed class GraphChecker
{
    private readonly DialogGraph _graph;
    private readonly IDialogContentProvider _content;
    private readonly IHandlerRegistry _registry;
    private readonly ValidationOptions _options;
    private readonly List<ValidationIssue> _issues = new();
    private readonly Dictionary<string, DialogNode> _nodes = new(StringComparer.Ordinal);

    public GraphChecker(DialogGraph graph, IDialogContentProvider content, IHandlerRegistry registry, ValidationOptions options)
    {
        _graph = graph;
        _content = content;
        _registry = registry;
        _options = options;
    }

    public IReadOnlyList<ValidationIssue> Run()
    {
        CheckEntryAndDuplicates();
        CheckGraphCharacter();
        foreach (var node in _graph.Nodes) CheckNode(node);
        CheckDuplicateOptionIds();
        CheckReachability();
        return _issues;
    }

    private void Add(IssueSeverity severity, string code, string message, string? nodeId = null, string? optionId = null, string? characterId = null) =>
        _issues.Add(new ValidationIssue(severity, code, message) { GraphId = _graph.Id, NodeId = nodeId, OptionId = optionId, CharacterId = characterId });

    #region Structure

    private void CheckEntryAndDuplicates()
    {
        foreach (var node in _graph.Nodes)
        {
            if (_nodes.TryAdd(node.Id, node)) continue;
            Add(IssueSeverity.Error, "duplicate_node_id", $"Node id '{node.Id}' is used more than once.", node.Id);
        }
        if (!_nodes.ContainsKey(_graph.EntryNodeId))
            Add(IssueSeverity.Error, "missing_entry", $"Entry node '{_graph.EntryNodeId}' does not exist.");
    }

    private void CheckGraphCharacter()
    {
        if (_graph.CharacterId is not null && _content.GetCharacter(_graph.CharacterId) is null)
            Add(IssueSeverity.Error, "unknown_character", $"Graph character '{_graph.CharacterId}' does not exist.", characterId: _graph.CharacterId);
    }

    private void CheckDuplicateOptionIds()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var choice in _graph.Nodes.OfType<ChoiceNode>())
            foreach (var option in choice.Options)
                if (!seen.Add(option.Id))
                    Add(IssueSeverity.Error, "duplicate_option_id", $"Option id '{option.Id}' is used more than once in the graph.", choice.Id, option.Id);
    }

    #endregion

    #region Nodes

    private void CheckNode(DialogNode node)
    {
        switch (node)
        {
            case LineNode l:
                CheckSpeaker(l.Id, l.Speaker);
                CheckText(l.Id, null, l.Text);
                CheckNext(l.Id, l.Next);
                break;
            case ChoiceNode c:
                CheckChoice(c);
                break;
            case BranchNode b:
                foreach (var route in b.Routes)
                {
                    CheckCondition(b.Id, null, route.Condition);
                    CheckTarget(b.Id, null, route.Target);
                }
                CheckTarget(b.Id, null, b.DefaultTarget);
                break;
            case ActionNode a:
                CheckEffects(a.Id, null, a.Effects);
                CheckNext(a.Id, a.Next);
                break;
            case JumpNode j:
                CheckJump(j);
                break;
            case AiLineNode ai:
                CheckSpeaker(ai.Id, ai.Speaker);
                if (ai.Fallback.Fallback.Length == 0)
                    Add(IssueSeverity.Warning, "ai_line_without_fallback", "AI line has no authored fallback text.", ai.Id);
                CheckText(ai.Id, null, ai.Fallback);
                CheckNext(ai.Id, ai.Next);
                break;
            case CustomNode cu:
                CheckCustom(cu);
                CheckNext(cu.Id, cu.Next);
                break;
        }
    }

    private void CheckChoice(ChoiceNode c)
    {
        if (c.Options.Count == 0) Add(IssueSeverity.Error, "empty_choice", "Choice has no options.", c.Id);
        if (c.Prompt is not null) CheckText(c.Id, null, c.Prompt);
        foreach (var o in c.Options)
        {
            CheckText(c.Id, o.Id, o.Text);
            if (o.DisabledReason is not null) CheckText(c.Id, o.Id, o.DisabledReason);
            if (o.Condition is not null) CheckCondition(c.Id, o.Id, o.Condition);
            CheckEffects(c.Id, o.Id, o.Effects);
            CheckTarget(c.Id, o.Id, o.Target);
        }
    }

    private void CheckJump(JumpNode j)
    {
        var graph = j.GraphId is null || j.GraphId == _graph.Id ? _graph : _content.GetGraph(j.GraphId);
        if (graph is null)
        {
            Add(IssueSeverity.Error, "jump_target_missing", $"Jump to unknown graph '{j.GraphId}'.", j.Id);
            return;
        }
        if (j.NodeId is not null && graph.FindNode(j.NodeId) is null)
            Add(IssueSeverity.Error, "jump_target_missing", $"Jump to unknown node '{j.NodeId}' in graph '{graph.Id}'.", j.Id);
    }

    private void CheckCustom(CustomNode node)
    {
        var handler = _registry.GetNode(node.Type);
        if (handler is null)
        {
            Add(IssueSeverity.Error, "unknown_node_handler", $"No node handler registered for '{node.Type}'.", node.Id);
            return;
        }
        CheckParams(handler, node.Params, node.Id, null);
    }

    private void CheckSpeaker(string nodeId, string? speaker)
    {
        if (speaker is null or Speakers.Player or Speakers.Narrator) return;
        if (_content.GetCharacter(speaker) is null)
            Add(IssueSeverity.Error, "unknown_character", $"Speaker '{speaker}' does not exist.", nodeId, characterId: speaker);
    }

    private void CheckNext(string nodeId, string? next)
    {
        if (next is null) Add(IssueSeverity.Info, "implicit_end", "Node has no next node; the dialog ends here.", nodeId);
        else CheckTarget(nodeId, null, next);
    }

    private void CheckTarget(string nodeId, string? optionId, string? target)
    {
        if (target is not null && !_nodes.ContainsKey(target))
            Add(IssueSeverity.Error, "dangling_target", $"Target node '{target}' does not exist.", nodeId, optionId);
    }

    #endregion

    #region Handlers and params

    private void CheckCondition(string nodeId, string? optionId, ConditionExpr expr)
    {
        switch (expr)
        {
            case AllCondition a: foreach (var i in a.Items) CheckCondition(nodeId, optionId, i); break;
            case AnyCondition a: foreach (var i in a.Items) CheckCondition(nodeId, optionId, i); break;
            case NotCondition n: CheckCondition(nodeId, optionId, n.Item); break;
            case LeafCondition leaf:
                var handler = _registry.GetCondition(leaf.Type);
                if (handler is null) Add(IssueSeverity.Error, "unknown_condition", $"No condition registered for '{leaf.Type}'.", nodeId, optionId);
                else CheckParams(handler, leaf.Params, nodeId, optionId);
                break;
        }
    }

    private void CheckEffects(string nodeId, string? optionId, IReadOnlyList<EffectDef> effects)
    {
        foreach (var e in effects)
        {
            var handler = _registry.GetEffect(e.Type);
            if (handler is null) Add(IssueSeverity.Error, "unknown_effect", $"No effect registered for '{e.Type}'.", nodeId, optionId);
            else CheckParams(handler, e.Params, nodeId, optionId);
        }
    }

    private void CheckParams(IHandlerInfo handler, ParamBag values, string nodeId, string? optionId)
    {
        foreach (var spec in handler.Schema.Params.Where(p => p.Required && !values.ContainsKey(p.Name)))
            Add(IssueSeverity.Error, "missing_param", $"'{handler.Type}' requires parameter '{spec.Name}'.", nodeId, optionId);
    }

    #endregion

    #region Text

    private void CheckText(string nodeId, string? optionId, LocalizedText text)
    {
        if (text.Key.Length == 0)
        {
            if (text.Fallback.Length > 0)
                Add(IssueSeverity.Info, "missing_key", "Text has no localization key.", nodeId, optionId);
            return;
        }
        if (_options.Localizer is null) return;
        foreach (var locale in _options.Locales.Where(l => !_options.Localizer.HasKey(text.Key, l)))
            Add(IssueSeverity.Warning, "missing_translation", $"Key '{text.Key}' has no translation for '{locale}'.", nodeId, optionId);
    }

    #endregion

    #region Reachability

    private void CheckReachability()
    {
        if (!_nodes.TryGetValue(_graph.EntryNodeId, out var entry)) return;
        var visited = new HashSet<string>(StringComparer.Ordinal) { entry.Id };
        var queue = new Queue<DialogNode>();
        queue.Enqueue(entry);
        while (queue.Count > 0)
            foreach (var target in Successors(queue.Dequeue()))
                if (target is not null && _nodes.TryGetValue(target, out var next) && visited.Add(target))
                    queue.Enqueue(next);

        foreach (var node in _graph.Nodes.Where(n => !visited.Contains(n.Id)))
            Add(IssueSeverity.Warning, "unreachable_node", $"Node '{node.Id}' cannot be reached from the entry node.", node.Id);
    }

    private IEnumerable<string?> Successors(DialogNode node) => node switch
    {
        LineNode l => new[] { l.Next },
        ActionNode a => new[] { a.Next },
        AiLineNode ai => new[] { ai.Next },
        CustomNode c => new[] { c.Next },
        ChoiceNode c => c.Options.Select(o => o.Target),
        BranchNode b => b.Routes.Select(r => (string?)r.Target).Append(b.DefaultTarget),
        JumpNode j when j.GraphId is null || j.GraphId == _graph.Id => new[] { j.NodeId ?? _graph.EntryNodeId },
        _ => Array.Empty<string?>(),
    };

    #endregion
}
