#if TOOLS
using System;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Debug tool, inactive unless the environment variable <c>DIALOGKIT_EDITOR_SHOT</c> (a PNG path) is set. Once the editor has
/// settled it switches to the Dialog main screen, opens the graph named by <c>DIALOGKIT_EDITOR_SHOT_GRAPH</c> (default
/// <c>mara_main</c>), selects its entry node, saves a screenshot of the editor window, then (with the Preview tab shown after
/// a started preview) saves a second one next to it named <c>*-preview.png</c>, and quits the editor.
/// </summary>
[Tool]
public partial class EditorScreenshotHook : Node
{
    public const string ShotVar = "DIALOGKIT_EDITOR_SHOT";
    public const string GraphVar = "DIALOGKIT_EDITOR_SHOT_GRAPH";

    private DialogEditorPanel? _panel;
    private EditorDock? _dock;
    private string _path = "";
    private int _frame;
    private int _stage;

    /// <summary>Adds the hook below <paramref name="parent"/> when the environment asks for it.</summary>
    public static void StartIfRequested(Node parent, DialogEditorPanel panel, EditorDock dock)
    {
        var path = System.Environment.GetEnvironmentVariable(ShotVar);
        if (string.IsNullOrWhiteSpace(path)) return;
        parent.AddChild(new EditorScreenshotHook { _panel = panel, _dock = dock, _path = path });
    }

    public override void _Process(double delta)
    {
        _frame++;
        try
        {
            Step();
        }
        catch (Exception e)
        {
            GD.PushError("DialogKit screenshot hook failed: " + e);
            GetTree().Quit(1);
        }
    }

    private void Step()
    {
        if (_panel is null) return;
        switch (_stage)
        {
            case 0 when _frame > 240:
                _dock?.MakeVisible();
                _panel.OpenGraph(System.Environment.GetEnvironmentVariable(GraphVar) is { Length: > 0 } g ? g : "mara_main");
                var entry = _panel.CurrentEditor!.Graph.EntryNodeId;
                _panel.View.SelectNode(entry);
                _panel.Inspector.ShowNode(entry);
                _panel.Tabs.CurrentTab = 0;
                Next();
                break;
            case 1 when _frame > 60:
                Capture(_path);
                _ = _panel.PreviewTab.StartAsync();
                _panel.Tabs.CurrentTab = _panel.Tabs.GetTabCount() - 1;
                Next();
                break;
            case 2 when _frame > 30:
                Capture(System.IO.Path.ChangeExtension(_path, null) + "-preview.png");
                GetTree().Quit();
                _stage = 3;
                break;
        }
    }

    private void Next()
    {
        _stage++;
        _frame = 0;
    }

    private static void Capture(string path)
    {
        var image = EditorInterface.Singleton.GetBaseControl().GetViewport().GetTexture().GetImage();
        var error = image.SavePng(path);
        GD.Print($"DialogKit screenshot {path}: {error} ({image.GetWidth()}x{image.GetHeight()})");
    }
}
#endif
