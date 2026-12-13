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
}
