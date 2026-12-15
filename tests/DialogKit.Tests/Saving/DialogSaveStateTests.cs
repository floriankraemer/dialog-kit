using System.Linq;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Saving;

public class DialogSaveStateTests
{
    private static DialogServices Services() => DialogServicesFactory.CreateInMemory(new DialogDatabase());

    [Fact]
    public void StandingStoreExportsAndImportsAndReplaces()
    {
        var a = new InMemoryStandingStore();
        a.SetCharacter("p1", "mira", 12.5);
        a.SetFaction("p2", "guild", -3);
        var data = a.ExportState();

        var b = new InMemoryStandingStore();
        b.SetCharacter("p1", "stale", 99);
        b.ImportState(data);
        Assert.Equal(12.5, b.GetCharacter("p1", "mira"));
        Assert.Equal(-3, b.GetFaction("p2", "guild"));
        Assert.Equal(0, b.GetCharacter("p1", "stale"));
    }

    [Fact]
    public void QuestServiceExportsAndImports()
    {
        var a = new InMemoryQuestService();
        a.Start("p1", "q1");
        a.Advance("p1", "q1", "o1");
        a.Complete("p2", "q2");
        var b = new InMemoryQuestService();
        b.Fail("p1", "stale");
        b.ImportState(a.ExportState());
        Assert.Equal(QuestState.Active, b.GetState("p1", "q1"));
        Assert.True(b.IsObjectiveComplete("p1", "q1", "o1"));
        Assert.Equal(QuestState.Completed, b.GetState("p2", "q2"));
        Assert.Equal(QuestState.NotStarted, b.GetState("p1", "stale"));
    }

    [Fact]
    public void VariableStoreExportsAllScopes()
    {
        var a = new InMemoryVariableStore();
        a.Set(new VariableKey(VariableScope.Global, "", "g"), true);
        a.Set(new VariableKey(VariableScope.Player, "p1", "n"), 3);
        a.Set(new VariableKey(VariableScope.Character, "p1/mira", "s"), "x");
        a.Set(new VariableKey(VariableScope.Dialog, "sess", "d"), 1.5);
        var b = new InMemoryVariableStore();
        b.Set(new VariableKey(VariableScope.Global, "", "stale"), 1);
        b.ImportState(a.ExportState());
        Assert.Equal(4, b.Snapshot().Count);
        Assert.Equal(true, b.Get(new VariableKey(VariableScope.Global, "", "g")));
        Assert.Equal(3.0, b.Get(new VariableKey(VariableScope.Player, "p1", "n")));
        Assert.Equal("x", b.Get(new VariableKey(VariableScope.Character, "p1/mira", "s")));
        Assert.Equal(1.5, b.Get(new VariableKey(VariableScope.Dialog, "sess", "d")));
    }

    [Fact]
    public void VariableExportSkipsUnsupportedValuesWithoutThrowing()
    {
        var a = new InMemoryVariableStore();
        a.Set(new VariableKey(VariableScope.Global, "", "list"), new[] { 1, 2 });
        a.Set(new VariableKey(VariableScope.Global, "", "ok"), 1);
        var data = a.ExportState();
        Assert.Single(data.Entries);
        Assert.Equal("ok", data.Entries[0].Name);
    }

    [Fact]
    public void VariableImportRejectsUnsupportedValue()
    {
        var store = new InMemoryVariableStore();
        var data = new VariableSaveData(new[] { new VariableEntry(VariableScope.Global, "", "x", new object()) });
        var ex = Assert.Throws<System.ArgumentException>(() => store.ImportState(data));
        Assert.Contains("x", ex.Message);
    }

    [Fact]
    public void VisitHistoryExportsAndImports()
    {
        var a = new InMemoryVisitHistory();
        a.RecordVisit("p1", "g", "n");
        a.RecordVisit("p1", "g", "n");
        a.RecordOptionChosen("p1", "g", "o");
        var b = new InMemoryVisitHistory();
        b.RecordVisit("p1", "g", "stale");
        b.ImportState(a.ExportState());
        Assert.Equal(2, b.GetVisitCount("p1", "g", "n"));
        Assert.True(b.WasOptionChosen("p1", "g", "o"));
        Assert.Equal(0, b.GetVisitCount("p1", "g", "stale"));
    }

    [Fact]
    public void ExportIsSortedAndDeterministic()
    {
        var a = new InMemoryStandingStore();
        a.SetCharacter("p2", "b", 1);
        a.SetCharacter("p1", "z", 1);
        a.SetCharacter("p1", "a", 1);
        Assert.Equal(new[] { "p1/a", "p1/z", "p2/b" }, a.ExportState().Characters.Select(c => c.PlayerId + "/" + c.Id));
    }

    [Fact]
    public void StandingServiceExposesItsStore()
    {
        var store = new InMemoryStandingStore();
        var service = new StandingService(store, new WeightedStandingPolicy(), StandingTiers.Default, _ => null);
        Assert.Same(store, service.Store);
    }

    [Fact]
    public void CaptureOfInMemoryServicesHasAllPartsAndNoSkips()
    {
        var data = DialogSaveState.Capture(Services());
        Assert.Equal(1, data.Format);
        Assert.NotNull(data.Standing);
        Assert.NotNull(data.Quests);
        Assert.NotNull(data.Variables);
        Assert.NotNull(data.Visits);
        Assert.Empty(data.SkippedParts);
        Assert.Empty(data.Sessions);
    }

    [Fact]
    public void CaptureSkipsStoresThatAreNotExportable()
    {
        var services = Services() with { Quests = new OwnQuests() };
        var data = DialogSaveState.Capture(services);
        Assert.Null(data.Quests);
        Assert.Contains("quests", data.SkippedParts);
        Assert.NotNull(data.Standing);
    }

    [Fact]
    public void RestoreSkipsNonExportableTargetAndReportsIt()
    {
        var source = Services();
        source.Quests.Start("p1", "q");
        var data = DialogSaveState.Capture(source);
        var target = Services() with { Quests = new OwnQuests() };
        var result = DialogSaveState.Restore(target, data);
        Assert.Contains("quests", result.SkippedParts);
    }

    [Fact]
    public void RestoreLeavesStoresAloneForPartsMissingInTheData()
    {
        var target = Services();
        target.Quests.Start("p1", "keep");
        DialogSaveState.Restore(target, new DialogSaveData());
        Assert.Equal(QuestState.Active, target.Quests.GetState("p1", "keep"));
    }

    [Fact]
    public void RestoreRejectsNewerFormat()
    {
        var ex = Assert.Throws<System.NotSupportedException>(() => DialogSaveState.Restore(Services(), new DialogSaveData { Format = 2 }));
        Assert.Contains("2", ex.Message);
    }

    private sealed class OwnQuests : IQuestService
    {
        public QuestState GetState(string playerId, string questId) => QuestState.NotStarted;
        public bool IsObjectiveComplete(string playerId, string questId, string objectiveId) => false;
        public void Start(string playerId, string questId) { }
        public void Advance(string playerId, string questId, string? objectiveId) { }
        public void Complete(string playerId, string questId) { }
        public void Fail(string playerId, string questId) { }
    }
}
