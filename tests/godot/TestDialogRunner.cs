using System;
using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotTests;

public class TestDialogRunner
{
    private static (FakeEngine engine, DialogRunner runner, DialogEventBus bus, FakeLocalizer loc) Make(params DialogStep[] steps)
    {
        var db = new DialogDatabase();
        db.AddOrReplace(new CharacterDef { Id = "npc", Name = new LocalizedText("npc.name", "Old Bob") });
        var loc = new FakeLocalizer();
        var bus = new DialogEventBus();
        var engine = new FakeEngine(TestServices.Make(loc, db, bus)) { Script = _ => steps };
        var runner = new DialogRunner();
        runner.Initialize(engine);
        return (engine, runner, bus, loc);
    }

    public void Run(T t)
    {
        FullFlow(t);
        SpeakerNames(t);
        Errors(t);
        Events(t);
        Misc(t);
        Voice(t);
        VoicePlayback(t);
        Refreshing(t);
    }

    private void FullFlow(T t)
    {
        var (engine, runner, _, _) = Make(
            new LineStep("n1", "npc", "Hello", false),
            new ChoiceStep("n2", "Pick", new[] { new PresentedOption("a", "A", true, null), new PresentedOption("b", "B", false, "no") }),
            new EndStep("n3", "done"));
        var log = new List<string>();
        Godot.Collections.Array? opts = null;
        runner.LineShown += (id, name, text, ai) => log.Add($"line:{id}|{name}|{text}|{ai}");
        runner.ChoicesPresented += (prompt, o) => { log.Add("choices:" + prompt); opts = o; };
        runner.DialogEnded += outcome => log.Add("end:" + outcome);

        t.Check(!runner.IsRunning, "not running before start");
        runner.StartDialog("p1", "g1", "de");
        t.Eq(engine.LastLocale, "de", "explicit locale used");
        t.Eq(engine.LastGraph, "g1", "graph id passed");
        t.Check(runner.IsRunning, "running after start");
        t.Check(runner.Session == engine.Last, "session exposed");
        runner.Advance();
        t.Eq(opts?.Count ?? 0, 2, "two options emitted");
        var o1 = opts![1].AsGodotDictionary();
        t.Eq(o1["reason"].AsString(), "no", "option reason in dictionary");
        runner.Choose("a");
        t.Eq(engine.Last!.LastChosen, "a", "choice forwarded");
        t.Check(!runner.IsRunning, "not running after end");
        t.Eq(string.Join(",", log), "line:npc|Old Bob|Hello|False,choices:Pick,end:done", "signal order");
    }

    private void SpeakerNames(T t)
    {
        var (_, runner, _, loc) = Make(
            new LineStep("n1", "player", "Hi", false),
            new LineStep("n2", "narrator", "Wind", false),
            new LineStep("n3", "ghost", "Boo", true),
            new EndStep("n4", null));
        var names = new List<string>();
        runner.LineShown += (id, name, _, _) => names.Add(name);
        runner.StartDialog("p1", "g");
        runner.Advance(); runner.Advance();
        t.Eq(string.Join("|", names), "You||ghost", "fallback names (unknown speaker uses id)");

        var (_, runner2, _, loc2) = Make(new LineStep("n1", "player", "Hi", false), new LineStep("n2", "npc", "x", false));
        loc2.Known.Add("dialogkit.speaker.player"); loc2.Known.Add("npc.name");
        var got = new List<string>();
        runner2.LineShown += (_, name, _, _) => got.Add(name);
        runner2.StartDialog("p1", "g", "fr");
        runner2.Advance();
        t.Eq(string.Join("|", got), "dialogkit.speaker.player:fr|npc.name:fr", "names localized");
    }

    private void Errors(T t)
    {
        var (_, runner, _, _) = Make(new LineStep("n1", "npc", "Hello", false), new EndStep("n2", null));
        var errors = new List<string>();
        runner.DialogError += m => errors.Add(m);
        runner.Advance();
        t.Eq(errors.Count, 1, "advance without session reports error");
        runner.StartDialog("p1", "g");
        ((FakeSession)runner.Session!).ThrowOnNext = new InvalidOperationException("boom");
        runner.Advance();
        t.Eq(errors.Count, 2, "session exception reported");
        t.Check(errors[1].Contains("boom"), "message carried");
        t.Check(runner.IsRunning, "still running after error");

        var runner2 = new DialogRunner();
        var errs2 = new List<string>();
        runner2.DialogError += m => errs2.Add(m);
        runner2.StartDialog("p", "g");
        t.Eq(errs2.Count, 1, "start without engine reports error");
    }

