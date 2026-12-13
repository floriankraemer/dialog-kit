using System;
using System.Threading.Tasks;
using DialogKit.Core;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Node that drives one dialog session and exposes it as Godot signals, for C# and GDScript UIs.
/// The engine is injected with <see cref="Initialize"/>. Session calls are awaited on the main thread
/// and failures are reported through <see cref="DialogError"/> instead of being thrown.
/// </summary>
[GlobalClass]
public partial class DialogRunner : Node
{
    public const string PlayerNameKey = "dialogkit.speaker.player";
    public const string NarratorNameKey = "dialogkit.speaker.narrator";

    /// <summary>Scene tree group every runner joins while it is in the tree (used by the runtime MCP bridge).</summary>
    public const string GroupName = "dialogkit_runners";

    /// <summary>A line is to be displayed; call <see cref="Advance"/> to continue.</summary>
    [Signal] public delegate void LineShownEventHandler(string speakerId, string speakerName, string text, bool aiGenerated);
    /// <summary>Options to pick from; <paramref name="options"/> holds {id, text, enabled, reason} dictionaries.</summary>
    [Signal] public delegate void ChoicesPresentedEventHandler(string prompt, GArray options);
    /// <summary>The dialog ended; outcome is empty when none was set.</summary>
    [Signal] public delegate void DialogEndedEventHandler(string outcome);
    /// <summary>A bus event of the current session (lifecycle or content-defined).</summary>
    [Signal] public delegate void DialogEventRaisedEventHandler(string name, GDictionary payload);
    /// <summary>The session or runner failed; the dialog is left as it was.</summary>
    [Signal] public delegate void DialogErrorEventHandler(string message);

    private IDialogEngine? _engine;
    private IDisposable? _subscription;

    /// <summary>The current session, or null.</summary>
    public IDialogSession? Session { get; private set; }

    /// <summary>True while a session exists and has not ended.</summary>
    public bool IsRunning => Session is { IsFinished: false };

    /// <summary>Supplies the engine; must be called before starting a dialog.</summary>
    public void Initialize(IDialogEngine engine) => _engine = engine;

    public void StartDialog(string playerId, string graphId, string locale = "") =>
        Begin(e => e.CreateSession(playerId, graphId, ResolveLocale(locale)), s => s.StartAsync());

    public void StartForCharacter(string playerId, string characterId, string locale = "") =>
        Begin(e => e.CreateSessionForCharacter(playerId, characterId, ResolveLocale(locale)), s => s.StartAsync());

    /// <summary>
    /// Restores a saved session and shows its current step (the session's own current step if it has one,
    /// otherwise the snapshot's node is entered).
    /// </summary>
    public void Restore(DialogSnapshot snapshot) =>
        Begin(e => e.Restore(snapshot), s => s.Current is { } c ? Task.FromResult(c) : s.StartAsync(snapshot.NodeId));

    public void Advance() => Drive(s => s.AdvanceAsync());

    public void Choose(string optionId) => Drive(s => s.ChooseAsync(optionId));

    public override void _EnterTree() => AddToGroup(GroupName);

    public override void _ExitTree() => Unsubscribe();

    private static string ResolveLocale(string locale) => locale.Length > 0 ? locale : TranslationServer.GetLocale();

    private void Begin(Func<IDialogEngine, IDialogSession> create, Func<IDialogSession, Task<DialogStep>> first)
    {
        if (_engine == null) { Report("DialogRunner has no engine; call Initialize first."); return; }
        Unsubscribe();
        try
        {
            Session = create(_engine);
        }
        catch (Exception e)
        {
            Session = null;
            Report(e.Message);
            return;
        }
        var id = Session.SessionId;
        _subscription = _engine.Services.Events.Subscribe(null, e => Forward(id, e));
        Drive(first);
    }

    private void Forward(string sessionId, DialogEvent e)
    {
        if (e.Context.SessionId != sessionId) return;
        EmitSignal(SignalName.DialogEventRaised, e.Name, VariantConversion.ToDictionary(e.Payload));
    }

    private async void Drive(Func<IDialogSession, Task<DialogStep>> call)
    {
        var session = Session;
        if (session == null) { Report("No dialog is running."); return; }
        try
        {
            Present(session, await call(session));
        }
        catch (Exception e)
        {
            Report(e.Message);
        }
    }

    private void Present(IDialogSession session, DialogStep step)
    {
        switch (step)
        {
            case LineStep l:
                EmitSignal(SignalName.LineShown, l.SpeakerId, SpeakerName(session, l.SpeakerId), l.Text, l.IsAiGenerated);
                break;
            case ChoiceStep c:
                EmitSignal(SignalName.ChoicesPresented, c.Prompt ?? "", VariantConversion.OptionsToArray(c.Options));
                break;
            case EndStep e:
                Unsubscribe();
                EmitSignal(SignalName.DialogEnded, e.Outcome ?? "");
                break;
        }
    }

    private static string SpeakerName(IDialogSession session, string speakerId)
    {
        var ctx = session.Context;
        var localizer = ctx.Services.Localizer;
        return speakerId switch
        {
            Speakers.Player => localizer.Translate(new LocalizedText(PlayerNameKey, "You"), ctx.Locale),
            Speakers.Narrator => localizer.Translate(new LocalizedText(NarratorNameKey, ""), ctx.Locale),
            _ => ctx.Services.Content.GetCharacter(speakerId) is { } ch
                ? localizer.Translate(ch.Name, ctx.Locale)
                : speakerId,
        };
    }

    private void Report(string message)
    {
        GD.PushWarning("DialogKit: " + message);
        EmitSignal(SignalName.DialogError, message);
    }

    private void Unsubscribe()
    {
        _subscription?.Dispose();
        _subscription = null;
    }
}
