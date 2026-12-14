#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.Editor;

/// <summary>What to do with unsaved changes when another dialog is opened.</summary>
public enum SwitchChoice
{
    /// <summary>Write the open dialog, then switch.</summary>
    Save,
    /// <summary>Drop the unsaved changes, then switch.</summary>
    Discard,
    /// <summary>Stay on the open dialog.</summary>
    Cancel,
}

/// <summary>
/// The "Dialog" main screen: content browser, graph view and a tabbed inspector (node, graph, character, validate, preview).
/// The panel only translates UI events into <see cref="GraphEditor"/> and simulator calls and re-renders on <see cref="GraphEditor.Changed"/>.
/// Built in code; call <see cref="Initialize"/> before use.
/// </summary>
[Tool]
public partial class DialogEditorPanel : Control
{
    private readonly IDialogSerializer _serializer = new DialogJsonSerializer();
    private readonly Dictionary<string, GraphEditor> _editors = new();
    private IDialogWorkspace? _workspace;
    private IHandlerRegistry? _registry;
    private EditorServices? _svc;
    private string? _openId;
    private DialogDatabase _base = new();
    private IReadOnlyList<ValidationIssue> _loadIssues = Array.Empty<ValidationIssue>();
    private DialogDatabase? _contentCache;
    private string? _pendingOpen;
    private bool _built;

    private ContentBrowser _browser = null!;
    private DialogGraphView _view = null!;
    private NodeInspector _inspector = null!;
    private GraphSettingsView _graphSettings = null!;
    private ContentEditorView _contentEditor = null!;
    private ValidatePanel _validate = null!;
    private PreviewPanel _preview = null!;
    private TabContainer _tabs = null!;
    private Label _title = null!;
    private Label _status = null!;
    private Button _saveButton = null!;
    private Button _undoButton = null!;
    private Button _redoButton = null!;
    private MenuButton _addMenu = null!;
    private ConfirmationDialog _switchDialog = null!;
    private ConfirmationDialog _promptDialog = null!;
    private LineEdit _promptEdit = null!;
    private ConfirmationDialog _deleteDialog = null!;
    private Action<string>? _promptAction;
    private Action? _deleteAction;

    public DialogEditorPanel()
    {
        Name = "DialogEditor";
        SetAnchorsPreset(LayoutPreset.FullRect);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
    }

    /// <summary>Raised when the user picks another content folder in the browser (the plugin stores it and re-initializes).</summary>
    public event Action<string>? ContentRootChanged;

    /// <summary>Id of the dialog shown in the graph view, or null.</summary>
    public string? OpenGraphId => _openId;

    /// <summary>The live document of the open dialog, or null.</summary>
    public GraphEditor? CurrentEditor => _openId is not null && _editors.TryGetValue(_openId, out var e) ? e : null;

    /// <summary>The title shown above the graph, with a trailing <c>*</c> while there are unsaved changes.</summary>
    public string TitleText => _title.Text;

    /// <summary>The last status or error message.</summary>
    public string StatusText => _status.Text;

    /// <summary>True while a switch confirmation is waiting for an answer.</summary>
    internal bool HasPendingSwitch => _pendingOpen is not null;

    internal DialogGraphView View => _view;
    internal NodeInspector Inspector => _inspector;
    internal GraphSettingsView GraphSettings => _graphSettings;
    internal ContentEditorView ContentEditor => _contentEditor;
    internal ValidatePanel ValidateTab => _validate;
    internal PreviewPanel PreviewTab => _preview;
    internal ContentBrowser Browser => _browser;
    internal TabContainer Tabs => _tabs;
    internal Button SaveButton => _saveButton;
    internal Button UndoButton => _undoButton;
    internal Button RedoButton => _redoButton;

    /// <summary>The content of the workspace with the open (possibly unsaved) documents laid over it.</summary>
    internal IDialogContentProvider Content => _contentCache ??= BuildContent();

