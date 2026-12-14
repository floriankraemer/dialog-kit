using System;
using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class RefreshTests
{
    private static ConditionExpr Flag(string n) => new LeafCondition("flag", ParamBag.Of(("name", n), ("scope", "global")));

    private static DialogGraph G() => Graph("main", "c", "mira",
        new ChoiceNode
        {
            Id = "c", Options = new[]
            {
                new DialogOption { Id = "always", Text = T("Always"), Target = "e" },
                new DialogOption { Id = "hid", Text = T("Hidden"), Condition = Flag("f1"), Target = "e" },
                new DialogOption { Id = "dis", Text = T("Disabled"), Condition = Flag("f2"), Visibility = OptionVisibility.ShowDisabled, DisabledReason = T("no"), Target = "e" },
                new DialogOption { Id = "gone", Text = T("Gone"), Condition = new NotCondition(Flag("f3")), Target = "e" },
            },
        },
        new EndNode { Id = "e", Outcome = "done" });

    private static void Set(RuntimeFixture f, string name, bool v) => f.Services.Variables.Set(new VariableKey(VariableScope.Global, "", name), v);

    [Fact]
    public async Task BeforeStart_Throws()
    {
        using var f = new RuntimeFixture(graphs: G());
        Assert.Throws<InvalidOperationException>(() => f.Session().Refresh());
    }

    [Fact]
    public async Task Options_appear_disappear_and_enable()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        var first = Assert.IsType<ChoiceStep>(await s.StartAsync());
        Assert.Equal(new[] { "always", "dis", "gone" }, first.Options.Select(o => o.Id));
        Assert.False(first.Options[1].Enabled);

        Set(f, "f1", true); Set(f, "f2", true); Set(f, "f3", true);
        var after = Assert.IsType<ChoiceStep>(s.Refresh());
        Assert.Same(after, s.Current);
        Assert.Equal(new[] { "always", "hid", "dis" }, after.Options.Select(o => o.Id));
        Assert.True(after.Options[2].Enabled);
    }

    [Fact]
    public async Task Choose_respects_refreshed_state()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        Set(f, "f2", true);
        s.Refresh();
        Assert.IsType<EndStep>(await s.ChooseAsync("dis"));

        var s2 = f.Session();
        await s2.StartAsync();
        Set(f, "f2", false);
        s2.Refresh();
        await Assert.ThrowsAsync<InvalidOperationException>(() => s2.ChooseAsync("dis"));
        Set(f, "f3", true);
        s2.Refresh();
        await Assert.ThrowsAsync<ArgumentException>(() => s2.ChooseAsync("gone"));
    }

    [Fact]
    public async Task Refresh_has_no_side_effects()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        var events = f.Log.Events.Count;
        var visits = f.Visits.GetVisitCount("p1", "main", "c");
        var transcript = s.Transcript.Count;
        Set(f, "f1", true);
        s.Refresh();
        Assert.Equal(events, f.Log.Events.Count);
        Assert.Equal(visits, f.Visits.GetVisitCount("p1", "main", "c"));
        Assert.Equal(transcript, s.Transcript.Count);
    }

    [Fact]
    public async Task AiText_is_kept_and_no_ai_call()
    {
        var syn = new FakeSynthesizer { Behavior = (_, _) => Task.FromResult("gen") };
        using var f = new RuntimeFixture(syn, graphs: Graph("main", "ai", "mira", new AiLineNode { Id = "ai", Fallback = T("fb"), Next = null }));
        var s = f.Session();
        await s.StartAsync();
        var step = Assert.IsType<LineStep>(s.Refresh());
        Assert.Equal("gen", step.Text);
        Assert.True(step.IsAiGenerated);
        Assert.Equal(1, syn.Calls);
    }

    [Fact]
    public async Task LineAndEnd()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "l", "mira", Line("l", "Hi", null)));
        var s = f.Session();
        await s.StartAsync();
        Assert.Equal("Hi", Assert.IsType<LineStep>(s.Refresh()).Text);
        var end = await s.AdvanceAsync();
        Assert.Same(end, s.Refresh());
    }
}
