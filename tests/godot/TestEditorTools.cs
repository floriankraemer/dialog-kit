#if TOOLS
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Editor;
using DialogKit.Serialization;
using Godot;
using static DialogKit.GodotTests.PanelFixture;

namespace DialogKit.GodotTests;

public class TestEditorTools
{
    public void Run(T t)
    {
        Validation(t);
        Preview(t);
        PreviewContext(t);
        Surface(t);
    }

    private static void Validation(T t)
    {
        using var f = new PanelFixture();
        f.Open();
        var issues = f.Panel.ValidateNow();
        var dangling = issues.FirstOrDefault(i => i.Code == "dangling_target");
        t.Check(dangling is { GraphId: "broken", NodeId: "a", Severity: IssueSeverity.Error }, "validator lists the dangling target");
        t.Eq(f.Panel.ValidateTab.List.ItemCount, issues.Count, "one list item per issue");
        t.Check(f.Panel.ValidateTab.List.GetItemIcon(0) is not null, "severity icon");

        // The validator sees unsaved edits of the open graph.
        f.Panel.CurrentEditor!.AddNode("line", "orphan");
        t.Check(f.Panel.ValidateNow().Any(i => i.Code == "unreachable_node" && i.NodeId == "orphan"), "unsaved edits are validated");

        // Broken files show up as issues.
        f.Workspace.Write(ContentKind.Graph, "junk", "{ not json");
        f.Panel.RefreshContent();
        t.Check(f.Panel.ValidateNow().Any(i => i.Code == "parse_error"), "unreadable files are reported");

        var index = f.Panel.ValidateTab.Issues.ToList().FindIndex(i => i.Code == "dangling_target");
        f.Panel.ValidateTab.Activate(index);
        t.Eq(f.Panel.OpenGraphId, "broken", "clicking an issue opens its graph");
        t.Eq(f.Panel.CurrentEditor!.SelectedNodeId, "a", "and selects the node");
        t.Check(f.Panel.View.GetGraphNode("a")!.Selected, "node selected in the view");
        t.Eq(f.Panel.Inspector.NodeId, "a", "inspector follows");
        t.Check(f.Panel.GetOpenEditor("town")!.IsDirty, "the unsaved graph stays open");
        t.Check(f.Panel.FocusNode("a") && !f.Panel.FocusNode("missing"), "FocusNode reports unknown nodes");
    }

    private static void Preview(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var p = f.Panel.PreviewTab;
        var highlights = new System.Collections.Generic.List<string?>();
        p.CurrentNodeChanged += highlights.Add;
        p.StartAsync().GetAwaiter().GetResult();
        t.Check(p.TranscriptText.Contains("Hello"), "transcript shows the first line");
        t.Check(!p.ContinueButton.Disabled && p.ChoiceButtons.Count == 0, "line step: continue enabled");
        t.Eq(f.Panel.View.HighlightedNodeId, "greet", "current node highlighted in the graph");
        p.ContinueAsync().GetAwaiter().GetResult();
        t.Eq(p.ChoiceButtons.Count, 2, "choices shown as buttons");
        t.Eq(p.ChoiceButtons[0].Text, "Quest", "button text");
        t.Check(p.ContinueButton.Disabled, "continue disabled at a choice");
        t.Eq(f.Panel.View.HighlightedNodeId, "ask", "highlight follows");
        p.ChooseAsync("o1").GetAwaiter().GetResult();
        t.Check(p.EventNames.Contains("quest.reward"), "events are logged");
        t.Check(p.TranscriptText.Contains("[end: done]"), "end shown");
        t.Check(p.ChoiceButtons.Count == 0 && p.ContinueButton.Disabled, "nothing left to press");
        t.Check(highlights.Contains("reward") || highlights.Contains("bye"), "highlight events raised");

        p.StartAsync().GetAwaiter().GetResult();
        t.Check(!p.EventNames.Contains("quest.reward") && p.CurrentStep is LineStep, "restart clears the log");

        // Starting at the selected node, with unsaved edits.
        ed.SelectedNodeId = "ask";
        p.StartAsync(true).GetAwaiter().GetResult();
        t.Check(p.CurrentStep is ChoiceStep { NodeId: "ask" }, "start at selected node");
        ed.AddNode("line", "extra");
        ed.ReplaceNode(((LineNode)ed.Graph.FindNode("extra")!) with { Text = new LocalizedText("", "Unsaved line") });
        ed.SelectedNodeId = "extra";
        p.StartAsync(true).GetAwaiter().GetResult();
        t.Check(p.TranscriptText.Contains("Unsaved line"), "preview plays the unsaved document");

        f.Panel.OpenGraph("broken");
        p.Reset();
        t.Check(p.TranscriptText.Length == 0 && f.Panel.View.HighlightedNodeId is null, "reset clears the transcript and highlight");
    }

