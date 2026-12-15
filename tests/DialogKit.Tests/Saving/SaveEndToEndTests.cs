using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Saving;

public class SaveEndToEndTests
{
    private static DialogGraph G() => Graph("main", "c", "mira",
        new ChoiceNode { Id = "c", Prompt = T("Well?"), Options = new[]
        {
            new DialogOption { Id = "once", Text = T("Once"), Target = "l", OnceOnly = true,
                Effects = new[] { new EffectDef("quest_start", ParamBag.Of(("quest", "q"))), new EffectDef("set_var", ParamBag.Of(("scope", "global"), ("name", "seen"), ("value", true))) } },
            new DialogOption { Id = "rich", Text = T("Rich"), Target = "l",
                Condition = new LeafCondition("var", ParamBag.Of(("scope", "global"), ("name", "gold"), ("op", ">="), ("value", 5))) },
            new DialogOption { Id = "friend", Text = T("Friend"), Target = "l",
                Condition = new LeafCondition("standing", ParamBag.Of(("op", ">="), ("value", 5), ("mode", "personal"))) },
        } },
        Line("l", "Next", "c"));

    private static DialogServices Fresh() => DialogServicesFactory.CreateInMemory(Db(), synthesizer: null);

    private static DialogDatabase Db()
    {
        var db = new DialogDatabase();
        db.AddOrReplace(new CharacterDef { Id = "mira", Name = new LocalizedText("", "Mira"), DefaultDialogId = "main" });
        db.AddOrReplace(G());
        return db;
    }

    [Fact]
    public async Task SavedStateSurvivesJsonAndRestoresIntoFreshServices()
    {
        var services = Fresh();
        using var engine = new DialogEngine(services);
        services.Variables.Set(new VariableKey(VariableScope.Global, "", "gold"), 7);
        services.Standing.ChangePersonal("p1", "mira", 6);
        var session = engine.CreateSession("p1", "main", "en");
        var step = Assert.IsType<ChoiceStep>(await session.StartAsync());
        Assert.Equal(new[] { "once", "rich", "friend" }, step.Options.Where(o => o.Enabled).Select(o => o.Id));
        Assert.IsType<LineStep>(await session.ChooseAsync("once"));
        var live = Assert.IsType<ChoiceStep>(await session.AdvanceAsync());
        Assert.DoesNotContain(live.Options, o => o.Id == "once");

        var json = DialogSaveJson.Write(DialogSaveState.Capture(services, new[] { session }));

        var fresh = Fresh();
        using var engine2 = new DialogEngine(fresh);
        var result = DialogSaveState.Restore(fresh, DialogSaveJson.Read(json));
        Assert.Empty(result.SkippedParts);

        Assert.Equal(QuestState.Active, fresh.Quests.GetState("p1", "q"));
        Assert.Equal(true, fresh.Variables.Get(new VariableKey(VariableScope.Global, "", "seen")));
        Assert.Equal(6.0, fresh.Standing.GetPersonal("p1", "mira"));
        Assert.True(fresh.Visits.WasOptionChosen("p1", "main", "once"));

        var snapshot = Assert.Single(result.Sessions);
        var resumed = engine2.Restore(snapshot);
        var step2 = Assert.IsType<ChoiceStep>(resumed.Current);
        Assert.Equal(live.NodeId, step2.NodeId);
        Assert.DoesNotContain(step2.Options, o => o.Id == "once");
        Assert.True(step2.Options.Single(o => o.Id == "rich").Enabled);
        Assert.True(step2.Options.Single(o => o.Id == "friend").Enabled);
        Assert.Equal(session.Transcript, resumed.Transcript);
    }

    [Fact]
    public async Task NotStartedSessionsAreSkippedAndReported()
    {
        var services = Fresh();
        using var engine = new DialogEngine(services);
        var session = engine.CreateSession("p1", "main", "en");
        var data = DialogSaveState.Capture(services, new[] { session });
        Assert.Empty(data.Sessions);
        Assert.Contains(data.SkippedParts, s => s.Contains(session.SessionId));
        await Task.CompletedTask;
    }
}
