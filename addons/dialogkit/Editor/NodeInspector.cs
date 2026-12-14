#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Localization;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// The "Node" form: edits the selected node of a <see cref="GraphEditor"/> (id, comment and the fields of its kind).
/// Every change goes through the editor's operations, so it is one undo step.
/// </summary>
[Tool]
public partial class NodeInspector : FormBase
{
    private GraphEditor? _editor;
    private EditorServices? _svc;
    private string? _nodeId;

    public NodeInspector()
    {
        Name = "Node";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    /// <summary>The node being edited, or null.</summary>
    public string? NodeId => _nodeId;

    internal void Bind(GraphEditor? editor, EditorServices services)
    {
        _editor = editor;
        _svc = services;
        _nodeId = editor?.SelectedNodeId;
        Rebuild();
    }

    /// <summary>Shows the form for <paramref name="nodeId"/> (null shows a hint).</summary>
    public void ShowNode(string? nodeId)
    {
        _nodeId = nodeId;
        Rebuild();
    }

    private DialogGraph? Graph => _editor?.Graph;

    private DialogNode? Node => _nodeId is null ? null : Graph?.FindNode(_nodeId);

    protected override void Build()
    {
        if (_editor is null || _svc is null) return;
        var node = Node;
        if (node is null)
        {
            AddChild(EditorUi.Note("Select a node to edit it."));
            return;
        }
        AddChild(EditorUi.Header(node is CustomNode cn ? "custom: " + cn.Type : node.Kind));
        AddChild(EditorUi.Row("id", EditorUi.Line("id", node.Id, Rename, "node id")));
        AddChild(EditorUi.Row("comment", EditorUi.Multi("comment", node.Comment, v => Edit<DialogNode>(n => n with { Comment = v }), 40)));
        var entryRow = new HBoxContainer();
        entryRow.AddChild(EditorUi.Btn("set_entry", Graph!.EntryNodeId == node.Id ? "Entry node" : "Set as entry", () => Run(() => _editor.SetEntry(node.Id), rebuild: true)));
        entryRow.AddChild(EditorUi.Btn("delete_node", "Delete node", () => Run(() => _editor.RemoveNode(node.Id))));
        ((Button)entryRow.GetChild(0)).Disabled = Graph.EntryNodeId == node.Id;
        AddChild(entryRow);
        AddChild(new HSeparator());
        switch (node)
        {
            case LineNode l: BuildLine(l); break;
            case ChoiceNode c: BuildChoice(c); break;
            case BranchNode b: BuildBranch(b); break;
            case ActionNode a: BuildAction(a); break;
            case JumpNode j: BuildJump(j); break;
            case AiLineNode ai: BuildAiLine(ai); break;
            case EndNode e: BuildEnd(e); break;
            case CustomNode cu: BuildCustom(cu); break;
        }
    }

    // ---- shared helpers

    private void Edit<TNode>(Func<TNode, TNode> change) where TNode : DialogNode
    {
        if (_editor is null || Node is not TNode node) return;
        Run(() => _editor.ReplaceNode(change(node)));
    }

    private void Rename(string newId)
    {
        if (_editor is null || _nodeId is null) return;
        var old = _nodeId;
        Run(() =>
        {
            var id = newId.Trim();
            var wasSelected = _editor.SelectedNodeId == old;
            if (wasSelected) _editor.SelectedNodeId = id;
            try
            {
                _editor.RenameNode(old, id);
            }
            catch (DialogException)
            {
                if (wasSelected) _editor.SelectedNodeId = old;
                throw;
            }
            _nodeId = id;
        }, rebuild: true);
    }

    private IReadOnlyList<string> Speakers()
    {
        var list = new List<string> { Core.Speakers.Player, Core.Speakers.Narrator };
        list.AddRange(_svc!.CharacterIds);
        return list;
    }

    private Control NextPicker(string? next, string name = "next")
    {
        var node = Node!;
        return EditorUi.Row(name, EditorUi.Picker(name, _svc!.NodeIds, next,
            target => Run(() => _editor!.Connect(node.Id, GraphPorts.Next, target))));
    }

    private Control SpeakerPicker(string? speaker, Func<DialogNode, string?, DialogNode> set) =>
        EditorUi.Row("speaker", EditorUi.Picker("speaker", Speakers(), speaker, s => Edit<DialogNode>(n => set(n, s)), noneText: "(graph character)"));

    private string GraphId => Graph!.Id;

    private VoiceField VoiceFor(string name, string? current, Func<string> textKey, Func<string?> speaker, string nodeId, string? optionId, Action<string?> commit) =>
        new(name, "voice", current,
            o => new VoiceRequest(textKey(), _svc!.PreviewLocale(), speaker() ?? Graph?.CharacterId ?? "", GraphId, nodeId, optionId, o),
            _svc!.PreviewLocale, commit);

    private void AddLocalized(string name, string label, LocalizedText value, Action<LocalizedText> commit, Func<string>? autoKey) =>
        AddChild(new LocalizedTextField(name, label, value, commit, autoKey));

    // ---- kinds

    private void BuildLine(LineNode n)
    {
        AddChild(SpeakerPicker(n.Speaker, (x, s) => ((LineNode)x) with { Speaker = s }));
        AddLocalized("text", "text", n.Text, t => Edit<LineNode>(x => x with { Text = t }), () => LocalizationKeys.Line(GraphId, n.Id));
        AddChild(VoiceFor("voice", n.Voice, () => (Node as LineNode)?.Text.Key ?? "", () => (Node as LineNode)?.Speaker, n.Id, null, v => Edit<LineNode>(x => x with { Voice = v })));
        AddChild(NextPicker(n.Next));
    }

    private void BuildAiLine(AiLineNode n)
    {
        AddChild(SpeakerPicker(n.Speaker, (x, s) => ((AiLineNode)x) with { Speaker = s }));
        AddChild(new Label { Text = "instruction" });
        AddChild(EditorUi.Multi("instruction", n.Instruction, v => Edit<AiLineNode>(x => x with { Instruction = v }), 80));
        AddLocalized("fallback", "fallback text (used without AI)", n.Fallback, t => Edit<AiLineNode>(x => x with { Fallback = t }), () => LocalizationKeys.Line(GraphId, n.Id));
        AddChild(VoiceFor("voice", n.Voice, () => (Node as AiLineNode)?.Fallback.Key ?? "", () => (Node as AiLineNode)?.Speaker, n.Id, null, v => Edit<AiLineNode>(x => x with { Voice = v })));
        var tokens = new SpinBox { Name = "max_tokens", MinValue = 1, MaxValue = 4000, Step = 1, Value = n.MaxTokens };
        tokens.ValueChanged += v => Edit<AiLineNode>(x => x with { MaxTokens = (int)v });
        AddChild(EditorUi.Row("max tokens", tokens));
        AddChild(NextPicker(n.Next));
    }

    private void BuildAction(ActionNode n)
    {
        AddChild(new EffectsField(_svc!, "effects", "effects", n.Effects, v => Edit<ActionNode>(x => x with { Effects = v })));
        AddChild(new EventsField("events", "events", n.Events, v => Edit<ActionNode>(x => x with { Events = v })));
        AddChild(NextPicker(n.Next));
    }

    private void BuildEnd(EndNode n)
    {
        AddChild(EditorUi.Row("outcome", EditorUi.Line("outcome", n.Outcome ?? "", v => Edit<EndNode>(x => x with { Outcome = string.IsNullOrWhiteSpace(v) ? null : v.Trim() }), "outcome id")));
        AddChild(new EventsField("events", "events", n.Events, v => Edit<EndNode>(x => x with { Events = v })));
    }

    private void BuildJump(JumpNode n)
    {
        var graphs = _svc!.GraphIds;
        var nodeHost = new HBoxContainer();
        void ShowNodes(string? graphId)
        {
            EditorUi.ClearChildren(nodeHost);
            var targets = graphId is null || graphId == GraphId
                ? _svc.NodeIds
                : _svc.Content().GetGraph(graphId)?.Nodes.Select(x => x.Id).ToList() ?? new List<string>();
            nodeHost.AddChild(EditorUi.Picker("jump_node", targets, graphId == n.GraphId ? n.NodeId : null,
                id => Run(() => _editor!.SetJump(n.Id, graphId, id)), noneText: "(entry)"));
        }
        AddChild(EditorUi.Row("graph", EditorUi.Picker("jump_graph", graphs, n.GraphId, g =>
        {
            Run(() => _editor!.SetJump(n.Id, g, null));
            ShowNodes(g);
        }, noneText: "(this graph)")));
        var nodeRow = EditorUi.Row("node", nodeHost);
        AddChild(nodeRow);
        ShowNodes(n.GraphId);
    }

    private void BuildCustom(CustomNode n)
    {
        var handler = _svc!.Registry.GetNode(n.Type);
        if (handler is null)
        {
            AddChild(EditorUi.Note($"No node handler '{n.Type}' is registered. Its parameters are kept as they are."));
            return;
        }
        AddChild(EditorUi.Note(handler.Description));
        ParamForm? form = null;
        form = new ParamForm(_svc, handler.Schema, n.Params, () =>
        {
            try
            {
                var bag = form!.Collect();
                Edit<CustomNode>(x => x with { Params = bag });
            }
            catch (DialogException e)
            {
                Run(() => throw e);
            }
        });
        form.Name = "params";
        AddChild(form);
        AddChild(NextPicker(n.Next));
    }

    private void BuildBranch(BranchNode n)
    {
        for (var i = 0; i < n.Routes.Count; i++)
        {
            var index = i;
            var route = n.Routes[i];
            AddChild(new HSeparator());
            var head = new HBoxContainer();
            head.AddChild(new Label { Text = $"route {i}", SizeFlagsHorizontal = SizeFlags.ExpandFill });
            head.AddChild(EditorUi.Btn($"route_{i}_remove", "Remove", () => Run(() => _editor!.RemoveRoute(n.Id, index), rebuild: true)));
            AddChild(head);
            AddChild(new ConditionField(_svc!, $"route_{i}_condition", "condition", route.Condition, c =>
                Run(() => _editor!.ReplaceRoute(n.Id, index, ((BranchNode)Node!).Routes[index] with { Condition = c ?? new AllCondition(Array.Empty<ConditionExpr>()) }))));
            AddChild(EditorUi.Row("target", EditorUi.Picker($"route_{i}_target", _svc!.NodeIds, route.Target.Length == 0 ? null : route.Target,
                t => Run(() => _editor!.Connect(n.Id, GraphPorts.RoutePrefix + index, t)))));
        }
        AddChild(EditorUi.Btn("add_route", "Add route", () => Run(() => _editor!.AddRoute(n.Id, new AllCondition(Array.Empty<ConditionExpr>()), null), rebuild: true)));
        AddChild(new HSeparator());
        AddChild(EditorUi.Row("default", EditorUi.Picker("default_target", _svc!.NodeIds, n.DefaultTarget,
            t => Run(() => _editor!.Connect(n.Id, GraphPorts.Default, t)))));
    }

    private void BuildChoice(ChoiceNode n)
    {
        AddLocalized("prompt", "prompt (optional)", n.Prompt ?? LocalizedText.Empty,
            t => Edit<ChoiceNode>(x => x with { Prompt = t.IsEmpty ? null : t }), () => LocalizationKeys.Prompt(GraphId, n.Id));
        AddChild(VoiceFor("prompt_voice", n.PromptVoice, () => (Node as ChoiceNode)?.Prompt?.Key ?? "", () => null, n.Id, null, v => Edit<ChoiceNode>(x => x with { PromptVoice = v })));
        for (var i = 0; i < n.Options.Count; i++) BuildOption(n, n.Options[i], i);
        AddChild(new HSeparator());
        AddChild(EditorUi.Btn("add_option", "Add option", () => Run(() => _editor!.AddOption(n.Id), rebuild: true)));
    }

    private void BuildOption(ChoiceNode n, DialogOption o, int index)
    {
        var p = "opt_" + o.Id;
        void Replace(Func<DialogOption, DialogOption> change) => Run(() =>
        {
            var current = (Node as ChoiceNode)?.Options.FirstOrDefault(x => x.Id == o.Id);
            if (current is not null) _editor!.ReplaceOption(n.Id, change(current));
        });

        AddChild(new HSeparator());
        var head = new HBoxContainer();
        head.AddChild(new Label { Text = $"option {o.Id}", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        head.AddChild(EditorUi.Btn(p + "_up", "Up", () => Run(() => _editor!.MoveOption(n.Id, o.Id, index - 1), rebuild: true)));
        head.AddChild(EditorUi.Btn(p + "_down", "Down", () => Run(() => _editor!.MoveOption(n.Id, o.Id, index + 1), rebuild: true)));
        head.AddChild(EditorUi.Btn(p + "_remove", "Remove", () => Run(() => _editor!.RemoveOption(n.Id, o.Id), rebuild: true)));
        ((Button)head.GetChild(1)).Disabled = index == 0;
        ((Button)head.GetChild(2)).Disabled = index == n.Options.Count - 1;
        AddChild(head);
        AddChild(new LocalizedTextField(p + "_text", "text", o.Text, t => Replace(x => x with { Text = t }), () => LocalizationKeys.Option(GraphId, n.Id, o.Id)));
        AddChild(VoiceFor(p + "_voice", o.Voice, () => (Node as ChoiceNode)?.Options.FirstOrDefault(x => x.Id == o.Id)?.Text.Key ?? "", () => null, n.Id, o.Id, v => Replace(x => x with { Voice = v })));
        AddChild(EditorUi.Row("target", EditorUi.Picker(p + "_target", _svc!.NodeIds, o.Target,
            t => Run(() => _editor!.Connect(n.Id, GraphPorts.OptionPrefix + o.Id, t)))));
        AddChild(EditorUi.Check(p + "_once", "once only", o.OnceOnly, on => Replace(x => x with { OnceOnly = on })));
        var visibility = new OptionButton { Name = p + "_visibility" };
        visibility.AddItem("hide when condition fails");
        visibility.AddItem("show disabled");
        visibility.Select((int)o.Visibility);
        visibility.ItemSelected += i => Replace(x => x with { Visibility = (OptionVisibility)(int)i });
        AddChild(EditorUi.Row("visibility", visibility));
        AddChild(new LocalizedTextField(p + "_disabled", "disabled reason", o.DisabledReason ?? LocalizedText.Empty,
            t => Replace(x => x with { DisabledReason = t.IsEmpty ? null : t }), () => LocalizationKeys.OptionDisabled(GraphId, n.Id, o.Id)));
        AddChild(new ConditionField(_svc!, p + "_condition", "condition", o.Condition, c => Replace(x => x with { Condition = c })));
        AddChild(new EffectsField(_svc!, p + "_effects", "effects", o.Effects, v => Replace(x => x with { Effects = v })));
        AddChild(new EventsField(p + "_events", "events", o.Events, v => Replace(x => x with { Events = v })));
    }
}
#endif
