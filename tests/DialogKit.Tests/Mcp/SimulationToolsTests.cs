using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class SimulationToolsTests
{
    /// <summary>Adds graph "vip": hi(line) -> ask(choice: secret needs friendly standing, shown disabled; bye) -> end(outcome).</summary>
    private static InMemoryWorkspace WorkspaceWithVip()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "vip", McpKit.Serializer.Write(new DialogGraph
        {
            Id = "vip",
            CharacterId = "npc",
            EntryNodeId = "hi",
            Nodes = new DialogNode[]
            {
                new LineNode { Id = "hi", Text = new LocalizedText("", "Greetings."), Next = "ask" },
                new ChoiceNode
                {
                    Id = "ask",
                    Prompt = new LocalizedText("", "Well?"),
                    Options = new[]
                    {
                        new DialogOption
                        {
                            Id = "secret", Text = new LocalizedText("", "Tell me a secret."), Target = "told",
                            Condition = new LeafCondition("standing_tier", ParamBag.Of(("tier", "friendly"))),
                            Visibility = OptionVisibility.ShowDisabled, DisabledReason = new LocalizedText("", "Not friendly enough."),
                        },
                        new DialogOption { Id = "bye", Text = new LocalizedText("", "Goodbye."), Target = "fin" },
                    },
                },
                new LineNode { Id = "told", Text = new LocalizedText("", "The well is cursed."), Next = "fin" },
                new EndNode { Id = "fin", Outcome = "done", Events = new[] { new EventDef("talk.done") } },
            },
        }));
        return ws;
    }

    [Fact]
    public void StartAdvanceChooseWalksTheDialog()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        var start = McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}");
        var step = (JsonObject)start["step"]!;
        Assert.Equal("line", (string)step["kind"]!);
        Assert.Equal("hi", (string)step["node"]!);
        Assert.Equal("npc", (string)step["speaker"]!);
        Assert.Equal("Greetings.", (string)step["text"]!);

        var choice = (JsonObject)McpKit.Ok(host, "dialog_sim_advance")["step"]!;
        Assert.Equal("choice", (string)choice["kind"]!);
        Assert.Equal("Well?", (string)choice["prompt"]!);
        var options = ((JsonArray)choice["options"]!).Cast<JsonObject>().ToList();
        Assert.Equal(2, options.Count);
        var secret = options.Single(o => (string)o["id"]! == "secret");
        Assert.False((bool)secret["enabled"]!);
        Assert.Equal("Not friendly enough.", (string)secret["reason"]!);

        var end = McpKit.Ok(host, "dialog_sim_choose", "{\"option\":\"bye\"}");
        Assert.Equal("end", (string)end["step"]!["kind"]!);
        Assert.Equal("done", (string)end["step"]!["outcome"]!);
        Assert.True((bool)end["finished"]!);
    }

    [Fact]
    public void ContextChangesWhichOptionsAreEnabled()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        McpKit.Ok(host, "dialog_sim_set_context", "{\"standing\":{\"npc\":25}}");
        McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}");
        var choice = (JsonObject)McpKit.Ok(host, "dialog_sim_advance")["step"]!;
        var secret = ((JsonArray)choice["options"]!).Cast<JsonObject>().Single(o => (string)o["id"]! == "secret");
        Assert.True((bool)secret["enabled"]!);
        Assert.Equal("line", (string)McpKit.Ok(host, "dialog_sim_choose", "{\"option\":\"secret\"}")["step"]!["kind"]!);
    }

    [Fact]
    public void SetContextAcceptsAllSectionsAndSummarizes()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        var data = McpKit.Ok(host, "dialog_sim_set_context",
            "{\"standing\":{\"npc\":5},\"factions\":{\"town\":-3},\"quests\":{\"q1\":\"active\"},\"objectives\":{\"q1\":{\"o1\":true}}," +
            "\"variables\":[{\"scope\":\"global\",\"name\":\"flag\",\"value\":true}],\"locale\":\"de\"}");
        var ctx = (JsonObject)data["context"]!;
        Assert.Equal(5, (double)ctx["standing.npc"]!);
        Assert.Equal(-3, (double)ctx["faction.town"]!);
        Assert.Equal("active", (string)ctx["quest.q1"]!);
        Assert.True((bool)ctx["objective.q1.o1"]!);
        Assert.True((bool)ctx["var.global.flag"]!);
        Assert.Equal("de", (string)data["locale"]!);
    }

    [Fact]
    public void SetContextRejectsBadValues()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        Assert.Contains("quest state", McpKit.Fail(host, "dialog_sim_set_context", "{\"quests\":{\"q1\":\"sleeping\"}}"));
        Assert.Contains("scope", McpKit.Fail(host, "dialog_sim_set_context", "{\"variables\":[{\"scope\":\"cosmic\",\"name\":\"x\",\"value\":1}]}"));
        Assert.Contains("standing", McpKit.Fail(host, "dialog_sim_set_context", "{\"standing\":{\"npc\":\"high\"}}"));
    }

    [Fact]
    public void StateReportsTranscriptEventsAndContext()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        McpKit.Ok(host, "dialog_sim_set_context", "{\"standing\":{\"npc\":1}}");
        var before = McpKit.Ok(host, "dialog_sim_state");
        Assert.False((bool)before["started"]!);
        Assert.Null(before["step"]);

        McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}");
        McpKit.Ok(host, "dialog_sim_advance");
        McpKit.Ok(host, "dialog_sim_choose", "{\"option\":\"bye\"}");
        var state = McpKit.Ok(host, "dialog_sim_state");
        Assert.True((bool)state["started"]!);
        Assert.True((bool)state["finished"]!);
        Assert.Equal("end", (string)state["step"]!["kind"]!);
        var transcript = ((JsonArray)state["transcript"]!).Cast<JsonObject>().ToList();
        Assert.Equal("Greetings.", (string)transcript[0]["text"]!);
        Assert.Contains(transcript, t => (string?)t["option"] == "bye");
        Assert.Contains(((JsonArray)state["events"]!).Cast<JsonObject>(), e => (string)e["name"]! == "talk.done");
        Assert.Equal(1, (double)state["context"]!["standing.npc"]!);
    }

    [Fact]
    public void StartAtNodeAndRestartResetsTheRun()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        var step = (JsonObject)McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\",\"node\":\"ask\"}")["step"]!;
        Assert.Equal("choice", (string)step["kind"]!);
        var again = (JsonObject)McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}")["step"]!;
        Assert.Equal("line", (string)again["kind"]!);
        Assert.Single((JsonArray)McpKit.Ok(host, "dialog_sim_state")["transcript"]!);
    }

    [Fact]
    public void StartSeesContentChangedSinceTheLastRun()
    {
        var ws = WorkspaceWithVip();
        var host = McpKit.Host(ws);
        McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}");
        McpKit.Ok(host, "dialog_update_node", "{\"graph\":\"vip\",\"node\":{\"id\":\"hi\",\"text\":\"Changed greeting.\"}}");
        Assert.Equal("Changed greeting.", (string)McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}")["step"]!["text"]!);
    }

    [Fact]
    public void ErrorsBeforeStartAndForBadInput()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        Assert.Contains("start", McpKit.Fail(host, "dialog_sim_advance"));
        Assert.Contains("start", McpKit.Fail(host, "dialog_sim_choose", "{\"option\":\"bye\"}"));
        Assert.Contains("ghost", McpKit.Fail(host, "dialog_sim_start", "{\"graph\":\"ghost\"}"));
        McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"vip\"}");
        McpKit.Ok(host, "dialog_sim_advance");
        Assert.NotEmpty(McpKit.Fail(host, "dialog_sim_choose", "{\"option\":\"secret\"}")); // disabled
        Assert.NotEmpty(McpKit.Fail(host, "dialog_sim_choose", "{\"option\":\"nope\"}"));
        Assert.NotEmpty(McpKit.Fail(host, "dialog_sim_advance")); // a choice cannot be advanced
    }

    [Fact]
    public void SimulationUsesTheAiProviderForAiLines()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "ai", McpKit.Serializer.Write(new DialogGraph
        {
            Id = "ai", CharacterId = "npc", EntryNodeId = "a",
            Nodes = new DialogNode[] { new AiLineNode { Id = "a", Instruction = "Greet", Fallback = new LocalizedText("", "Fallback."), Next = "e" }, new EndNode { Id = "e" } },
        }));
        var host = McpKit.Host(ws, ai: new DialogKit.Ai.MockAiProvider(_ => "Generated hello."));
        Assert.Equal("Generated hello.", (string)McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"ai\"}")["step"]!["text"]!);
        var plain = McpKit.Host(ws);
        Assert.Equal("Fallback.", (string)McpKit.Ok(plain, "dialog_sim_start", "{\"graph\":\"ai\"}")["step"]!["text"]!);
    }

    [Fact]
    public void BadArgumentLeavesThePreviousContextIntact()
    {
        var host = McpKit.Host(WorkspaceWithVip());
        McpKit.Ok(host, "dialog_sim_set_context", "{\"standing\":{\"npc\":25},\"locale\":\"de\"}");
        Assert.Contains("quest state", McpKit.Fail(host, "dialog_sim_set_context",
            "{\"reset\":true,\"standing\":{\"npc\":5},\"quests\":{\"q1\":\"sleeping\"},\"locale\":\"fr\"}"));
        var state = McpKit.Ok(host, "dialog_sim_state");
        Assert.Equal("de", (string)state["locale"]!);
        Assert.Equal(25, (double)state["context"]!["standing.npc"]!);
    }
}