    /// <summary>Connects the panel to a workspace and the handler registry. May be called again to switch the content root.</summary>
    public void Initialize(IDialogWorkspace workspace, IHandlerRegistry registry)
    {
        EnsureUi();
        foreach (var e in _editors.Values) e.Changed -= OnEditorChanged;
        _editors.Clear();
        _openId = null;
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _svc = new EditorServices(registry, () => Content, () => CurrentEditor?.Graph);
        _browser.SetRoot(workspace is GodotAdapters.GodotWorkspace gw ? gw.Root : "");
        _contentEditor.Bind(workspace, _svc);
        _preview.Bind(() => Content, registry, () => _openId, () => CurrentEditor?.SelectedNodeId);
        _svc.PreviewLocale = () => _preview.Locale;
        RefreshContent();
        BindOpenDocument();
    }

    /// <summary>Re-reads all content from the workspace and refreshes the lists and pickers. Open documents are kept.</summary>
    public void RefreshContent()
    {
        RequireWorkspace();
        var result = DialogContentLoader.Load(new WorkspaceContentSource(_workspace!), _serializer);
        _base = result.Database;
        _loadIssues = result.Issues;
        _contentCache = null;
        foreach (var kind in new[] { ContentKind.Graph, ContentKind.Character, ContentKind.Faction })
            _browser.SetItems(kind, _workspace!.List(kind));
        _inspector.Rebuild();
        _graphSettings.Rebuild();
    }

    /// <summary>
    /// Shows a dialog. A dialog that is already open keeps its document (and undo history). Documents with unsaved changes stay
    /// open in the background when another dialog is shown, so nothing is lost; use <see cref="RequestOpenGraph"/> for the confirming UI path.
    /// </summary>
    /// <exception cref="DialogException">The dialog does not exist or cannot be read.</exception>
    public void OpenGraph(string id)
    {
        RequireWorkspace();
        if (_openId == id) return;
        if (!_editors.TryGetValue(id, out var editor))
        {
            var json = _workspace!.Read(ContentKind.Graph, id) ?? throw new DialogException($"Dialog '{id}' does not exist.");
            editor = new GraphEditor(_serializer.ReadGraph(json));
            _editors[id] = editor;
        }
        if (CurrentEditor is { } previous)
        {
            previous.Changed -= OnEditorChanged;
            if (!previous.IsDirty) _editors.Remove(_openId!);
        }
        _openId = id;
        editor.Changed -= OnEditorChanged;
        editor.Changed += OnEditorChanged;
        _contentCache = null;
        _preview.Reset();
        BindOpenDocument();
        _contentEditor.ShowCharacter(editor.Graph.CharacterId);
        _browser.Select(ContentKind.Graph, id);
    }

    /// <summary>Like <see cref="OpenGraph"/>, but asks what to do first when the open dialog has unsaved changes.</summary>
    public void RequestOpenGraph(string id)
    {
        if (id == _openId) return;
        if (CurrentEditor is { IsDirty: true })
        {
            _pendingOpen = id;
            if (IsInsideTree()) _switchDialog.PopupCentered();
            return;
        }
        Guard(() => OpenGraph(id));
    }

    /// <summary>Answers the pending switch confirmation (what the dialog buttons call).</summary>
    internal void ResolvePendingSwitch(SwitchChoice choice)
    {
        var target = _pendingOpen;
        _pendingOpen = null;
        if (target is null || choice == SwitchChoice.Cancel) return;
        Guard(() =>
        {
            if (choice == SwitchChoice.Save) Save();
            else if (_openId is not null)
            {
                CurrentEditor!.Changed -= OnEditorChanged;
                _editors.Remove(_openId);
                _openId = null;
            }
            OpenGraph(target);
        });
    }

    /// <summary>Writes the open dialog to the workspace.</summary>
    public void Save()
    {
        if (_openId is null) return;
        Guard(() => SaveGraph(_openId));
    }

