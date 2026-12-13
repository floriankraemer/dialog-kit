using System.Linq;
using System.Threading.Tasks;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Authoring;

public class PreviewSimulatorTests
{
    /// <summary>
    /// start(branch: quest q1 active -> active_line ; standing_tier ... default -> plain_line) ; each leads to a choice with an event + end.
    /// </summary>
    private static (DialogDatabase db, DialogGraph graph) Content()
    {
        var db = new DialogDatabase();
        db.AddOrReplace(new CharacterDef { Id = "npc", Name = new LocalizedText("", "Npc"), FactionId = "town" });
        db.AddOrReplace(new FactionDef { Id = "town" });
        var graph = new DialogGraph
        {
            Id = "talk",
            CharacterId = "npc",
            EntryNodeId = "route",
            LocalVariables = ParamBag.Of(("seen", false)),
            Nodes = new DialogNode[]
            {
                new BranchNode
                {
                    Id = "route",
                    Routes = new[]
                    {
                        new BranchRoute(new LeafCondition("quest_state", ParamBag.Of(("quest", "q1"), ("state", "active"))), "active_line"),
                        new BranchRoute(new LeafCondition("flag", ParamBag.Of(("name", "vip"), ("scope", "player"))), "vip_line"),
                    },
                    DefaultTarget = "plain_line",
                },
                new LineNode { Id = "active_line", Text = new LocalizedText("", "How goes the quest?"), Next = "ask" },
                new LineNode { Id = "vip_line", Text = new LocalizedText("", "Welcome, friend."), Next = "ask" },
                new LineNode { Id = "plain_line", Text = new LocalizedText("", "Hello."), Next = "ask" },
                new ChoiceNode
                {
                    Id = "ask",
                    Options = new[]
                    {
                        new DialogOption
                        {
                            Id = "friendly_only",
                            Text = new LocalizedText("", "Old friends, right?"),
                            Condition = new LeafCondition("standing_tier", ParamBag.Of(("character", "npc"), ("tier", "friendly"))),
                            Target = "bye",
                        },
                        new DialogOption
                        {
                            Id = "leave",
                            Text = new LocalizedText("", "Bye."),
                            Events = new[] { new EventDef("quest.checked") },
                            Target = "bye",
                        },
                    },
                },
                new EndNode { Id = "bye", Outcome = "done" },
            },
        };
        db.AddOrReplace(graph);
        return (db, graph);
    }

    private static PreviewSimulator Sim() => new(Content().db);

    [Fact]
    public async Task PlaysThroughDefaultPathAndRecordsTranscriptAndEvents()
    {
        var sim = Sim();
        var step = await sim.StartAsync("talk");
        Assert.Equal("Hello.", Assert.IsType<LineStep>(step).Text);
        Assert.Same(step, sim.Current);

        var choice = Assert.IsType<ChoiceStep>(await sim.AdvanceAsync());
        Assert.Equal(new[] { "leave" }, choice.Options.Where(o => o.Enabled).Select(o => o.Id));

        var end = Assert.IsType<EndStep>(await sim.ChooseAsync("leave"));
        Assert.Equal("done", end.Outcome);
        Assert.Contains("quest.checked", sim.Events!.Names);
        Assert.Contains(DialogEventNames.Started, sim.Events.Names);
        Assert.Contains(sim.Transcript, t => t.Text == "Hello.");
    }

    [Fact]
    public async Task SeededQuestStateRoutesTheBranch()
    {
        var sim = Sim();
        sim.SetQuestState("q1", QuestState.Active);
        var line = Assert.IsType<LineStep>(await sim.StartAsync("talk"));
        Assert.Equal("How goes the quest?", line.Text);
    }

    [Fact]
    public async Task SeededVariableRoutesTheBranch()
    {
        var sim = Sim();
        sim.SetVariable(VariableScope.Player, "vip", true);
        var line = Assert.IsType<LineStep>(await sim.StartAsync("talk"));
        Assert.Equal("Welcome, friend.", line.Text);
    }

    [Fact]
    public async Task SeededStandingEnablesOption()
    {
        var sim = Sim();
        sim.SetStanding("npc", 20);
        await sim.StartAsync("talk");
        var choice = Assert.IsType<ChoiceStep>(await sim.AdvanceAsync());
        Assert.Contains(choice.Options, o => o.Id == "friendly_only" && o.Enabled);
    }

