#if TOOLS
using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Edits an optional <see cref="ConditionExpr"/>: a summary line, a JSON box (<see cref="DialogJsonFragments"/> format, empty = always)
/// and a "simple" form that builds one leaf condition from a registered handler. Parse errors are shown, never thrown.
/// </summary>
[Tool]
internal sealed partial class ConditionField : VBoxContainer
{
    private readonly EditorServices _svc;
    private readonly string _name;
    private readonly Action<ConditionExpr?> _commit;
    private readonly Label _summary;
    private readonly TextEdit _json;
    private readonly Label _error;
    private readonly VBoxContainer _simple;
    private ParamForm? _form;

    public ConditionField(EditorServices svc, string name, string label, ConditionExpr? value, Action<ConditionExpr?> commit)
    {
        _svc = svc;
        _name = name;
        _commit = commit;
        Name = name + "_field";
        AddChild(new Label { Text = label });
        _summary = new Label { Name = name + "_summary", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(100, 0) };
        AddChild(_summary);
        _json = EditorUi.Multi(name + "_json", ToJson(value), OnJsonCommitted, 110);
        AddChild(_json);
        _error = EditorUi.ErrorLabel(name + "_error");
        AddChild(_error);

        var buttons = new HBoxContainer();
        buttons.AddChild(EditorUi.Btn(name + "_clear", "Always (clear)", () => Apply(null)));
        var toggle = new CheckButton { Name = name + "_simple_toggle", Text = "simple" };
        buttons.AddChild(toggle);
        AddChild(buttons);
        _simple = new VBoxContainer { Name = name + "_simple", Visible = false };
        toggle.Toggled += on => _simple.Visible = on;
        BuildSimple();
        AddChild(_simple);
        ShowSummary(value);
    }

    private static string ToJson(ConditionExpr? value) => value is null ? "" : EditorUi.Indented(DialogJsonFragments.WriteCondition(value));

    private void ShowSummary(ConditionExpr? value) => _summary.Text = "if: " + ConditionFormatter.Format(value);

    private void Apply(ConditionExpr? value)
    {
        EditorUi.SetError(_error, null);
        _json.Text = ToJson(value);
        ShowSummary(value);
        _commit(value);
    }

    private void OnJsonCommitted(string text)
    {
        try
        {
            ConditionExpr? value = string.IsNullOrWhiteSpace(text) ? null : DialogJsonFragments.ReadCondition(JsonNode.Parse(text));
            EditorUi.SetError(_error, null);
            ShowSummary(value);
            _commit(value);
        }
        catch (Exception e) when (e is JsonException or DialogException)
        {
            EditorUi.SetError(_error, e.Message);
        }
    }

    private void BuildSimple()
    {
        var types = _svc.Registry.Conditions.Select(c => c.Type).OrderBy(t => t, StringComparer.Ordinal).ToList();
        var formHost = new VBoxContainer { Name = _name + "_simple_form" };
        void Show(string? type)
        {
            EditorUi.ClearChildren(formHost);
            _form = null;
            var handler = type is null ? null : _svc.Registry.GetCondition(type);
            if (handler is null) return;
            formHost.AddChild(EditorUi.Note(handler.Description));
            _form = new ParamForm(_svc, handler.Schema, null);
            formHost.AddChild(_form);
        }
        var type = types.FirstOrDefault();
        var picker = EditorUi.Picker(_name + "_type", types, type, t =>
        {
            type = t;
            Show(t);
        }, allowNone: false);
        _simple.AddChild(EditorUi.Row("type", picker));
        _simple.AddChild(formHost);
        _simple.AddChild(EditorUi.Btn(_name + "_apply", "Set as condition", () =>
        {
            if (type is null || _form is null) return;
            try
            {
                Apply(new LeafCondition(type, _form.Collect()));
            }
            catch (DialogException e)
            {
                EditorUi.SetError(_error, e.Message);
            }
        }));
        Show(type);
    }
}
#endif