    /// <summary>Writes an open document to the workspace and marks it saved.</summary>
    /// <exception cref="DialogException">The dialog is not open, or writing failed.</exception>
    internal void SaveGraph(string graphId)
    {
        RequireWorkspace();
        var editor = GetOpenEditor(graphId) ?? throw new DialogException($"Dialog '{graphId}' is not open.");
        _workspace!.Write(ContentKind.Graph, graphId, _serializer.Write(editor.Graph));
        editor.MarkSaved();
        SetStatus($"Saved '{graphId}'.");
        UpdateToolbar();
        RefreshContent();
    }

    /// <summary>The live document of an open dialog, or null.</summary>
    public GraphEditor? GetOpenEditor(string id) => _editors.GetValueOrDefault(id);

    /// <summary>
    /// Re-reads <paramref name="graphId"/> from the workspace after something else changed it. A document with unsaved changes is
    /// kept as it is (nothing is discarded) and false is returned; an unmodified open document is replaced (its undo history ends).
    /// Dialogs that are not open are ignored.
    /// </summary>
    /// <returns>True when the document was re-read.</returns>
    public bool Reload(string graphId)
    {
        RequireWorkspace();
        RefreshContent();
        if (!_editors.TryGetValue(graphId, out var old) || old.IsDirty) return false;
        var json = _workspace!.Read(ContentKind.Graph, graphId);
        old.Changed -= OnEditorChanged;
        if (json is null)
        {
            _editors.Remove(graphId);
            if (_openId == graphId) _openId = null;
        }
        else
        {
            var editor = new GraphEditor(_serializer.ReadGraph(json)) { SelectedNodeId = old.SelectedNodeId };
            _editors[graphId] = editor;
            if (_openId == graphId) editor.Changed += OnEditorChanged;
        }
        _contentCache = null;
        BindOpenDocument();
        return json is not null;
    }

    /// <summary>Selects a node of the open dialog and centers the view on it.</summary>
    /// <returns>False when no dialog is open or the node does not exist.</returns>
    public bool FocusNode(string nodeId)
    {
        if (CurrentEditor is not { } editor || editor.Graph.FindNode(nodeId) is null) return false;
        editor.SelectedNodeId = nodeId;
        _view.SelectNode(nodeId);
        _view.CenterOn(nodeId);
        _inspector.ShowNode(nodeId);
        ShowTab(_inspector);
        return true;
    }

    /// <summary>Reverts the last step of the open dialog.</summary>
    /// <returns>False when there was nothing to undo.</returns>
    public bool Undo()
    {
        if (CurrentEditor is not { CanUndo: true } editor) return false;
        editor.Undo();
        return true;
    }

    /// <summary>Re-applies the last undone step of the open dialog.</summary>
    public bool Redo()
    {
        if (CurrentEditor is not { CanRedo: true } editor) return false;
        editor.Redo();
        return true;
    }

    /// <summary>Validates all content (the open documents count with their unsaved edits) and shows the result in the Validate tab.</summary>
    public IReadOnlyList<ValidationIssue> ValidateNow()
    {
        RequireWorkspace();
        var issues = _loadIssues
            .Concat(new DialogValidator().ValidateAll(Content, _registry!))
            .ToList();
        _validate.Show(issues);
        return _validate.Issues;
    }

    /// <summary>Creates a new dialog, character or faction with defaults, lists it and (for dialogs) opens it.</summary>
    /// <exception cref="DialogException">Invalid or taken id.</exception>
    public void CreateContent(ContentKind kind, string rawId)
    {
        RequireWorkspace();
        var id = ContentIds.Normalize(rawId);
        if (_workspace!.List(kind).Contains(id)) throw new DialogException($"A {kind.ToString().ToLowerInvariant()} '{id}' already exists.");
        switch (kind)
        {
            case ContentKind.Graph:
                var editor = new GraphEditor(new DialogGraph { Id = id, EntryNodeId = "" });
                editor.AddNode(NodeKinds.Line);
                _workspace.Write(kind, id, _serializer.Write(editor.Graph));
                break;
            case ContentKind.Character:
                _workspace.Write(kind, id, _serializer.Write(new CharacterDef { Id = id, Name = new LocalizedText(Localization.LocalizationKeys.Character(id), id) }));
                break;
            default:
                _workspace.Write(kind, id, _serializer.Write(new FactionDef { Id = id, Name = new LocalizedText(Localization.LocalizationKeys.Faction(id), id) }));
                break;
        }
        RefreshContent();
        ShowItem(kind, id);
    }

