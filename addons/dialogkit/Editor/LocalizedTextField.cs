#if TOOLS
using System;
using DialogKit.Core;
using Godot;

namespace DialogKit.Editor;

/// <summary>Edits a <see cref="LocalizedText"/>: the key, the fallback text and an "auto key" button that fills the key from the key scheme.</summary>
[Tool]
internal sealed partial class LocalizedTextField : VBoxContainer
{
    private readonly LineEdit _key;
    private readonly TextEdit _fallback;
    private readonly Action<LocalizedText> _commit;
    private LocalizedText _last;

    /// <param name="name">Prefix of the child control names (<c>name_key</c>, <c>name_fallback</c>, <c>name_autokey</c>).</param>
    /// <param name="autoKey">Produces the scheme key; null hides the button.</param>
    public LocalizedTextField(string name, string label, LocalizedText value, Action<LocalizedText> commit, Func<string>? autoKey = null, bool multiline = true)
    {
        Name = name + "_field";
        _commit = commit;
        _last = value;
        AddChild(new Label { Text = label });
        var keyRow = new HBoxContainer();
        _key = EditorUi.Line(name + "_key", value.Key, _ => Commit(), "localization key");
        keyRow.AddChild(_key);
        if (autoKey is not null)
            keyRow.AddChild(EditorUi.Btn(name + "_autokey", "auto key", () =>
            {
                _key.Text = autoKey();
                Commit();
            }));
        AddChild(keyRow);
        _fallback = EditorUi.Multi(name + "_fallback", value.Fallback, _ => Commit(), multiline ? 64 : 32);
        AddChild(_fallback);
    }

    private void Commit()
    {
        var value = new LocalizedText(_key.Text.Trim(), _fallback.Text);
        if (value == _last) return;
        _last = value;
        _commit(value);
    }
}
#endif