    private void Events(T t)
    {
        var (engine, runner, bus, _) = Make(new LineStep("n1", "npc", "Hello", false), new EndStep("n2", null));
        var got = new List<string>();
        Godot.Collections.Dictionary? payload = null;
        runner.DialogEventRaised += (name, p) => { got.Add(name); payload = p; };
        runner.StartDialog("p1", "g");
        var sid = engine.Last!.SessionId;
        bus.Publish(new DialogEvent("mine", ParamBag.Of(("k", 3)), new DialogEventContext(sid, "p1", null, "g", null)));
        bus.Publish(new DialogEvent("other", ParamBag.Empty, new DialogEventContext("someone-else", "p1", null, "g", null)));
        t.Eq(string.Join(",", got), "mine", "only own session events");
        t.Eq(payload!["k"].AsDouble(), 3.0, "payload converted");
        runner.Advance(); // end
        bus.Publish(new DialogEvent("late", ParamBag.Empty, new DialogEventContext(sid, "p1", null, "g", null)));
        t.Eq(got.Count, 1, "unsubscribed after end");
    }

    private void Misc(T t)
    {
        var (engine, runner, _, _) = Make(new LineStep("n1", "npc", "Hello", false), new EndStep("n2", null));
        runner.StartForCharacter("p1", "npc", "");
        t.Eq(engine.LastCharacter, "npc", "character start");
        t.Eq(engine.LastLocale, TranslationServer.GetLocale(), "empty locale uses TranslationServer");

        var lines = 0;
        runner.LineShown += (_, _, _, _) => lines++;
        var snap = new DialogSnapshot("s9", "p1", "g", null, "n1", "en", Array.Empty<TranscriptEntry>());
        engine.Script = _ => new DialogStep[] { new LineStep("n1", "npc", "again", false) };
        runner.Restore(snap);
        t.Check(engine.Restored == snap, "restore forwarded");
        t.Eq(lines, 1, "restore shows current step");
    }

    private const string ClipA = "res://demo/voice/en/dlg.fenn_main.greet.wav";
    private const string ClipB = "res://demo/voice/en/dlg.fenn_main.bye.wav";

    private void Voice(T t)
    {
        var (_, runner, _, _) = Make(
            new LineStep("n1", "npc", "Hello", false, ClipA),
            new LineStep("n2", "npc", "Silent", false),
            new ChoiceStep("n3", "Pick", new[] { new PresentedOption("a", "A", true, null, ClipB), new PresentedOption("b", "B", true, null) }, ClipA),
            new EndStep("n4", null));
        var log = new List<string>();
        Godot.Collections.Array? opts = null;
        runner.LineShown += (_, _, text, _) => log.Add("line:" + text);
        runner.ChoicesPresented += (prompt, o) => { log.Add("choices"); opts = o; };
        runner.VoiceRequested += path => log.Add("voice:" + path);
        runner.StartDialog("p1", "g");
        runner.Advance();
        runner.Advance();
        t.Eq(string.Join(",", log), $"line:Hello,voice:{ClipA},line:Silent,choices,voice:{ClipA}", "VoiceRequested follows its step, none for a silent line");
        t.Eq(opts![0].AsGodotDictionary()["voice"].AsString(), ClipB, "option voice path in dictionary");
        t.Eq(opts![1].AsGodotDictionary()["voice"].AsString(), "", "option without voice has empty path");
        t.Check(!runner.PlayVoice(ClipA), "PlayVoice without a player returns false");
    }

    private void VoicePlayback(T t)
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var (_, runner, _, _) = Make(
            new LineStep("n1", "npc", "Hello", false, ClipA),
            new LineStep("n2", "npc", "Silent", false),
            new LineStep("n3", "npc", "Again", false, ClipB),
            new EndStep("n4", null));
        var player = new AudioStreamPlayer { Name = "VoicePlayer" };
        runner.AddChild(player);
        root.AddChild(runner);
        runner.VoicePlayer = runner.GetPathTo(player);
        t.Check(runner.AutoPlayVoice, "AutoPlayVoice defaults to true");
        var finished = 0;
        runner.VoiceFinished += () => finished++;

