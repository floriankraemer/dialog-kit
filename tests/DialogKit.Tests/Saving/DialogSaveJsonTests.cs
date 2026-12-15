using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Saving;

public class DialogSaveJsonTests
{
    private static DialogSaveData Roundtrip(DialogSaveData d) => DialogSaveJson.Read(DialogSaveJson.Write(d));

    [Fact]
    public void EmptyDataWritesFormatOne()
    {
        var json = DialogSaveJson.Write(new DialogSaveData());
        Assert.Contains("\"format\": 1", json);
        Assert.Equal(1, Roundtrip(new DialogSaveData()).Format);
    }

    [Fact]
    public void VariableValueTypesSurviveRoundTrip()
    {
        var entries = new[]
        {
            new VariableEntry(VariableScope.Global, "", "b", true),
            new VariableEntry(VariableScope.Player, "p1", "l", 3L),
            new VariableEntry(VariableScope.Player, "p2", "d", 3.0),
            new VariableEntry(VariableScope.Character, "p1/mira", "s", "he said \"hi\""),
            new VariableEntry(VariableScope.Dialog, "sess-1", "n", null),
            new VariableEntry(VariableScope.Global, "", "big", 9007199254740993L),
            new VariableEntry(VariableScope.Global, "", "frac", 0.1),
        };
        var read = Roundtrip(new DialogSaveData { Variables = new VariableSaveData(entries) }).Variables!.Entries;
        Assert.Equal(entries.Length, read.Count);
        for (var i = 0; i < entries.Length; i++)
        {
            Assert.Equal(entries[i].Scope, read[i].Scope);
            Assert.Equal(entries[i].Owner, read[i].Owner);
            Assert.Equal(entries[i].Name, read[i].Name);
            Assert.Equal(entries[i].Value, read[i].Value);
            Assert.Equal(entries[i].Value?.GetType(), read[i].Value?.GetType());
        }
    }

    [Fact]
    public void WriteRejectsUnsupportedVariableValue()
    {
        var d = new DialogSaveData { Variables = new VariableSaveData(new[] { new VariableEntry(VariableScope.Global, "", "x", new object()) }) };
        Assert.Throws<System.ArgumentException>(() => DialogSaveJson.Write(d));
    }

    [Fact]
    public void ReadRejectsArrayVariableValue()
    {
        var json = "{\"format\":1,\"variables\":[{\"scope\":\"Global\",\"owner\":\"\",\"name\":\"x\",\"value\":[1]}]}";
        var ex = Assert.Throws<DialogFormatException>(() => DialogSaveJson.Read(json));
        Assert.Contains("variables[0]", ex.Path);
    }

    [Fact]
    public void StandingQuestsAndVisitsRoundTripForSeveralPlayers()
    {
        var data = new DialogSaveData
        {
            Standing = new StandingSaveData(
                new[] { new StandingValue("p1", "mira", 12.5), new StandingValue("p2", "mira", -4) },
                new[] { new StandingValue("p1", "guild", 0.25) }),
            Quests = new QuestSaveData(
                new[] { new QuestStateEntry("p1", "q1", QuestState.Active), new QuestStateEntry("p2", "q1", QuestState.Failed) },
                new[] { new QuestObjectiveEntry("p1", "q1", "o1") }),
            Visits = new VisitSaveData(
                new[] { new NodeVisitEntry("p1", "g", "n", 3), new NodeVisitEntry("p2", "g", "n", 1) },
                new[] { new ChosenOptionEntry("p1", "g", "o") }),
        };
        var r = Roundtrip(data);
        Assert.Equal(data.Standing.Characters, r.Standing!.Characters);
        Assert.Equal(data.Standing.Factions, r.Standing.Factions);
        Assert.Equal(data.Quests.States, r.Quests!.States);
        Assert.Equal(data.Quests.Objectives, r.Quests.Objectives);
        Assert.Equal(data.Visits.Nodes, r.Visits!.Nodes);
        Assert.Equal(data.Visits.Options, r.Visits.Options);
    }

    [Fact]
    public void MissingPartsStayNull()
    {
        var r = Roundtrip(new DialogSaveData { SkippedParts = new[] { "quests" } });
        Assert.Null(r.Standing);
        Assert.Null(r.Quests);
        Assert.Null(r.Variables);
        Assert.Null(r.Visits);
        Assert.Equal(new[] { "quests" }, r.SkippedParts);
    }

    [Fact]
    public void SnapshotsWithAiTextAndOutcomeRoundTrip()
    {
        var running = new DialogSnapshot("s1", "p1", "g", "mira", "n2", "en",
            new[] { new TranscriptEntry("mira", "Hello", "n1"), new TranscriptEntry(Speakers.Player, "Hi", "n1", "opt") },
            CurrentGeneratedText: "AI said ä \"quoted\"\nnew line");
        var ended = new DialogSnapshot("s2", "p2", "g", null, null, "de", new List<TranscriptEntry>(), null, "fin");
        var r = Roundtrip(new DialogSaveData { Sessions = new[] { running, ended } }).Sessions;
        Assert.Equal(2, r.Count);
        Assert.Equal(running with { Transcript = null! }, r[0] with { Transcript = null! });
        Assert.Equal(running.Transcript, r[0].Transcript);
        Assert.Equal("fin", r[1].Outcome);
        Assert.Null(r[1].NodeId);
        Assert.Null(r[1].CharacterId);
        Assert.Empty(r[1].Transcript);
    }

    [Fact]
    public void OutputIsStable()
    {
        var d = new DialogSaveData { Variables = new VariableSaveData(new[] { new VariableEntry(VariableScope.Global, "", "a", 1L) }) };
        Assert.Equal(DialogSaveJson.Write(d), DialogSaveJson.Write(Roundtrip(d)));
    }

    [Fact]
    public void NewerFormatIsRejectedClearly()
    {
        var ex = Assert.Throws<DialogFormatException>(() => DialogSaveJson.Read("{\"format\":2}"));
        Assert.Equal("$.format", ex.Path);
        Assert.Contains("newer", ex.Message);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"format\":\"1\"}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("{\"format\":0}")]
    public void MalformedDocumentsThrowFormatException(string json)
    {
        Assert.Throws<DialogFormatException>(() => DialogSaveJson.Read(json));
    }

    [Fact]
    public void UnknownQuestStateIsRejected()
    {
        var json = "{\"format\":1,\"quests\":{\"states\":[{\"player\":\"p\",\"quest\":\"q\",\"state\":\"Bogus\"}],\"objectives\":[]}}";
        Assert.Throws<DialogFormatException>(() => DialogSaveJson.Read(json));
    }
}