    /// <summary>Deletes a content file. An open document of a deleted dialog is closed.</summary>
    public void DeleteContent(ContentKind kind, string id)
    {
        RequireWorkspace();
        if (!_workspace!.Delete(kind, id)) throw new DialogException($"'{id}' does not exist.");
        if (kind == ContentKind.Graph && _editors.Remove(id, out var editor))
        {
            editor.Changed -= OnEditorChanged;
            if (_openId == id) _openId = null;
        }
        _contentCache = null;
        RefreshContent();
        BindOpenDocument();
    }

    /// <summary>Renames a content file and its id. References from other content are not rewritten; the validator reports them.</summary>
    public void RenameContent(ContentKind kind, string id, string rawNewId)
    {
        RequireWorkspace();
        var newId = ContentIds.Normalize(rawNewId);
        if (newId == id) return;
        if (_workspace!.List(kind).Contains(newId)) throw new DialogException($"'{newId}' already exists.");
        var json = _workspace.Read(kind, id) ?? throw new DialogException($"'{id}' does not exist.");
        if (kind == ContentKind.Graph && GetOpenEditor(id) is { IsDirty: true })
            throw new DialogException($"Save or discard the changes of '{id}' before renaming it.");
        var renamed = kind switch
        {
            ContentKind.Graph => _serializer.Write(_serializer.ReadGraph(json) with { Id = newId }),
            ContentKind.Character => _serializer.Write(_serializer.ReadCharacter(json) with { Id = newId }),
            _ => _serializer.Write(_serializer.ReadFaction(json) with { Id = newId }),
        };
        var wasOpen = _openId == id;
        if (kind == ContentKind.Graph && _editors.Remove(id, out var old))
        {
            old.Changed -= OnEditorChanged;
            if (wasOpen) _openId = null;
        }
        _workspace.Write(kind, newId, renamed);
        _workspace.Delete(kind, id);
        _contentCache = null;
        RefreshContent();
        if (kind == ContentKind.Graph && wasOpen) OpenGraph(newId);
        else BindOpenDocument();
    }

    // ---- UI construction

