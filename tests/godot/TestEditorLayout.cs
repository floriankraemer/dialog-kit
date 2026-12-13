#if TOOLS
using System.Linq;
using DialogKit.Editor;
using Godot;

namespace DialogKit.GodotTests;

/// <summary>Layout regressions found by looking at the real editor: panel sizes at a typical window size and the fit-to-view of the graph.</summary>
public class TestEditorLayout
{
    public void Run(T t)
    {
        PanelsKeepUsableWidths(t);
        PreviewControlsHaveRoom(t);
        FitToViewShowsAllNodes(t);
        UnplacedNodesDoNotOverlap(t);
        ThemeColorFallsBackOutsideTheEditor(t);
    }

    /// <summary>Runs the container sort top-down (a headless test has no frame loop to do it).</summary>
    private static void Layout(Node node)
    {
        if (node is Container c) c.Notification((int)Container.NotificationSortChildren);
        foreach (var child in node.GetChildren()) Layout(child);
    }

    private static void PanelsKeepUsableWidths(T t)
    {
        using var f = new PanelFixture();
        f.Open();
        f.Panel.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        f.Panel.Size = new Vector2(1280, 720);
        Layout(f.Panel);
        var browser = f.Panel.Browser.Size.X;
        var inspector = f.Panel.Tabs.Size.X;
        var graph = f.Panel.View.Size.X;
        t.Check(browser >= EditorUi.Px(340), $"browser wide enough for its three tabs ({browser})");
        t.Check(inspector >= EditorUi.Px(500), $"inspector wide enough for its five tabs ({inspector})");
        t.Check(graph >= 300, $"graph keeps room at 1280 wide ({graph})");
        t.Check(browser + inspector + graph <= 1280 + 1, "columns fit the window");
        t.Check(f.Panel.View.Size.Y > 300 && f.Panel.Tabs.Size.Y > 300, "columns are tall");
        foreach (var split in f.Panel.FindChildren("*", "HSplitContainer", true, false).Cast<HSplitContainer>())
            t.Check(split.SplitOffsets.All(o => o >= -1280 && o <= 1280), "split offsets in range");
        t.Check(f.Panel.Tabs.GetTabCount() == 5, "five inspector tabs");
    }

    private static void PreviewControlsHaveRoom(T t)
    {
        using var f = new PanelFixture();
        var (standing, factions, quests, variables, locale) = f.Panel.PreviewTab.ContextEditors;
        foreach (var edit in new[] { standing, factions, quests, variables })
            t.Check(edit.CustomMinimumSize.Y >= EditorUi.Px(64), $"{edit.Name} shows at least three lines");
        t.Check(locale.SizeFlagsHorizontal.HasFlag(Control.SizeFlags.Expand), "locale field expands");
        t.Check(f.Panel.PreviewTab.GetNodeOrNull<RichTextLabel>("transcript")?.CustomMinimumSize.Y >= EditorUi.Px(150), "transcript has height");
    }

    private static void FitToViewShowsAllNodes(T t)
    {
        using var f = new PanelFixture();
        f.Open();
        var view = f.Panel.View;
        view.Size = new Vector2(700, 500);
        foreach (var id in view.NodeIds) view.GetGraphNode(id)!.Size = view.GetGraphNode(id)!.GetCombinedMinimumSize();
        t.Check(view.FitToView(), "fit succeeds once nodes have a size");
        t.Check(view.Zoom < 1f, $"a graph wider than the view is zoomed out ({view.Zoom})");
        foreach (var id in view.NodeIds)
        {
            var gn = view.GetGraphNode(id)!;
            var topLeft = gn.PositionOffset * view.Zoom - view.ScrollOffset;
            var bottomRight = topLeft + gn.Size * view.Zoom;
            t.Check(topLeft.X >= 0 && topLeft.Y >= 0 && bottomRight.X <= view.Size.X && bottomRight.Y <= view.Size.Y, $"node {id} is inside the view after fit");
        }
        view.Size = new Vector2(5000, 3000);
        view.FitToView();
        t.Check(Mathf.IsEqualApprox(view.Zoom, 1f), "a small graph is not zoomed in");
        var empty = new DialogGraphView { Size = new Vector2(10, 10) };
        t.Check(empty.FitToView(), "an empty view fits trivially");
        empty.Free();
    }

    private static void UnplacedNodesDoNotOverlap(T t)
    {
        var lines = Enumerable.Range(0, 8).Select(i => (DialogKit.Core.DialogNode)new DialogKit.Core.LineNode { Id = "n" + i, Text = new DialogKit.Core.LocalizedText("", "x"), Next = i < 7 ? "n" + (i + 1) : null }).ToArray();
        var graph = new DialogKit.Core.DialogGraph { Id = "g", EntryNodeId = "n0", Nodes = lines };
        var view = new DialogGraphView { Size = new Vector2(1400, 900) };
        view.Bind(new DialogKit.Authoring.GraphEditor(graph), null);
        foreach (var id in view.NodeIds) view.GetGraphNode(id)!.Size = id == "n2" ? new Vector2(220, 600) : new Vector2(220, 120);
        t.Check(view.FitToView(), "fit works");
        var rects = view.NodeIds.Select(id => new Rect2(view.GetGraphNode(id)!.PositionOffset, view.GetGraphNode(id)!.Size)).ToList();
        var overlap = false;
        for (var i = 0; i < rects.Count; i++)
            for (var j = i + 1; j < rects.Count; j++)
                overlap |= rects[i].Intersects(rects[j]);
        t.Check(!overlap, "nodes without stored positions do not overlap, even with a tall one in the row");
        view.Free();
    }

    private static void ThemeColorFallsBackOutsideTheEditor(T t)
    {
        var fallback = new Color(0.1f, 0.2f, 0.3f);
        t.Eq(EditorUi.ThemeColor("accent_color", fallback), fallback, "fallback color without an editor");
        t.Eq(EditorUi.Scale, 1f, "scale is 1 without an editor");
    }
}
#endif