    [Fact]
    public async Task SeededFactionStandingCountsTowardEffectiveStanding()
    {
        var sim = Sim();
        sim.SetFactionStanding("town", 100);
        sim.SetStanding("npc", 20);
        await sim.StartAsync("talk");
        var choice = Assert.IsType<ChoiceStep>(await sim.AdvanceAsync());
        Assert.Contains(choice.Options, o => o.Id == "friendly_only");
    }

    [Fact]
    public async Task StartAtSpecificNode()
    {
        var sim = Sim();
        var step = await sim.StartAsync("talk", "ask");
        Assert.IsType<ChoiceStep>(step);
    }

    [Fact]
    public async Task ResetKeepsContextButDropsSession()
    {
        var sim = Sim();
        sim.SetQuestState("q1", QuestState.Active);
        await sim.StartAsync("talk");
        await sim.AdvanceAsync();
        sim.Reset();
        Assert.Null(sim.Current);
        Assert.Empty(sim.Transcript);
        Assert.Empty(sim.Events!.Events);
        var line = Assert.IsType<LineStep>(await sim.StartAsync("talk"));
        Assert.Equal("How goes the quest?", line.Text);
    }

    [Fact]
    public async Task RestartingStartsFresh()
    {
        var sim = Sim();
        await sim.StartAsync("talk");
        await sim.AdvanceAsync();
        var again = await sim.StartAsync("talk");
        Assert.IsType<LineStep>(again);
        Assert.Single(sim.Events!.Events, e => e.Name == DialogEventNames.Started);
    }

    [Fact]
    public async Task ContextSummaryListsConfiguredValues()
    {
        var sim = Sim();
        sim.SetStanding("npc", 12);
        sim.SetFactionStanding("town", 3);
        sim.SetQuestState("q1", QuestState.Active);
        sim.SetObjective("q1", "find", true);
        sim.SetVariable(VariableScope.Global, "gold", 5);
        var s = sim.ContextSummary();
        Assert.Equal(12d, s["standing.npc"]);
        Assert.Equal(3d, s["faction.town"]);
        Assert.Equal("active", s["quest.q1"]);
        Assert.Equal(true, s["objective.q1.find"]);
        Assert.Equal(5d, s["var.global.gold"]);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task EffectsChangeLiveContextAndSummaryReflectsNothingStale()
    {
        var (db, graph) = Content();
        var withEffect = graph with
        {
            Id = "fx",
            Nodes = new DialogNode[]
            {
                new ActionNode { Id = "a", Effects = new[] { new EffectDef("quest_start", ParamBag.Of(("quest", "q2"))) }, Next = "e" },
                new EndNode { Id = "e" },
            },
            EntryNodeId = "a",
        };
        db.AddOrReplace(withEffect);
        var sim = new PreviewSimulator(db);
        sim.SetQuestState("q2", QuestState.NotStarted);
        Assert.IsType<EndStep>(await sim.StartAsync("fx"));
        Assert.Equal("active", sim.ContextSummary()["quest.q2"]);
    }

    [Fact]
    public async Task UnknownGraphThrowsDialogException()
    {
        await Assert.ThrowsAsync<DialogException>(() => Sim().StartAsync("nope"));
    }

    [Fact]
    public async Task AdvanceBeforeStartThrows()
    {
        await Assert.ThrowsAsync<DialogException>(() => Sim().AdvanceAsync());
        await Assert.ThrowsAsync<DialogException>(() => Sim().ChooseAsync("x"));
    }

    [Fact]
    public async Task AiLineUsesFallbackWithoutSynthesizer()
    {
        var (db, graph) = Content();
        db.AddOrReplace(graph with
        {
            Id = "ai",
            EntryNodeId = "a",
            Nodes = new DialogNode[] { new AiLineNode { Id = "a", Fallback = new LocalizedText("", "Fallback line") } },
        });
        var step = Assert.IsType<LineStep>(await new PreviewSimulator(db).StartAsync("ai"));
        Assert.Equal("Fallback line", step.Text);
    }
}
