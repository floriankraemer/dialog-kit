#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// The "Preview" tab: edits the simulated player's context (one <c>key=value</c> per line), plays the open graph with a
/// <see cref="PreviewSimulator"/> and shows the transcript, the current choices and the events published so far.
/// </summary>
[Tool]
public partial class PreviewPanel : VBoxContainer
{
    private readonly TextEdit _standing = new() { Name = "ctx_standing", PlaceholderText = "character standing, one per line:\nelder=20", CustomMinimumSize = new Vector2(0, EditorUi.Px(64)) };
    private readonly TextEdit _factions = new() { Name = "ctx_factions", PlaceholderText = "faction standing:\nguild=15", CustomMinimumSize = new Vector2(0, EditorUi.Px(64)) };
    private readonly TextEdit _quests = new() { Name = "ctx_quests", PlaceholderText = "quest states (not_started, active, completed, failed):\nq1=active", CustomMinimumSize = new Vector2(0, EditorUi.Px(64)) };
    private readonly TextEdit _variables = new() { Name = "ctx_variables", PlaceholderText = "variables, scope.name=JSON (global, player, character, dialog):\nplayer.met=true", CustomMinimumSize = new Vector2(0, EditorUi.Px(64)) };
    private readonly LineEdit _locale = new() { Name = "ctx_locale", Text = "en" };
    private readonly Label _error = EditorUi.ErrorLabel("preview_error");
    private readonly RichTextLabel _transcript = new() { Name = "transcript", FitContent = false, CustomMinimumSize = new Vector2(0, EditorUi.Px(150)), SizeFlagsVertical = SizeFlags.ExpandFill, ScrollFollowing = true };
    private readonly VBoxContainer _choices = new() { Name = "choices" };
    private readonly Button _continue = new() { Name = "preview_continue", Text = "Continue", Disabled = true };
    private readonly ItemList _events = new() { Name = "event_log", CustomMinimumSize = new Vector2(0, EditorUi.Px(80)) };
    private Func<IDialogContentProvider>? _content;
    private IHandlerRegistry? _registry;
    private Func<string?>? _graphId;
    private Func<string?>? _selectedNode;
    private PreviewSimulator? _sim;

    public PreviewPanel()
    {
        Name = "Preview";
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(EditorUi.Header("Context"));
        foreach (var (label, edit) in new[] { ("standing", _standing), ("faction standing", _factions), ("quests", _quests), ("variables", _variables) })
        {
            AddChild(new Label { Text = label });
            AddChild(edit);
        }
        AddChild(EditorUi.Row("locale", _locale));
        AddChild(_error);
        var buttons = new HBoxContainer();
        buttons.AddChild(EditorUi.Btn("preview_start", "Start", () => _ = SafeAsync(() => StartAsync())));
        buttons.AddChild(EditorUi.Btn("preview_start_selected", "Start at selected", () => _ = SafeAsync(() => StartAsync(true))));
        buttons.AddChild(EditorUi.Btn("preview_restart", "Restart", () => _ = SafeAsync(() => StartAsync(_startedFromSelected))));
        AddChild(buttons);
        AddChild(_transcript);
        AddChild(_choices);
        _continue.Pressed += () => _ = SafeAsync(ContinueAsync);
        AddChild(_continue);
        AddChild(EditorUi.Header("Events"));
        AddChild(_events);
    }

    private bool _startedFromSelected;

    /// <summary>Raised with the node the preview is at (null when finished or reset).</summary>
    public event Action<string?>? CurrentNodeChanged;

    /// <summary>The transcript as plain text, one entry per line.</summary>
    public string TranscriptText { get; private set; } = "";

    /// <summary>The buttons currently offered as choices.</summary>
    public IReadOnlyList<Button> ChoiceButtons => _choices.GetChildren().OfType<Button>().ToList();

    /// <summary>The Continue button.</summary>
    public Button ContinueButton => _continue;

    /// <summary>Names of the events published in the current run.</summary>
    public IReadOnlyList<string> EventNames => _sim?.Events.Names ?? Array.Empty<string>();

    /// <summary>The inline error (empty when none).</summary>
    public string ErrorText => _error.Visible ? _error.Text : "";

    /// <summary>The step being shown, or null before start.</summary>
    public DialogStep? CurrentStep => _sim?.Current;

    /// <summary>The context edits, for tests and tools to fill.</summary>
    public (TextEdit Standing, TextEdit Factions, TextEdit Quests, TextEdit Variables, LineEdit Locale) ContextEditors => (_standing, _factions, _quests, _variables, _locale);

    internal void Bind(Func<IDialogContentProvider> content, IHandlerRegistry registry, Func<string?> graphId, Func<string?> selectedNode)
    {
        _content = content;
        _registry = registry;
        _graphId = graphId;
        _selectedNode = selectedNode;
        Reset();
    }

