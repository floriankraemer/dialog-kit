using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class ListenerErrorTests
{
    private static DialogGraph G() => Graph("main", "l", "mira",
        Line("l", "Hi", "c"),
        new ChoiceNode { Id = "c", Prompt = T("Well?"), Options = new[]
        {
            new DialogOption { Id = "a", Text = T("A"), Target = "e", Effects = new[] { new EffectDef("quest_start", ParamBag.Of(("quest", "q"))) } },
        } },
        new EndNode { Id = "e", Outcome = "fin" });

    private static (DialogEngine, RuntimeFixture, List<Exception>) Engine(string throwOn)
    {
        var errors = new List<Exception>();
        var f = new RuntimeFixture(graphs: G());
        f.Services.Events.Subscribe(throwOn, _ => throw new InvalidOperationException("boom"));
        var engine = new DialogEngine(f.Services with { OnListenerError = errors.Add });
        return (engine, f, errors);
    }

    [Fact]
    public async Task ThrowingListenerOnChoose_StillAdvancesAndAppliesEffectsOnce()
    {
        var (engine, f, errors) = Engine("option.chosen");
        using var _ = f;
        var s = engine.CreateSession("p1", "main", "en");
        await s.StartAsync();
        await s.AdvanceAsync();
        var end = await s.ChooseAsync("a");
        Assert.IsType<EndStep>(end);
        Assert.True(s.IsFinished);
        Assert.Single(s.Transcript, e => e.OptionId == "a");
        Assert.Contains(errors, e => e is AggregateException);
    }

    [Fact]
    public async Task ThrowingListenerOnLine_StillShowsLine()
    {
        var (engine, f, errors) = Engine("line.shown");
        using var _ = f;
        var s = engine.CreateSession("p1", "main", "en");
        var step = await s.StartAsync();
        Assert.IsType<LineStep>(step);
        Assert.Same(step, s.Current);
        Assert.Single(s.Transcript);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public async Task ThrowingListenerOnNodeEntered_StillRuns()
    {
        var (engine, f, errors) = Engine("node.entered");
        using var _ = f;
        var s = engine.CreateSession("p1", "main", "en");
        Assert.IsType<LineStep>(await s.StartAsync());
        Assert.NotEmpty(errors);
        Assert.Equal(1, f.Visits.GetVisitCount("p1", "main", "l"));
    }
}

public class SnapshotOutcomeTests
{
    [Fact]
    public async Task FinishedSession_RestoresOutcome()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "e", null, new EndNode { Id = "e", Outcome = "fin" }));
        var s = f.Session();
        await s.StartAsync();
        var snap = s.Snapshot();
        Assert.Equal("fin", snap.Outcome);
        var restored = f.Engine.Restore(snap);
        Assert.True(restored.IsFinished);
        Assert.Equal("fin", Assert.IsType<EndStep>(restored.Current).Outcome);
        Assert.Equal("fin", restored.Snapshot().Outcome);
    }
}
