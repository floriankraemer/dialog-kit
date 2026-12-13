#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using Godot;

namespace DialogKit.Editor;

/// <summary>The "Validate" tab: lists validation issues with severity icons; clicking one raises <see cref="IssueActivated"/>.</summary>
[Tool]
public partial class ValidatePanel : VBoxContainer
{
    private readonly Label _summary = new() { Name = "summary" };
    private readonly ItemList _list = new() { Name = "issues", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, EditorUi.Px(160)) };
    private readonly Button _run = new() { Name = "run_validation", Text = "Validate all" };
    private IReadOnlyList<ValidationIssue> _issues = Array.Empty<ValidationIssue>();

    public ValidatePanel()
    {
        Name = "Validate";
        AddChild(_run);
        AddChild(_summary);
        AddChild(_list);
        _list.ItemSelected += i => Activate((int)i);
        _summary.Text = "Not validated yet.";
    }

    /// <summary>Raised when the user clicks an issue.</summary>
    public event Action<ValidationIssue>? IssueActivated;

    /// <summary>Raised when the user presses "Validate all".</summary>
    public event Action? RunRequested
    {
        add => _run.Pressed += value!;
        remove => _run.Pressed -= value!;
    }

    /// <summary>The issues currently listed.</summary>
    public IReadOnlyList<ValidationIssue> Issues => _issues;

    /// <summary>The list control (one item per issue).</summary>
    public ItemList List => _list;

    /// <summary>Replaces the listed issues, errors first.</summary>
    public void Show(IReadOnlyList<ValidationIssue> issues)
    {
        _issues = issues.OrderByDescending(i => i.Severity).ToList();
        _list.Clear();
        foreach (var issue in _issues)
        {
            var where = issue.GraphId is null ? "" : issue.GraphId + (issue.NodeId is null ? "" : "/" + issue.NodeId) + ": ";
            var index = _list.AddItem($"{issue.Code}  {where}{issue.Message}", Icon(issue.Severity));
            _list.SetItemTooltip(index, issue.Message);
        }
        var errors = _issues.Count(i => i.Severity == IssueSeverity.Error);
        var warnings = _issues.Count(i => i.Severity == IssueSeverity.Warning);
        _summary.Text = _issues.Count == 0 ? "No issues." : $"{errors} error(s), {warnings} warning(s), {_issues.Count - errors - warnings} info";
    }

    /// <summary>Same as clicking item <paramref name="index"/>.</summary>
    internal void Activate(int index)
    {
        if (index >= 0 && index < _issues.Count) IssueActivated?.Invoke(_issues[index]);
    }

    private static Texture2D Icon(IssueSeverity severity)
    {
        var color = severity switch
        {
            IssueSeverity.Error => new Color(0.9f, 0.3f, 0.3f),
            IssueSeverity.Warning => new Color(0.95f, 0.75f, 0.2f),
            _ => new Color(0.4f, 0.65f, 0.95f),
        };
        var image = Image.CreateEmpty(12, 12, false, Image.Format.Rgba8);
        image.Fill(color);
        return ImageTexture.CreateFromImage(image);
    }
}
#endif
