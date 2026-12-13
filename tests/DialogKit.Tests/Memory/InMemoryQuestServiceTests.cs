using DialogKit.Core;
using Xunit;

namespace DialogKit.Tests.Memory;

public class InMemoryQuestServiceTests
{
    private const string P = "p1";
    private const string Q = "q1";

    [Fact]
    public void UnknownQuestIsNotStarted()
    {
        Assert.Equal(QuestState.NotStarted, new InMemoryQuestService().GetState(P, Q));
    }

    [Fact]
    public void StartActivatesNotStartedQuest()
    {
        var quests = new InMemoryQuestService();
        quests.Start(P, Q);
        Assert.Equal(QuestState.Active, quests.GetState(P, Q));
    }

    [Fact]
    public void AdvanceWithObjectiveCompletesItAndActivatesQuest()
    {
        var quests = new InMemoryQuestService();
        quests.Advance(P, Q, "find-key");
        Assert.True(quests.IsObjectiveComplete(P, Q, "find-key"));
        Assert.False(quests.IsObjectiveComplete(P, Q, "open-door"));
        Assert.Equal(QuestState.Active, quests.GetState(P, Q));
    }

    [Fact]
    public void AdvanceWithNullOnlyActivatesNotStartedQuest()
    {
        var quests = new InMemoryQuestService();
        quests.Advance(P, Q, null);
        Assert.Equal(QuestState.Active, quests.GetState(P, Q));

        quests.Complete(P, Q);
        quests.Advance(P, Q, null);
        Assert.Equal(QuestState.Completed, quests.GetState(P, Q));
    }

    [Fact]
    public void AdvanceDoesNotReopenFailedQuest()
    {
        var quests = new InMemoryQuestService();
        quests.Fail(P, Q);
        quests.Advance(P, Q, "step");
        Assert.Equal(QuestState.Failed, quests.GetState(P, Q));
        Assert.True(quests.IsObjectiveComplete(P, Q, "step"));
    }

    [Fact]
    public void CompleteAndFailSetState()
    {
        var quests = new InMemoryQuestService();
        quests.Complete(P, Q);
        Assert.Equal(QuestState.Completed, quests.GetState(P, Q));
        quests.Fail(P, Q);
        Assert.Equal(QuestState.Failed, quests.GetState(P, Q));
    }

    [Fact]
    public void StartDoesNotReopenCompletedQuest()
    {
        var quests = new InMemoryQuestService();
        quests.Complete(P, Q);
        quests.Start(P, Q);
        Assert.Equal(QuestState.Completed, quests.GetState(P, Q));
    }

    [Fact]
    public void StateIsPerPlayer()
    {
        var quests = new InMemoryQuestService();
        quests.Complete("p1", Q);
        Assert.Equal(QuestState.NotStarted, quests.GetState("p2", Q));
    }

    [Fact]
    public void SetAndSetObjectiveForSetup()
    {
        var quests = new InMemoryQuestService();
        quests.Set(P, Q, QuestState.Failed);
        quests.SetObjective(P, Q, "a", true);
        quests.SetObjective(P, Q, "b", true);
        quests.SetObjective(P, Q, "b", false);

        Assert.Equal(QuestState.Failed, quests.GetState(P, Q));
        Assert.True(quests.IsObjectiveComplete(P, Q, "a"));
        Assert.False(quests.IsObjectiveComplete(P, Q, "b"));
    }
}
