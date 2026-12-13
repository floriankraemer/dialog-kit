using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class DialogSessionTests
{
    [Fact]
    public async Task LineThenEnd_UsesGraphCharacterAsSpeaker()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", "mira", Line("a", "Hello {x}", "e"), new EndNode { Id = "e", Outcome = "done" }));
        var s = f.Session();
        var step = Assert.IsType<LineStep>(await s.StartAsync());
        Assert.Equal("mira", step.SpeakerId);
        Assert.Equal("Hello {x}", step.Text);
        Assert.False(step.IsAiGenerated);
        var end = Assert.IsType<EndStep>(await s.AdvanceAsync());
        Assert.Equal("done", end.Outcome);
        Assert.True(s.IsFinished);
        Assert.Single(s.Transcript);
        Assert.Equal(new TranscriptEntry("mira", "Hello {x}", "a"), s.Transcript[0]);
    }

    [Fact]
    public async Task SpeakerFallsBackToNarratorAndNodeSpeakerWins()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", null, Line("a", "x", "b"), Line("b", "y", null, "borin")));
        var s = f.Session();
        Assert.Equal(Speakers.Narrator, Assert.IsType<LineStep>(await s.StartAsync()).SpeakerId);
        Assert.Equal("borin", Assert.IsType<LineStep>(await s.AdvanceAsync()).SpeakerId);
    }

    [Fact]
    public async Task EventOrder_FullConversation()
    {
        var choice = new ChoiceNode
        {
            Id = "c",
            Options = new[]
            {
                new DialogOption { Id = "o", Text = T("Yes"), Target = "act",
                    Effects = new[] { new EffectDef("set_var", ParamBag.Of(("name", "k"), ("value", 1))) },
                    Events = new[] { new EventDef("custom.opt") } },
            },
        };
        using var f = new RuntimeFixture(graphs: Graph("main", "l", "mira",
            Line("l", "Hi", "c"), choice,
            new ActionNode { Id = "act", Events = new[] { new EventDef("custom.act") }, Next = "e" },
            new EndNode { Id = "e", Outcome = "ok", Events = new[] { new EventDef("custom.end") } }));
        var s = f.Session();
        await s.StartAsync();
        await s.AdvanceAsync();
        await s.ChooseAsync("o");
        Assert.Equal(new[]
        {
            "dialog.started",
            "node.entered", "line.shown",
            "node.entered",
            "custom.opt", "option.chosen",
            "node.entered", "custom.act",
            "node.entered", "custom.end", "dialog.ended",
        }, f.Log.Names);
        var ended = f.Log.Events[^1];
        Assert.Equal("ok", ended.Payload.GetString("outcome"));
        Assert.Equal(s.SessionId, ended.Context.SessionId);
        Assert.Equal("e", ended.Context.NodeId);
        Assert.Equal("c", f.Log.Events.First(e => e.Name == "option.chosen").Context.NodeId);
        Assert.Equal("o", f.Log.Events.First(e => e.Name == "option.chosen").Payload.GetString("option"));
        Assert.Equal("line", f.Log.Events[1].Payload.GetString("kind"));
        Assert.Equal("Hi", f.Log.Events[2].Payload.GetString("text"));
    }

    [Fact]
    public async Task VisitsAreRecordedOnEnter()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", null, Line("a", "x", null)));
        await f.Session().StartAsync();
        Assert.Equal(1, f.Visits.GetVisitCount(Player, "main", "a"));
    }

    [Fact]
    public async Task LocalVariablesInitializedPerSession()
    {
        var g = Graph("main", "a", null, Line("a", "x", null)) with { LocalVariables = ParamBag.Of(("n", 3)) };
        using var f = new RuntimeFixture(graphs: g);
        var s = f.Session();
        await s.StartAsync();
        Assert.Equal(3.0, f.Services.Variables.Get(new VariableKey(VariableScope.Dialog, s.SessionId, "n")));
    }

    [Fact]
    public async Task LocalizerTranslatesText()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", null, new LineNode { Id = "a", Text = new LocalizedText("k", "fallback") }));
        var step = Assert.IsType<LineStep>(await f.Session().StartAsync());
        Assert.Equal("fallback", step.Text);
    }

    private static ChoiceNode Choices(params DialogOption[] opts) => new() { Id = "c", Prompt = T("Well?"), Options = opts };

    [Fact]
    public async Task Choice_HideShowDisabledAndPrompt()
    {
        var falseCond = new LeafCondition("flag", ParamBag.Of(("name", "never")));
        var choice = Choices(
            new DialogOption { Id = "a", Text = T("A") },
            new DialogOption { Id = "hidden", Text = T("H"), Condition = falseCond },
            new DialogOption { Id = "dis", Text = T("D"), Condition = falseCond, Visibility = OptionVisibility.ShowDisabled, DisabledReason = T("Not yet") });
        using var f = new RuntimeFixture(graphs: Graph("main", "c", "mira", choice));
        var s = f.Session();
        var step = Assert.IsType<ChoiceStep>(await s.StartAsync());
        Assert.Equal("Well?", step.Prompt);
        Assert.Equal(new[] { "a", "dis" }, step.Options.Select(o => o.Id));
        Assert.True(step.Options[0].Enabled);
        Assert.False(step.Options[1].Enabled);
        Assert.Equal("Not yet", step.Options[1].DisabledReason);
        Assert.Equal(new TranscriptEntry("mira", "Well?", "c"), s.Transcript[0]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.ChooseAsync("dis"));
        await Assert.ThrowsAsync<ArgumentException>(() => s.ChooseAsync("hidden"));
        Assert.Same(step, s.Current);
    }

    [Fact]
    public async Task OnceOnlyOptionDisappearsAfterChosen()
    {
        var choice = Choices(
            new DialogOption { Id = "once", Text = T("Once"), OnceOnly = true, Target = "c" },
            new DialogOption { Id = "bye", Text = T("Bye") });
        using var f = new RuntimeFixture(graphs: Graph("main", "c", "mira", choice));
        var s = f.Session();
        await s.StartAsync();
        var step = Assert.IsType<ChoiceStep>(await s.ChooseAsync("once"));
        Assert.Equal(new[] { "bye" }, step.Options.Select(o => o.Id));
        Assert.Contains(s.Transcript, e => e.SpeakerId == Speakers.Player && e.OptionId == "once" && e.Text == "Once" && e.NodeId == "c");
        // other session of the same player: still gone
        var step2 = Assert.IsType<ChoiceStep>(await f.Session().StartAsync());
        Assert.Equal(new[] { "bye" }, step2.Options.Select(o => o.Id));
    }

    [Fact]
    public async Task NoPresentableOptions_EndsDialogWithNullOutcome()
    {
        var choice = Choices(new DialogOption { Id = "x", Text = T("X"), OnceOnly = true });
        using var f = new RuntimeFixture(graphs: Graph("main", "c", null, choice));
        f.Visits.RecordOptionChosen(Player, "main", "x");
        var end = Assert.IsType<EndStep>(await f.Session().StartAsync());
        Assert.Null(end.Outcome);
        Assert.Equal("dialog.ended", f.Log.Names[^1]);
    }

    [Fact]
    public async Task OptionWithNullTargetEndsDialog()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "c", null, Choices(new DialogOption { Id = "x", Text = T("X") })));
        var s = f.Session();
        await s.StartAsync();
        Assert.IsType<EndStep>(await s.ChooseAsync("x"));
        Assert.Equal("dialog.ended", f.Log.Names[^1]);
    }

    [Fact]
    public async Task Branch_FirstMatchingRouteElseDefault()
    {
        BranchNode Branch() => new()
        {
            Id = "b",
            Routes = new[]
            {
                new BranchRoute(new LeafCondition("flag", ParamBag.Of(("name", "no"))), "l1"),
                new BranchRoute(new LeafCondition("flag", ParamBag.Of(("name", "yes"), ("scope", "global"))), "l2"),
            },
            DefaultTarget = "l3",
        };
        using var f = new RuntimeFixture(graphs: Graph("main", "b", null, Branch(), Line("l1", "one", null), Line("l2", "two", null), Line("l3", "three", null)));
        Assert.Equal("three", Assert.IsType<LineStep>(await f.Session().StartAsync()).Text);
        f.Services.Variables.Set(new VariableKey(VariableScope.Global, "", "yes"), true);
        Assert.Equal("two", Assert.IsType<LineStep>(await f.Session().StartAsync()).Text);
    }

    [Fact]
    public async Task Jump_SwitchesGraphAndCharacter()
    {
        using var f = new RuntimeFixture(graphs: new[]
        {
            Graph("main", "j", "mira", new JumpNode { Id = "j", GraphId = "other", NodeId = "second" }),
            Graph("other", "first", "borin", Line("first", "1", null), Line("second", "2", null)),
        });
        var s = f.Session();
        var step = Assert.IsType<LineStep>(await s.StartAsync());
        Assert.Equal("2", step.Text);
        Assert.Equal("borin", step.SpeakerId);
        Assert.Equal("other", s.Context.Graph.Id);
        Assert.Equal("borin", s.Context.Character?.Id);
        Assert.Equal("other", s.Snapshot().GraphId);
    }

    [Fact]
    public async Task Jump_NullNodeGoesToEntryAndSameGraphWorks()
    {
        using var f = new RuntimeFixture(graphs: new[]
        {
            Graph("main", "j", null, new JumpNode { Id = "j", GraphId = "other" }),
            Graph("other", "first", null, Line("first", "1", null)),
        });
        Assert.Equal("1", Assert.IsType<LineStep>(await f.Session().StartAsync()).Text);
    }

    [Fact]
    public async Task Jump_SameGraphKeepsDialogVariables()
    {
        var g = Graph("main", "set", null,
            new ActionNode { Id = "set", Effects = new[] { new EffectDef("set_var", ParamBag.Of(("name", "n"), ("value", 5))) }, Next = "j" },
            new JumpNode { Id = "j", NodeId = "l" }, Line("l", "x", null)) with { LocalVariables = ParamBag.Of(("n", 1)) };
        using var f = new RuntimeFixture(graphs: g);
        var s = f.Session();
        await s.StartAsync();
        Assert.Equal(5.0, f.Services.Variables.Get(new VariableKey(VariableScope.Dialog, s.SessionId, "n")));
    }

    [Fact]
    public async Task Action_AppliesEffectsToStores()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", "mira",
            new ActionNode { Id = "a", Effects = new[] { new EffectDef("quest_start", ParamBag.Of(("quest", "q1"))) }, Next = "l" },
            Line("l", "x", null)));
        await f.Session().StartAsync();
        Assert.Equal(QuestState.Active, f.Quests.GetState(Player, "q1"));
    }

    [Fact]
    public async Task Custom_UsesHandlerAndUnknownThrows()
    {
        var registry = DialogExtensionRegistry.CreateWithBuiltins();
        registry.AddNode(new RouteNodeHandler());
        using var f = new RuntimeFixture(registry: registry, graphs: new[]
        {
            Graph("main", "c", null, new CustomNode { Id = "c", Type = "route_to", Params = ParamBag.Of(("to", "l")) }, Line("l", "routed", null)),
            Graph("bad", "c", null, new CustomNode { Id = "c", Type = "nope" }),
        });
        Assert.Equal("routed", Assert.IsType<LineStep>(await f.Session().StartAsync()).Text);
        var ex = await Assert.ThrowsAsync<UnknownHandlerException>(() => f.Session("bad").StartAsync());
        Assert.Equal("nope", ex.HandlerType);
    }

    private sealed class RouteNodeHandler : INodeHandler
    {
        public string Type => "route_to";
        public string Description => "";
        public ParamSchema Schema => ParamSchema.Empty;
        public string? Execute(CustomNode node, DialogContext context) => node.Params.GetString("to");
    }

    [Fact]
    public async Task LoopGuard_ThrowsOnEndlessAutomaticNodes()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", null, new ActionNode { Id = "a", Next = "b" }, new ActionNode { Id = "b", Next = "a" }));
        await Assert.ThrowsAsync<DialogException>(() => f.Session().StartAsync());
    }

    [Fact]
    public async Task LongButFiniteChainIsAllowed()
    {
        var nodes = Enumerable.Range(0, 200).Select(i => (DialogNode)new ActionNode { Id = $"n{i}", Next = i == 199 ? "l" : $"n{i + 1}" })
            .Append(Line("l", "done", null)).ToArray();
        using var f = new RuntimeFixture(graphs: Graph("main", "n0", null, nodes));
        Assert.IsType<LineStep>(await f.Session().StartAsync());
    }

    [Fact]
    public async Task InvalidUsage_Throws()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "l", null, Line("l", "x", null), Line("m", "y", null)));
        var s = f.Session();
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.AdvanceAsync());
        await s.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.ChooseAsync("o"));
        await s.AdvanceAsync();
        Assert.True(s.IsFinished);
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.AdvanceAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.ChooseAsync("o"));
    }

    [Fact]
    public async Task StartAtGivenNode_AndUnknownNodeThrows()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "l", null, Line("l", "x", null), Line("m", "y", null)));
        Assert.Equal("y", Assert.IsType<LineStep>(await f.Session().StartAsync("m")).Text);
        await Assert.ThrowsAsync<DialogException>(() => f.Session().StartAsync("zzz"));
    }

    [Fact]
    public async Task AdvanceOnChoice_Throws()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "c", null, Choices(new DialogOption { Id = "x", Text = T("X") })));
        var s = f.Session();
        await s.StartAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.AdvanceAsync());
    }

    [Fact]
    public async Task ContextTracksCurrentNode()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "a", "mira", Line("a", "x", "b"), Line("b", "y", null)));
        var s = f.Session();
        await s.StartAsync();
        Assert.Equal("a", s.Context.NodeId);
        Assert.Single(s.Context.Transcript);
        await s.AdvanceAsync();
        Assert.Equal("b", s.Context.NodeId);
        Assert.Equal(2, s.Context.Transcript.Count);
        Assert.Equal(f.Services, s.Context.Services);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        using var f = new RuntimeFixture(graphs: Graph("main", "l", null, Line("l", "x", null)));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Session().StartAsync(ct: cts.Token));
    }
}
