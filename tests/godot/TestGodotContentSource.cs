using System.Linq;
using DialogKit.GodotAdapters;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotTests;

public class TestGodotContentSource
{
    public void Run(T t)
    {
        const string root = "user://dialogkit_test_content";
        DirAccess.MakeDirRecursiveAbsolute(root + "/sub/deeper");
        Write(root + "/b.dialog.json", "{\"g\":1}");
        Write(root + "/a.character.json", "{\"c\":1}");
        Write(root + "/sub/f.faction.json", "{\"f\":1}");
        Write(root + "/sub/deeper/z.dialog.json", "{\"z\":1}");
        Write(root + "/sub/readme.txt", "ignore");
        Write(root + "/sub/other.json", "{}");
        try
        {
            var files = new GodotContentSource(root).ReadAll().ToList();
            t.Eq(string.Join(",", files.Select(f => f.Path)),
                "a.character.json,b.dialog.json,sub/deeper/z.dialog.json,sub/f.faction.json", "relative sorted paths, only content files");
            t.Eq(files[0].Text, "{\"c\":1}", "text read");
            t.Eq(new GodotContentSource("user://dialogkit_missing_dir").ReadAll().Count(), 0, "missing dir is empty");
            t.Check(ContentFileNames.KindOf(files[1].Path) == ContentKind.Graph, "kind detection works on paths");
        }
        finally
        {
            Delete(root);
        }
        t.Check(!DirAccess.DirExistsAbsolute(root), "cleaned up");
    }

    private static void Write(string path, string text)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        f.StoreString(text);
    }

    private static void Delete(string dir)
    {
        var d = DirAccess.Open(dir);
        if (d == null) return;
        foreach (var sub in d.GetDirectories()) Delete(dir + "/" + sub);
        foreach (var f in d.GetFiles()) d.Remove(f);
        DirAccess.RemoveAbsolute(dir);
    }
}
