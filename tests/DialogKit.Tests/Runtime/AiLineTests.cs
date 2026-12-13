using System;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class AiLineTests
{
    private static DialogGraph AiGraph() => Graph("main", "ai", "mira",
        new AiLineNode { Id = "ai", Instruction = "greet", Fallback = T("fallback text"), Next = "l" },
        Line("l", "after", null));

    [Fact]
    public async Task NoSynthesizer_UsesFallback()
    {
        using var f = new RuntimeFixture(graphs: AiGraph());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback text", step.Text);
        Assert.False(step.IsAiGenerated);
    }

    [Fact]
    public async Task Success_UsesGeneratedTextAndAdvances()
    {
        var syn = new FakeSynthesizer();
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        var s = f.Session();
        var step = Assert.IsType<LineStep>(await s.StartAsync());
        Assert.Equal("generated", step.Text);
        Assert.True(step.IsAiGenerated);
        Assert.Equal("mira", step.SpeakerId);
        Assert.Contains("line.shown", f.Log.Names);
        Assert.Equal("generated", s.Transcript[0].Text);
        Assert.Equal("after", Assert.IsType<LineStep>(await s.AdvanceAsync()).Text);
    }

    [Fact]
    public async Task Exception_FallsBack()
    {
        var syn = new FakeSynthesizer { Behavior = (_, _) => throw new InvalidOperationException("boom") };
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback text", step.Text);
        Assert.False(step.IsAiGenerated);
    }

    [Fact]
    public async Task EmptyText_FallsBack()
    {
        var syn = new FakeSynthesizer { Behavior = (_, _) => Task.FromResult("  ") };
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        Assert.False(Assert.IsType<LineStep>(await f.Session().StartAsync()).IsAiGenerated);
    }

    [Fact]
    public async Task Timeout_FallsBack_EvenIfSynthesizerIgnoresToken()
    {
        var syn = new FakeSynthesizer { Behavior = async (_, _) => { await Task.Delay(TimeSpan.FromSeconds(30)); return "late"; } };
        using var f = new RuntimeFixture(syn, aiTimeout: TimeSpan.FromMilliseconds(50), graphs: AiGraph());
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback text", step.Text);
        Assert.False(step.IsAiGenerated);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        var syn = new FakeSynthesizer { Behavior = async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return "x"; } };
        using var f = new RuntimeFixture(syn, graphs: AiGraph());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Session().StartAsync(ct: cts.Token));
    }
}