    private void EnsureUi()
    {
        if (_built) return;
        _built = true;
        var root = new VBoxContainer { Name = "Root" };
        root.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(root);

        var toolbar = new HBoxContainer { Name = "Toolbar" };
        _saveButton = EditorUi.Btn("save", "Save", Save);
        _undoButton = EditorUi.Btn("undo", "Undo", () => Undo());
        _redoButton = EditorUi.Btn("redo", "Redo", () => Redo());
        toolbar.AddChild(_saveButton);
        toolbar.AddChild(_undoButton);
        toolbar.AddChild(_redoButton);
        toolbar.AddChild(EditorUi.Btn("auto_layout", "Auto layout", () => Guard(() =>
        {
            var (column, row) = _view.Spacing();
            CurrentEditor?.AutoLayout(column, row);
            _view.FitToViewWhenReady();
        })));
        toolbar.AddChild(EditorUi.Btn("validate", "Validate", () =>
        {
            Guard(() => ValidateNow());
            ShowTab(_validate);
        }));
        _addMenu = new MenuButton { Name = "add_node", Text = "Add node" };
        var popup = _addMenu.GetPopup();
        _addMenu.AboutToPopup += () => _view.FillAddMenu(popup);
        popup.IdPressed += id => _view.AddFromMenuValue(popup.GetItemMetadata(popup.GetItemIndex((int)id)).AsString());
        toolbar.AddChild(_addMenu);
        _title = new Label { Name = "title", Text = "No dialog open", SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Center };
        toolbar.AddChild(_title);
        root.AddChild(toolbar);

        var outer = new HSplitContainer { Name = "Split", SizeFlagsVertical = SizeFlags.ExpandFill };
        _browser = new ContentBrowser();
        outer.AddChild(_browser);
        var inner = new HSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _view = new DialogGraphView();
        inner.AddChild(_view);
        _tabs = new TabContainer { Name = "Inspector", CustomMinimumSize = new Vector2(EditorUi.Px(500), 0) };
        _inspector = new NodeInspector();
        _graphSettings = new GraphSettingsView();
        _contentEditor = new ContentEditorView();
        _validate = new ValidatePanel();
        _preview = new PreviewPanel();
        foreach (Control page in new Control[] { _inspector, _graphSettings, _contentEditor, _validate, _preview })
        {
            var scroll = page is ValidatePanel ? null : new ScrollContainer { Name = page.Name, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            if (scroll is null)
            {
                _tabs.AddChild(page);
            }
            else
            {
                page.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                scroll.AddChild(page);
                _tabs.AddChild(scroll);
            }
        }
        inner.AddChild(_tabs);
        outer.AddChild(inner);
        root.AddChild(outer);

        _status = new Label { Name = "status", Text = "" };
        root.AddChild(_status);

        _switchDialog = new ConfirmationDialog { Name = "SwitchDialog", Title = "Unsaved changes", DialogText = "The open dialog has unsaved changes.", OkButtonText = "Save" };
        _switchDialog.AddButton("Discard", true, "discard");
        _switchDialog.Confirmed += () => ResolvePendingSwitch(SwitchChoice.Save);
        _switchDialog.CustomAction += _ => ResolvePendingSwitch(SwitchChoice.Discard);
        _switchDialog.Canceled += () => ResolvePendingSwitch(SwitchChoice.Cancel);
        AddChild(_switchDialog);
        _promptDialog = new ConfirmationDialog { Name = "PromptDialog" };
        _promptEdit = new LineEdit { CustomMinimumSize = new Vector2(260, 0) };
        _promptDialog.AddChild(_promptEdit);
        _promptDialog.Confirmed += () => _promptAction?.Invoke(_promptEdit.Text);
        AddChild(_promptDialog);
        _deleteDialog = new ConfirmationDialog { Name = "DeleteDialog", Title = "Delete" };
        _deleteDialog.Confirmed += () => _deleteAction?.Invoke();
        AddChild(_deleteDialog);

        _browser.Opened += OnBrowserOpened;
        _browser.NewRequested += kind => Prompt("New " + kind.ToString().ToLowerInvariant(), "", text => Guard(() => CreateContent(kind, text)));
        _browser.RenameRequested += (kind, id) => Prompt("Rename '" + id + "'", id, text => Guard(() => RenameContent(kind, id, text)));
        _browser.DeleteRequested += (kind, id) =>
        {
            _deleteAction = () => Guard(() => DeleteContent(kind, id));
            _deleteDialog.DialogText = $"Delete '{id}'? This removes its file.";
            if (IsInsideTree()) _deleteDialog.PopupCentered();
        };
        _browser.RootChanged += root => ContentRootChanged?.Invoke(root);
        _view.NodeSelectedById += id =>
        {
            _inspector.ShowNode(id);
            ShowTab(_inspector);
        };
        _view.ErrorRaised += SetStatus;
        _contentEditor.Saved += (_, _) => RefreshContent();
        _validate.RunRequested += () => Guard(() => ValidateNow());
        _validate.IssueActivated += OnIssueActivated;
        _preview.CurrentNodeChanged += id => _view.Highlight(id);
    }

    private void OnBrowserOpened(ContentKind kind, string id)
    {
        switch (kind)
        {
            case ContentKind.Graph: RequestOpenGraph(id); break;
            case ContentKind.Character:
                _contentEditor.ShowCharacter(id);
                ShowTab(_contentEditor);
                break;
            default:
                _contentEditor.ShowFaction(id);
                ShowTab(_contentEditor);
                break;
        }
    }

    private void ShowTab(Control page) => _tabs.CurrentTab = page.GetParent() is ScrollContainer scroll ? scroll.GetIndex() : page.GetIndex();

    private void OnIssueActivated(ValidationIssue issue)
    {
        Guard(() =>
        {
            if (issue.GraphId is not null && _workspace!.List(ContentKind.Graph).Contains(issue.GraphId))
            {
                OpenGraph(issue.GraphId);
                if (issue.NodeId is not null) FocusNode(issue.NodeId);
            }
            else if (issue.CharacterId is not null) OnBrowserOpened(ContentKind.Character, issue.CharacterId);
            else if (issue.FactionId is not null) OnBrowserOpened(ContentKind.Faction, issue.FactionId);
        });
    }

    private void ShowItem(ContentKind kind, string id)
    {
        if (kind == ContentKind.Graph) Guard(() => OpenGraph(id));
        else
        {
            OnBrowserOpened(kind, id);
            _browser.Select(kind, id);
        }
    }

    private void Prompt(string title, string text, Action<string> accepted)
    {
        _promptDialog.Title = title;
        _promptEdit.Text = text;
        _promptAction = accepted;
        if (IsInsideTree()) _promptDialog.PopupCentered();
    }

    // ---- model events

    private void BindOpenDocument()
    {
        var editor = CurrentEditor;
        _view.Bind(editor, _registry);
        _inspector.Bind(editor, _svc!);
        _graphSettings.Bind(editor, _svc!);
        if (editor?.SelectedNodeId is { } sel) _view.SelectNode(sel);
        UpdateToolbar();
    }

    private void OnEditorChanged(GraphChange change)
    {
        _contentCache = null;
        if (CurrentEditor is not { } editor) return;
        if (editor.SelectedNodeId is { } sel && editor.Graph.FindNode(sel) is null)
        {
            editor.SelectedNodeId = null;
            _inspector.ShowNode(null);
        }
        _view.Rebuild();
        _inspector.OnModelChanged();
        _graphSettings.OnModelChanged();
        UpdateToolbar();
    }

    private void UpdateToolbar()
    {
        var editor = CurrentEditor;
        _title.Text = editor is null ? "No dialog open" : editor.Graph.Id + (editor.IsDirty ? " *" : "");
        _saveButton.Disabled = editor is null || !editor.IsDirty;
        _undoButton.Disabled = editor is not { CanUndo: true };
        _redoButton.Disabled = editor is not { CanRedo: true };
    }

    private void SetStatus(string message) => _status.Text = message;

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (DialogException e)
        {
            SetStatus(e.Message);
        }
    }

