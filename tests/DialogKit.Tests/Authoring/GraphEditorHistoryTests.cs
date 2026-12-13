using System.Collections.Generic;
using DialogKit.Authoring;
using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class GraphEditorHistoryTests
{
    private static GraphEditor Editor(int limit = 200) => new(AuthoringFixture.Sample(), limit);

    [Fact]
    public void StartsCleanWithoutHistory()
    {
        var e = Editor();
        Assert.False(e.IsDirty);
        Assert.False(e.CanUndo);
        Assert.False(e.CanRedo);
    }

    [Fact]
    public void EditMakesDirtyAndMarkSavedCleans()
    {
        var e = Editor();
        e.MoveNode("greet", new NodePosition(1, 1));
        Assert.True(e.IsDirty);
        e.MarkSaved();
        Assert.False(e.IsDirty);
    }

    [Fact]
    public void UndoRedoRestoreSnapshots()
    {
        var e = Editor();
        var original = e.Graph;
        e.MoveNode("greet", new NodePosition(1, 1));
        var edited = e.Graph;
        Assert.True(e.CanUndo);
        e.Undo();
        Assert.Same(original, e.Graph);
        Assert.False(e.IsDirty);
        Assert.True(e.CanRedo);
        e.Redo();
        Assert.Same(edited, e.Graph);
        Assert.True(e.IsDirty);
    }

    [Fact]
    public void UndoPastSavedPointIsDirty()
    {
        var e = Editor();
        e.MoveNode("greet", new NodePosition(1, 1));
        e.MarkSaved();
        e.Undo();
        Assert.True(e.IsDirty);
        e.Redo();
        Assert.False(e.IsDirty);
    }

    [Fact]
    public void NewEditClearsRedo()
    {
        var e = Editor();
        e.MoveNode("greet", new NodePosition(1, 1));
        e.Undo();
        e.MoveNode("greet", new NodePosition(2, 2));
        Assert.False(e.CanRedo);
    }

    [Fact]
    public void UndoRedoOnEmptyStacksThrowOrNoop()
    {
        var e = Editor();
        Assert.Throws<DialogException>(() => e.Undo());
        Assert.Throws<DialogException>(() => e.Redo());
    }

    [Fact]
    public void UndoLimitDropsOldestSteps()
    {
        var e = Editor(3);
        for (var i = 1; i <= 5; i++) e.MoveNode("greet", new NodePosition(i, 0));
        var undone = 0;
        while (e.CanUndo) { e.Undo(); undone++; }
        Assert.Equal(3, undone);
        Assert.Equal(new NodePosition(2, 0), e.Graph.Layout["greet"]);
    }

    [Fact]
    public void FailedOperationLeavesNoStepAndNoEvent()
    {
        var e = Editor();
        var events = 0;
        e.Changed += _ => events++;
        Assert.Throws<DialogException>(() => e.RemoveNode("zzz"));
        Assert.False(e.CanUndo);
        Assert.False(e.IsDirty);
        Assert.Equal(0, events);
    }

    [Fact]
    public void ChangedReportsDescriptionAndAffectedNodes()
    {
        var e = Editor();
        var changes = new List<GraphChange>();
        e.Changed += changes.Add;
        e.Connect("greet", "next", "bye");
        var c = Assert.Single(changes);
        Assert.False(string.IsNullOrWhiteSpace(c.Description));
        Assert.Contains("greet", c.AffectedNodeIds);
    }

    [Fact]
    public void UndoAndRedoRaiseChanged()
    {
        var e = Editor();
        e.MoveNode("greet", new NodePosition(1, 1));
        var changes = new List<GraphChange>();
        e.Changed += changes.Add;
        e.Undo();
        e.Redo();
        Assert.Equal(2, changes.Count);
        Assert.Contains("greet", changes[0].AffectedNodeIds);
    }

    [Fact]
    public void BatchIsOneUndoStepAndOneEvent()
    {
        var e = Editor();
        var original = e.Graph;
        var changes = new List<GraphChange>();
        e.Changed += changes.Add;
        e.Batch("Build branch", b =>
        {
            var id = b.AddNode(NodeKinds.Line);
            b.Connect(id, "next", "bye");
            b.MoveNode(id, new NodePosition(7, 7));
        });
        var c = Assert.Single(changes);
        Assert.Equal("Build branch", c.Description);
        Assert.Contains("line_1", c.AffectedNodeIds);
        Assert.Contains("bye", c.AffectedNodeIds);
        e.Undo();
        Assert.Same(original, e.Graph);
        Assert.False(e.CanUndo);
    }

    [Fact]
    public void BatchRollsBackWhenAnOperationFails()
    {
        var e = Editor();
        var original = e.Graph;
        var events = 0;
        e.Changed += _ => events++;
        Assert.Throws<DialogException>(() => e.Batch("bad", b =>
        {
            b.AddNode(NodeKinds.Line);
            b.RemoveNode("zzz");
        }));
        Assert.Same(original, e.Graph);
        Assert.False(e.CanUndo);
        Assert.Equal(0, events);
    }

    [Fact]
    public void NestedBatchesCollapseIntoOuterStep()
    {
        var e = Editor();
        e.Batch("outer", b => b.Batch("inner", i => i.AddNode(NodeKinds.Line)));
        e.Undo();
        Assert.False(e.CanUndo);
    }

    [Fact]
    public void EmptyBatchCreatesNoStep()
    {
        var e = Editor();
        e.Batch("nothing", _ => { });
        Assert.False(e.CanUndo);
    }
}