        runner.StartDialog("p1", "g");
        t.Check(player.Playing, "voice plays when the line is shown");
        t.Eq(player.Stream?.ResourcePath, ClipA, "player holds the requested stream");
        runner.Advance();
        t.Check(!player.Playing, "voice stops when the step changes");
        t.Eq(finished, 0, "stopping early does not emit VoiceFinished");
        runner.Advance();
        t.Eq(player.Stream?.ResourcePath, ClipB, "next voice loaded");
        player.EmitSignal(AudioStreamPlayer.SignalName.Finished);
        t.Eq(finished, 1, "VoiceFinished emitted when the clip ends");
        player.EmitSignal(AudioStreamPlayer.SignalName.Finished);
        t.Eq(finished, 1, "VoiceFinished once per clip");

        runner.StopVoice();
        runner.AutoPlayVoice = false;
        var requested = 0;
        runner.VoiceRequested += _ => requested++;
        var (_, runner2, _, _) = Make(new LineStep("n1", "npc", "Hello", false, ClipA), new EndStep("n2", null));
        var player2 = new AudioStreamPlayer { Name = "P" };
        runner2.AddChild(player2);
        root.AddChild(runner2);
        runner2.VoicePlayer = runner2.GetPathTo(player2);
        runner2.AutoPlayVoice = false;
        runner2.VoiceRequested += _ => requested++;
        runner2.StartDialog("p1", "g");
        t.Eq(requested, 1, "signal still emitted without autoplay");
        t.Check(!player2.Playing, "AutoPlayVoice off does not play");
        t.Check(runner2.PlayVoice(ClipA) && player2.Playing, "manual PlayVoice plays");
        runner2.Advance();
        t.Check(!player2.Playing, "dialog end stops the voice");

        var (_, runner3, _, _) = Make(new LineStep("n1", "npc", "Hello", false, "res://missing/none.wav"));
        var player3 = new AudioStreamPlayer();
        runner3.AddChild(player3);
        root.AddChild(runner3);
        runner3.VoicePlayer = runner3.GetPathTo(player3);
        runner3.StartDialog("p1", "g");
        t.Check(!player3.Playing, "unloadable file is skipped silently");

        foreach (var r in new[] { runner, runner2, runner3 }) { root.RemoveChild(r); r.Free(); }
    }

    private void Refreshing(T t)
    {
        var (_, runner, _, _) = Make(
            new LineStep("n1", "npc", "Hello", false),
            new EndStep("n2", null));
        var lines = new List<string>();
        runner.LineShown += (_, _, text, _) => lines.Add(text);
        runner.Refresh();
        t.Eq(lines.Count, 0, "refresh without session does nothing");
        runner.StartDialog("p1", "g");
        var session = (FakeSession)runner.Session!;
        runner.Refresh();
        t.Eq(session.Refreshes, 1, "refresh forwarded to the session");
        t.Eq(lines.Count, 1, "unchanged step is not shown again");
        session.RefreshResult = () => new LineStep("n1", "npc", "Hello, friend", false);
        runner.Refresh();
        t.Eq(string.Join("|", lines), "Hello|Hello, friend", "changed line re-emitted");

        var (_, runner2, _, _) = Make(new ChoiceStep("c", "Pick", new[] { new PresentedOption("a", "A", true, null) }));
        var shown = 0;
        runner2.ChoicesPresented += (_, _) => shown++;
        runner2.StartDialog("p1", "g");
        var s2 = (FakeSession)runner2.Session!;
        runner2.Refresh();
        t.Eq(shown, 1, "equal choice step (new list instance) is not re-emitted");
        s2.RefreshResult = () => new ChoiceStep("c", "Pick", new[] { new PresentedOption("a", "A", true, null), new PresentedOption("b", "B", true, null) });
        runner2.Refresh();
        t.Eq(shown, 2, "choice step with a new option is re-emitted");

        var errors = new List<string>();
        runner2.DialogError += errors.Add;
        s2.RefreshResult = () => throw new InvalidOperationException("nope");
        runner2.Refresh();
        t.Eq(errors.Count, 1, "refresh failure reported through DialogError");
    }
}
