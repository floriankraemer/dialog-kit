using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class SnapshotTests
{
    private static DialogGraph G() => Graph("main", "l", "mira",
        Line("l", "Hi", "c"),
        new ChoiceNode { Id = "c", Prompt = T("Well?"), Options = new[]
        {
            new DialogOption { Id = "a", Text = T("A"), Target = "ai", Effects = new[] { new EffectDef("quest_start", ParamBag.Of(("quest", "q"))) } },
        } },
        new AiLineNode { Id = "ai", Fallback = T("fb"), Next = "e" },
        new EndNode { Id = "e", Outcome = "fin" });

    [Fact]
    public async Task LineRestore_RendersSameStepWithoutSideEffects()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        var step = await s.StartAsync();
        var snap = s.Snapshot();
        var before = f.Log.Events.Count;
        var visits = f.Visits.GetVisitCount("p1", "main", "l");

        var restored = f.Engine.Restore(snap);
        Assert.Equal(step, restored.Current);
        Assert.Equal(s.SessionId, restored.SessionId);
        Assert.Equal(before, f.Log.Events.Count);
        Assert.Equal(visits, f.Visits.GetVisitCount("p1", "main", "l"));
        Assert.Equal(s.Transcript, restored.Transcript);
        Assert.IsType<ChoiceStep>(await restored.AdvanceAsync());
    }

    [Fact]
    public async Task ChoiceRestore_ReevaluatesOptionsAndCanContinue()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        var step = await s.AdvanceAsync();
        var transcriptCount = s.Transcript.Count;
        var restored = f.Engine.Restore(s.Snapshot());
        var restoredStep = Assert.IsType<ChoiceStep>(restored.Current);
        Assert.Equal(((ChoiceStep)step).Options, restoredStep.Options);
        Assert.Equal(((ChoiceStep)step).Prompt, restoredStep.Prompt);
        Assert.Equal(transcriptCount, restored.Transcript.Count);
        var end = await restored.ChooseAsync("a");
        Assert.Equal("fb", Assert.IsType<LineStep>(end).Text);
        Assert.Equal(QuestState.Active, f.Quests.GetState("p1", "q"));
    }

    [Fact]
    public async Task AiLineRestore_ShowsSameGeneratedTextWithoutCallingAi()
    {
        var syn = new FakeSynthesizer();
        using var f = new RuntimeFixture(syn, graphs: G());
        var s = f.Session();
        await s.StartAsync();
        await s.AdvanceAsync();
        var step = Assert.IsType<LineStep>(await s.ChooseAsync("a"));
        var snap = s.Snapshot();
        Assert.Equal("generated", snap.CurrentGeneratedText);
        var calls = syn.Calls;
        var restored = f.Engine.Restore(snap);
        Assert.Equal(step, restored.Current);
        Assert.Equal(calls, syn.Calls);
    }

    [Fact]
    public async Task FinishedSession_RestoresAsEnded()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        await s.AdvanceAsync();
        await s.ChooseAsync("a");
        await s.AdvanceAsync();
        var snap = s.Snapshot();
        Assert.Null(snap.NodeId);
        var restored = f.Engine.Restore(snap);
        Assert.True(restored.IsFinished);
        Assert.IsType<EndStep>(restored.Current);
        await Assert.ThrowsAsync<System.InvalidOperationException>(() => restored.AdvanceAsync());
    }

    [Fact]
    public async Task RoundTripProducesNoDuplicateEvents()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        var restored = f.Engine.Restore(s.Snapshot());
        await restored.AdvanceAsync();
        Assert.Equal(1, f.Log.Names.Count(n => n == "dialog.started"));
        Assert.Equal(1, f.Log.Names.Count(n => n == "line.shown"));
        Assert.Equal(1, f.Visits.GetVisitCount("p1", "main", "l"));
    }

    [Fact]
    public async Task UnstartedSnapshotThrows_AndBadRestoreThrows()
    {
        using var f = new RuntimeFixture(graphs: G());
        Assert.Throws<System.InvalidOperationException>(() => f.Session().Snapshot());
        var snap = (await StartedSnapshot(f)) with { GraphId = "nope" };
        Assert.Throws<DialogException>(() => f.Engine.Restore(snap));
        var good = await StartedSnapshot(f);
        Assert.Throws<DialogException>(() => f.Engine.Restore(good with { NodeId = "zzz" }));
        Assert.Throws<DialogException>(() => f.Engine.Restore(good with { CharacterId = "ghost" }));
    }

    private static async Task<DialogSnapshot> StartedSnapshot(RuntimeFixture f)
    {
        var s = f.Session();
        await s.StartAsync();
        return s.Snapshot();
    }
}
