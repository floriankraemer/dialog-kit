#if TOOLS
using System;
using Core = DialogKit.Core;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Base of the form views. Edits made by the form itself must not rebuild it (that would drop focus while typing):
/// <see cref="Run"/> marks them and <see cref="OnModelChanged"/> skips the rebuild for them.
/// </summary>
[Tool]
public abstract partial class FormBase : VBoxContainer
{
    private bool _selfEdit;
    private Label? _error;

    /// <summary>The last error shown inline (empty when none).</summary>
    public string ErrorText => _error is { Visible: true } ? _error.Text : "";

    /// <summary>Redraws the form from the model.</summary>
    public void Rebuild()
    {
        EditorUi.ClearChildren(this);
        _error = EditorUi.ErrorLabel("form_error");
        AddChild(_error);
        Build();
    }

    /// <summary>Called when the document changed. Rebuilds unless the change came from this form.</summary>
    public void OnModelChanged()
    {
        if (!_selfEdit) Rebuild();
    }

    /// <summary>Adds the form's controls below the error label.</summary>
    protected abstract void Build();

    /// <summary>Runs a model edit; refusals are shown inline. <paramref name="rebuild"/> redraws afterwards (for structural edits).</summary>
    protected void Run(Action edit, bool rebuild = false)
    {
        _selfEdit = true;
        string? error = null;
        try
        {
            edit();
        }
        catch (Core.DialogException e)
        {
            error = e.Message;
        }
        finally
        {
            _selfEdit = false;
        }
        if (rebuild) Rebuild();
        if (error is not null && _error is not null) EditorUi.SetError(_error, error);
        else if (_error is not null) EditorUi.SetError(_error, null);
    }
}
#endif