    private void RequireWorkspace()
    {
        if (_workspace is null) throw new DialogException("The Dialog editor is not initialized.");
    }

    private DialogDatabase BuildContent()
    {
        var db = new DialogDatabase();
        foreach (var c in _base.Characters) db.AddOrReplace(c);
        foreach (var f in _base.Factions) db.AddOrReplace(f);
        foreach (var g in _base.Graphs) db.AddOrReplace(g);
        foreach (var editor in _editors.Values) db.AddOrReplace(editor.Graph);
        return db;
    }

    // ---- shortcuts

    /// <inheritdoc />
    public override void _ShortcutInput(InputEvent @event)
    {
        if (!IsVisibleInTree() || @event is not InputEventKey key) return;
        if (HandleShortcut(key)) GetViewport().SetInputAsHandled();
    }

    /// <summary>Handles Ctrl+S, Ctrl+Z and Ctrl+Shift+Z (also Ctrl+Y). Undo and redo are left to text fields while one has focus.</summary>
    internal bool HandleShortcut(InputEventKey key)
    {
        if (!key.Pressed || key.Echo || !(key.CtrlPressed || key.MetaPressed) || _workspace is null) return false;
        var inText = IsInsideTree() && GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit;
        switch (key.Keycode)
        {
            case Key.S:
                Save();
                return true;
            case Key.Z when !inText:
                if (key.ShiftPressed) Redo();
                else Undo();
                return true;
            case Key.Y when !inText:
                Redo();
                return true;
            default:
                return false;
        }
    }
}
#endif