    /// <summary>Starts the open graph at its entry (or at the selected node) with the configured context.</summary>
    public async Task StartAsync(bool fromSelected = false)
    {
        Reset();
        var graphId = _graphId?.Invoke();
        if (graphId is null || _content is null || _registry is null)
        {
            EditorUi.SetError(_error, "Open a dialog first.");
            return;
        }
        _sim = new PreviewSimulator(_content(), _registry) { Locale = _locale.Text.Trim().Length == 0 ? "en" : _locale.Text.Trim() };
        _startedFromSelected = fromSelected;
        try
        {
            ApplyContext(_sim);
            var node = fromSelected ? _selectedNode?.Invoke() : null;
            var step = await _sim.StartAsync(graphId, node);
            Render(step);
        }
        catch (Exception e) when (e is DialogException or InvalidOperationException)
        {
            EditorUi.SetError(_error, e.Message);
        }
    }

    /// <summary>Picks an enabled option of the current choice.</summary>
    public async Task ChooseAsync(string optionId)
    {
        if (_sim is null) return;
        try
        {
            Render(await _sim.ChooseAsync(optionId));
        }
        catch (Exception e) when (e is DialogException or InvalidOperationException)
        {
            EditorUi.SetError(_error, e.Message);
        }
    }

    /// <summary>Continues after a line.</summary>
    public async Task ContinueAsync()
    {
        if (_sim is null) return;
        try
        {
            Render(await _sim.AdvanceAsync());
        }
        catch (Exception e) when (e is DialogException or InvalidOperationException)
        {
            EditorUi.SetError(_error, e.Message);
        }
    }

    /// <summary>Drops the running preview.</summary>
    public void Reset()
    {
        _sim?.Dispose();
        _sim = null;
        TranscriptText = "";
        _transcript.Text = "";
        _events.Clear();
        EditorUi.ClearChildren(_choices);
        _continue.Disabled = true;
        EditorUi.SetError(_error, null);
        CurrentNodeChanged?.Invoke(null);
    }

    private static async Task SafeAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            GD.PushError("DialogKit preview: " + e);
        }
    }

    private void Render(DialogStep step)
    {
        var text = new StringBuilder();
        foreach (var entry in _sim!.Transcript)
            text.AppendLine(entry.OptionId is null ? $"{entry.SpeakerId}: {entry.Text}" : $"> {entry.Text}");
        EditorUi.ClearChildren(_choices);
        _continue.Disabled = step is not LineStep;
        switch (step)
        {
            case ChoiceStep choice:
                if (!string.IsNullOrEmpty(choice.Prompt)) text.AppendLine(choice.Prompt);
                foreach (var option in choice.Options)
                {
                    var id = option.Id;
                    var button = new Button
                    {
                        Name = "choice_" + id,
                        Text = option.Enabled || string.IsNullOrEmpty(option.DisabledReason) ? option.Text : $"{option.Text}  ({option.DisabledReason})",
                        Disabled = !option.Enabled,
                        TooltipText = option.DisabledReason ?? "",
                        Alignment = HorizontalAlignment.Left,
                    };
                    button.Pressed += () => _ = SafeAsync(() => ChooseAsync(id));
                    _choices.AddChild(button);
                }
                break;
            case EndStep end:
                text.AppendLine(end.Outcome is null ? "[end]" : $"[end: {end.Outcome}]");
                break;
        }
        TranscriptText = text.ToString();
        _transcript.Text = TranscriptText;
        _events.Clear();
        foreach (var e in _sim.Events.Events)
            _events.AddItem(e.Name + (e.Payload.Count > 0 ? " " + e.Payload : ""));
        CurrentNodeChanged?.Invoke(step.NodeId);
    }

    private void ApplyContext(PreviewSimulator sim)
    {
        foreach (var (key, value) in Lines(_standing, "standing")) sim.SetStanding(key, Number(value, "standing", key));
        foreach (var (key, value) in Lines(_factions, "faction standing")) sim.SetFactionStanding(key, Number(value, "faction standing", key));
        foreach (var (key, value) in Lines(_quests, "quest"))
        {
            var state = value.Trim().ToLowerInvariant() switch
            {
                "not_started" => QuestState.NotStarted,
                "active" => QuestState.Active,
                "completed" => QuestState.Completed,
                "failed" => QuestState.Failed,
                _ => throw new DialogException($"Quest '{key}': state must be not_started, active, completed or failed."),
            };
            sim.SetQuestState(key, state);
        }
        foreach (var (key, value) in Lines(_variables, "variable"))
        {
            var dot = key.IndexOf('.');
            if (dot <= 0 || !Enum.TryParse<VariableScope>(key[..dot], true, out var scope))
                throw new DialogException($"Variable '{key}': use scope.name where scope is global, player, character or dialog.");
            try
            {
                var bag = ParamBagJson.FromJson(JsonNode.Parse("{\"v\":" + value + "}"), "variable");
                sim.SetVariable(scope, key[(dot + 1)..], bag["v"]);
            }
            catch (JsonException)
            {
                throw new DialogException($"Variable '{key}': '{value}' is not valid JSON (use true, 3, \"text\" ...).");
            }
        }
    }

    private static double Number(string text, string what, string key) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
            ? d
            : throw new DialogException($"{what} '{key}': '{text}' is not a number.");

    private static IEnumerable<(string Key, string Value)> Lines(TextEdit edit, string what)
    {
        foreach (var raw in edit.Text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) throw new DialogException($"{what}: '{line}' must look like name=value.");
            yield return (line[..eq].Trim(), line[(eq + 1)..].Trim());
        }
    }
}
#endif
