using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class RoleplayControllerTests
{
    private sealed class FakeRoleplayer : ICharacterRoleplayer
    {
        public RoleplayReply Reply { get; set; } = new("Sure.", null);
        public RoleplayRequest? Seen { get; private set; }
        public int TranscriptCountSeen { get; private set; }
        public Task<RoleplayReply> ReplyAsync(RoleplayRequest request, CancellationToken ct = default)
        {
            Seen = request;
            TranscriptCountSeen = request.Context.Transcript.Count;
            return Task.FromResult(Reply);
        }
    }

    private static DialogGraph G() => Graph("main", "c", "mira",
        new ChoiceNode { Id = "c", Prompt = T("Well?"), Options = new[]
        {
            new DialogOption { Id = "buy", Text = T("Buy"), Target = "e", Events = new[] { new EventDef("shop.open") } },
            new DialogOption { Id = "off", Text = T("Off"), Condition = new LeafCondition("flag", ParamBag.Of(("name", "no"))), Visibility = OptionVisibility.ShowDisabled },
        } },
        new EndNode { Id = "e", Outcome = "bought" });

    [Fact]
    public async Task NoMatch_StaysOnChoiceAndRecordsFreeText()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        var rp = new FakeRoleplayer();
        var turn = await new RoleplayController(s, rp).SayAsync("tell me a story");
        Assert.Equal("Sure.", turn.Reply);
        Assert.Null(turn.ChosenOptionId);
        Assert.IsType<ChoiceStep>(turn.Step);
        Assert.Equal(1, rp.TranscriptCountSeen); // only the prompt, player text not added yet
        Assert.Equal("tell me a story", rp.Seen!.PlayerText);
        Assert.Equal(new[] { "buy", "off" }, rp.Seen.AvailableOptions.Select(o => o.Id));
        Assert.Equal(new[] { (Speakers.Player, "tell me a story"), ("mira", "Sure.") }, s.Transcript.Skip(1).Select(e => (e.SpeakerId, e.Text)));
        Assert.DoesNotContain("option.chosen", f.Log.Names);
    }

    [Fact]
    public async Task Match_ChoosesOptionThroughSession()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        var turn = await new RoleplayController(s, new FakeRoleplayer { Reply = new("Take it.", "buy") }).SayAsync("I'll buy");
        Assert.Equal("buy", turn.ChosenOptionId);
        Assert.Equal("bought", Assert.IsType<EndStep>(turn.Step).Outcome);
        Assert.Contains("shop.open", f.Log.Names);
        Assert.Contains("option.chosen", f.Log.Names);
        Assert.True(s.IsFinished);
    }

    [Fact]
    public async Task DisabledMatch_IsIgnored()
    {
        using var f = new RuntimeFixture(graphs: G());
        var s = f.Session();
        await s.StartAsync();
        var turn = await new RoleplayController(s, new FakeRoleplayer { Reply = new("No.", "off") }).SayAsync("x");
        Assert.Null(turn.ChosenOptionId);
        Assert.IsType<ChoiceStep>(turn.Step);
    }

    [Fact]
    public async Task OnlyValidOnChoiceStep()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "l", null, Line("l", "x", null)));
        var s = f.Session();
        var rc = new RoleplayController(s, new FakeRoleplayer());
        await Assert.ThrowsAsync<InvalidOperationException>(() => rc.SayAsync("hi")); // not started
        await s.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => rc.SayAsync("hi")); // line step
    }
}

public class RoleplayChooseFailureTests
{
    private sealed class MatchRoleplayer : ICharacterRoleplayer
    {
        public Task<RoleplayReply> ReplyAsync(RoleplayRequest request, CancellationToken ct = default) =>
            Task.FromResult(new RoleplayReply("Take it.", "buy"));
    }

    [Fact]
    public async Task FailedChoose_DoesNotLeaveTranscriptEntries_SoRetryDoesNotDuplicate()
    {
        var g = Graph("main", "c", "mira",
            new ChoiceNode { Id = "c", Prompt = T("Well?"), Options = new[] { new DialogOption { Id = "buy", Text = T("Buy"), Target = "e" } } },
            new EndNode { Id = "e" });
        using var f = new RuntimeFixture(graphs: g);
        var s = f.Session();
        await s.StartAsync();
        var before = s.Transcript.Count;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new RoleplayController(s, new MatchRoleplayer()).SayAsync("buy", cts.Token));
        Assert.DoesNotContain(s.Transcript, e => e.Text == "Take it." || e.Text == "buy");
    }
}
