#if TOOLS
using System;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Voice override of a text: a path field (empty = resolved by convention), a play button and a status line.
/// The button resolves the file for the preview locale and plays it through its own <see cref="AudioStreamPlayer"/>.
/// Controls are named <c>{name}</c>, <c>{name}_play</c> and <c>{name}_status</c>.
/// </summary>
[Tool]
public partial class VoiceField : VBoxContainer
{
    private readonly Func<string?, VoiceRequest> _request;
    private readonly Func<string> _locale;
    private readonly LineEdit _path;
    private readonly Button _play;
    private readonly Label _status;
    private readonly AudioStreamPlayer _player = new() { Name = "voice_player" };
    private string? _override;

    /// <param name="name">Control name prefix.</param>
    /// <param name="label">Row label.</param>
    /// <param name="current">The node's explicit voice path, or null.</param>
    /// <param name="request">Builds the lookup request for an override value.</param>
    /// <param name="locale">The editor's preview locale (shown in the status line).</param>
    /// <param name="commit">Stores a new override (null clears it).</param>
    public VoiceField(string name, string label, string? current, Func<string?, VoiceRequest> request, Func<string> locale, Action<string?> commit)
    {
        Name = name + "_voice_field";
        _request = request;
        _locale = locale;
        _override = current;
        _path = EditorUi.Line(name, current ?? "", v =>
        {
            _override = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            commit(_override);
            UpdateStatus();
        }, "(convention)");
        _play = EditorUi.Btn(name + "_play", "▶", () => PlayNow());
        _play.TooltipText = "Play the voice file for the preview locale";
        var row = new HBoxContainer();
        row.AddChild(_path);
        row.AddChild(_play);
        AddChild(EditorUi.Row(label, row));
        _status = EditorUi.Note("", name + "_status");
        AddChild(_status);
        AddChild(_player);
        UpdateStatus();
    }

    /// <summary>The file the current override and preview locale resolve to, or null.</summary>
    public string? ResolvedPath => Resolve();

    /// <summary>The path last handed to the player (empty until something played).</summary>
    public string LastPlayedPath { get; private set; } = "";

    /// <summary>The status line text.</summary>
    public string StatusText => _status.Text;

    /// <summary>Resolves the path and plays it. Returns false (and says why in the status line) when it cannot.</summary>
    public bool PlayNow()
    {
        var path = Resolve();
        UpdateStatus();
        if (path is null) return false;
        LastPlayedPath = path;
        var stream = GodotVoice.Load(path);
        if (stream is null)
        {
            _status.Text = "cannot load " + path;
            return false;
        }
        _player.Stream = stream;
        _player.Play();
        return true;
    }

    private string? Resolve()
    {
        return GodotVoice.CreateResolver().Resolve(_request(_override));
    }

    private void UpdateStatus()
    {
        var path = Resolve();
        _status.Text = path is null ? $"no voice file for {_locale()}" : "voice: " + path;
        _play.Disabled = path is null;
    }
}
#endif
