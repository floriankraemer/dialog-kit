#if TOOLS
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotTests;

public class TestDialogSaveFile
{
    private static DialogServices Services(DialogDatabase? db = null) => DialogServicesFactory.CreateInMemory(db ?? new DialogDatabase());

    public void Run(T t)
    {
        var dir = "user://dialogkit_test_save_" + OS.GetProcessId();
        var path = dir + "/slot1.save.json";
        try
        {
            t.Check(DialogSaveFile.Load(path, Services()) is null, "missing file loads as null");

            var a = Services();
            a.Standing.ChangePersonal("p1", "mira", 8);
            a.Quests.Start("p1", "q");
            a.Variables.Set(new VariableKey(VariableScope.Global, "", "gold"), 12);
            a.Visits.RecordOptionChosen("p1", "g", "o");
            DialogSaveFile.Save(path, a);
            t.Check(FileAccess.FileExists(path), "save creates the file and its folder");
            t.Check(!FileAccess.FileExists(path + ".tmp"), "no temp file is left behind");
            t.Check(FileAccess.GetFileAsString(path).Contains("\"format\": 1"), "file holds the JSON format");

            var b = Services();
            b.Quests.Start("p1", "stale");
            var data = DialogSaveFile.Load(path, b);
            t.Check(data is not null, "load returns the data");
            t.Eq(b.Standing.GetPersonal("p1", "mira"), 8.0, "standing restored");
            t.Eq(b.Quests.GetState("p1", "q"), QuestState.Active, "quest restored");
            t.Eq(b.Quests.GetState("p1", "stale"), QuestState.NotStarted, "import replaces content");
            t.Eq(b.Variables.Get(new VariableKey(VariableScope.Global, "", "gold")), (object)12.0, "variable restored");
            t.Check(b.Visits.WasOptionChosen("p1", "g", "o"), "visit restored");

            DialogSaveFile.Save(path, b);
            t.Check(DialogSaveFile.Load(path, Services()) is not null, "overwriting works");

            using (var f = FileAccess.Open(path, FileAccess.ModeFlags.Write)) f.StoreString("{\"format\":99}");
            var threw = false;
            try { DialogSaveFile.Load(path, Services()); } catch (DialogFormatException) { threw = true; }
            t.Check(threw, "newer format throws DialogFormatException");

            Runner(t);
        }
        finally
        {
            using var d = DirAccess.Open(dir);
            if (d != null) { d.Remove("slot1.save.json"); d.Remove("slot1.save.json.tmp"); }
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(dir));
        }
    }

    private static void Runner(T t)
    {
        var db = new DialogDatabase();
        db.AddOrReplace(new DialogGraph
        {
            Id = "g", EntryNodeId = "l",
            Nodes = new DialogNode[] { new LineNode { Id = "l", Text = new LocalizedText("", "Hi"), Next = "e" }, new EndNode { Id = "e" } },
        });
        var services = Services(db);
        using var engine = new DialogEngine(services);
        var runner = new DialogRunner();
        t.Check(runner.Snapshot() is null, "no snapshot before a dialog starts");
        runner.Initialize(engine);
        runner.StartDialog("p1", "g", "en");
        var snap = runner.Snapshot();
        t.Check(snap is not null && snap.NodeId == "l", "snapshot of the running dialog");

        var path = "user://dialogkit_test_save_runner.json";
        DialogSaveFile.Save(path, services, new[] { runner.Session! });
        var restored = DialogSaveFile.Load(path, Services(db));
        t.Eq(restored?.Sessions.Count ?? 0, 1, "session saved in the file");
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        runner.Free();
    }
}
#endif
