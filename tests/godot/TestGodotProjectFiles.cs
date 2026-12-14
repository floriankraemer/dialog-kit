using DialogKit.GodotAdapters;

namespace DialogKit.GodotTests;

public class TestGodotProjectFiles
{
    public void Run(T t)
    {
        var files = new GodotProjectFiles();
        t.Check(files.Exists("res://project.godot"), "existing project file");
        t.Check(files.Exists("res://demo/voice/en/dlg.fenn_main.greet.wav"), "existing voice file");
        t.Check(!files.Exists("res://demo/voice/en/nope.wav"), "missing file");
        t.Check(!files.Exists("res://../outside.txt"), "parent segment rejected");
        t.Check(!files.Exists("res://demo/./voice"), "dot segment rejected");
        t.Check(!files.Exists("user://x.wav"), "other scheme rejected");
        t.Check(!files.Exists("C:/Windows/win.ini"), "absolute path rejected");
        t.Check(!files.Exists("res://a\\b"), "backslash rejected");
        t.Check(!files.Exists(""), "empty rejected");
    }
}
