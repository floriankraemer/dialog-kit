#if TOOLS
using System.Linq;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotTests;

public class TestGodotWorkspace
{
    public void Run(T t)
    {
        var root = "user://dialogkit_test_ws_" + OS.GetProcessId();
        var ws = new GodotWorkspace(root);
        try
        {
            t.Eq(ws.List(ContentKind.Graph).Count, 0, "missing root lists nothing");
            t.Check(ws.Read(ContentKind.Graph, "a") is null, "missing read is null");

            ws.Write(ContentKind.Graph, "b", "{\"b\":1}");
            ws.Write(ContentKind.Graph, "a", "{\"a\":1}");
            ws.Write(ContentKind.Character, "c1", "{\"c\":1}");
            ws.Write(ContentKind.Faction, "f1", "{\"f\":1}");
            t.Eq(string.Join(",", ws.List(ContentKind.Graph)), "a,b", "graphs listed sorted");
            t.Eq(string.Join(",", ws.List(ContentKind.Character)), "c1", "characters listed");
            t.Eq(string.Join(",", ws.List(ContentKind.Faction)), "f1", "factions listed");
            t.Eq(ws.Read(ContentKind.Graph, "a"), "{\"a\":1}", "read back");
            t.Check(FileAccess.FileExists(root + "/a.dialog.json"), "file name by convention");
            t.Check(ws.Delete(ContentKind.Graph, "a"), "delete existing");
            t.Check(!ws.Delete(ContentKind.Graph, "a"), "delete missing is false");

            foreach (var bad in new[] { "", "../x", "a/b", "A", ".hidden", "a b", "a\\b", new string('a', 65) })
            {
                t.Check(Throws(() => ws.Write(ContentKind.Graph, bad, "{}")), "write rejects id '" + bad + "'");
                t.Check(Throws(() => ws.Read(ContentKind.Graph, bad)), "read rejects id '" + bad + "'");
                t.Check(Throws(() => ws.Delete(ContentKind.Graph, bad)), "delete rejects id '" + bad + "'");
            }

            ws.WriteFile("i18n/dialog.csv", "k,en\n");
            t.Eq(ws.ReadFile("i18n/dialog.csv"), "k,en\n", "aux file round trip, folder created");
            ws.WriteFile("data.json", "{}");
            t.Check(ws.ReadFile("missing.csv") is null, "missing aux file is null");
            foreach (var bad in new[] { "../x.csv", "/x.csv", "a/../x.csv", "x.txt", "x", "a//x.csv", "C:/x.csv", "a\\x.csv", "res://x.csv", "x.CSV", ".csv", "", "a/.json" })
            {
                t.Check(Throws(() => ws.WriteFile(bad, "x")), "WriteFile rejects '" + bad + "'");
                t.Check(Throws(() => ws.ReadFile(bad)), "ReadFile rejects '" + bad + "'");
            }
        }
        finally
        {
            Cleanup(root);
        }
        t.Check(!DirAccess.DirExistsAbsolute(root), "workspace temp folder cleaned up");
    }

    private static bool Throws(System.Action a)
    {
        try { a(); return false; }
        catch (DialogException) { return true; }
    }

    internal static void Cleanup(string dir)
    {
        var d = DirAccess.Open(dir);
        if (d == null) return;
        foreach (var sub in d.GetDirectories()) Cleanup(dir + "/" + sub);
        foreach (var f in d.GetFiles()) d.Remove(f);
        DirAccess.RemoveAbsolute(dir);
    }
}
#endif