    private static void PreviewContext(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        var o2 = ((ChoiceNode)ed.Graph.FindNode("ask")!).Options[1];
        ed.ReplaceOption("ask", o2 with
        {
            Condition = new LeafCondition("flag", ParamBag.Of(("name", "met"))),
            Visibility = OptionVisibility.ShowDisabled,
            DisabledReason = new LocalizedText("", "Locked"),
        });
        var p = f.Panel.PreviewTab;
        p.StartAsync().GetAwaiter().GetResult();
        p.ContinueAsync().GetAwaiter().GetResult();
        var locked = p.ChoiceButtons.First(b => b.Name == "choice_o2");
        t.Check(locked.Disabled && locked.Text.Contains("Locked") && locked.TooltipText == "Locked", "disabled option shows its reason");

        p.ContextEditors.Variables.Text = "dialog.met=true";
        p.StartAsync().GetAwaiter().GetResult();
        p.ContinueAsync().GetAwaiter().GetResult();
        t.Check(!p.ChoiceButtons.First(b => b.Name == "choice_o2").Disabled, "variable context enables the option");

        p.ContextEditors.Variables.Text = "";
        p.ContextEditors.Standing.Text = "elder=oops";
        p.StartAsync().GetAwaiter().GetResult();
        t.Check(p.ErrorText.Contains("not a number") && p.TranscriptText.Length == 0, "context parse errors are shown, not thrown");
        p.ContextEditors.Standing.Text = "elder=20\n# comment";
        p.ContextEditors.Factions.Text = "guild=5";
        p.ContextEditors.Quests.Text = "q1=active";
        p.ContextEditors.Locale.Text = "de";
        p.StartAsync().GetAwaiter().GetResult();
        t.Check(p.ErrorText.Length == 0 && p.CurrentStep is LineStep, "valid context starts");
        p.ContextEditors.Quests.Text = "q1=maybe";
        p.StartAsync().GetAwaiter().GetResult();
        t.Check(p.ErrorText.Contains("state"), "bad quest state is shown");
    }

    private static void Surface(T t)
    {
        using var f = new PanelFixture();
        var surface = new DialogEditorSurface(f.Panel);
        var s = surface.Status();
        t.Check(s["openGraph"] is null && (bool)s["dirty"]! == false && (int)s["nodeCount"]! == 0, "status without open graph");
        surface.Open("town");
        t.Eq(surface.OpenGraphId, "town", "open");
        surface.FocusNode("ask");
        surface.GetOpenEditor("town")!.SetEntry("ask");
        s = surface.Status();
        t.Check((string?)s["openGraph"] == "town" && (bool)s["dirty"]! && (string?)s["selectedNode"] == "ask" && (int)s["nodeCount"]! == 4, "status after edit");
        t.Check((bool)s["canUndo"]! && !(bool)s["canRedo"]!, "undo/redo flags");
        t.Check(surface.Undo() && surface.Redo() && !surface.Redo(), "undo/redo through the surface");
        surface.Save("town");
        t.Check(!(bool)surface.Status()["dirty"]!, "save through the surface");
        t.Eq(f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "town")!).EntryNodeId, "ask", "written");
        var other = f.Serializer.ReadGraph(f.Workspace.Read(ContentKind.Graph, "town")!) with { EntryNodeId = "greet" };
        f.Workspace.Write(ContentKind.Graph, "town", f.Serializer.Write(other));
        surface.Refresh("town");
        t.Eq(surface.GetOpenEditor("town")!.Graph.EntryNodeId, "greet", "refresh re-reads a clean document");
        t.Check(Throws(() => surface.FocusNode("missing")), "focus on unknown node throws DialogException");
        t.Check(Throws(() => surface.Open("missing")), "open unknown dialog throws DialogException");
        t.Check(Throws(() => surface.Save("broken")), "saving a dialog that is not open throws");
    }

    private static bool Throws(System.Action a)
    {
        try { a(); return false; }
        catch (DialogException) { return true; }
    }
}
#endif
