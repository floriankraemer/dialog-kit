using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Runtime;

public class EndToEndTests
{
    private const string Mira = """{ "id": "mira", "name": "Mira", "faction": "guild", "default_dialog": "intro" }""";
    private const string Guild = """{ "id": "guild", "relations": { "crown": 0.5 } }""";
    private const string Intro = """
    {
      "format": 1, "id": "intro", "character": "mira", "entry": "hello",
      "nodes": [
        { "id": "hello", "type": "line", "text": "Welcome, traveller.", "next": "ask" },
        { "id": "ask", "type": "choice", "prompt": "Help me?",
          "options": [
            { "id": "yes", "text": "Gladly.", "to": "reward", "once": true,
              "effects": [ { "type": "quest_start", "params": { "quest": "wolves" } } ] },
            { "id": "no", "text": "No.", "to": null }
          ] },
        { "id": "reward", "type": "action",
          "effects": [ { "type": "change_standing", "params": { "target": "faction", "id": "guild", "delta": 10 } },
                       { "type": "change_standing", "params": { "delta": 4 } } ],
          "next": "bye" },
        { "id": "bye", "type": "end", "outcome": "accepted" }
      ]
    }
    """;

    [Fact]
    public async Task LoadedFromJson_PlaysAndUpdatesStores()
    {
        var json = new DialogJsonSerializer();
        var db = new DialogDatabase();
        db.AddOrReplace(json.ReadCharacter(Mira));
        db.AddOrReplace(json.ReadFaction(Guild));
        db.AddOrReplace(json.ReadGraph(Intro));
        var services = DialogServicesFactory.CreateInMemory(db);
        var engine = new DialogEngine(services);
        using var log = new EventLog(services.Events);

        var session = engine.CreateSessionForCharacter("hero", "mira", "en");
        Assert.Equal("Welcome, traveller.", ((LineStep)await session.StartAsync()).Text);
        var choice = Assert.IsType<ChoiceStep>(await session.AdvanceAsync());
        Assert.Equal(new[] { "yes", "no" }, choice.Options.Select(o => o.Id));
        var end = Assert.IsType<EndStep>(await session.ChooseAsync("yes"));

        Assert.Equal("accepted", end.Outcome);
        Assert.Equal(QuestState.Active, services.Quests.GetState("hero", "wolves"));
        Assert.Equal(4, services.Standing.GetPersonal("hero", "mira"));
        Assert.Equal(10, services.Standing.GetFaction("hero", "guild"));
        Assert.Equal(5, services.Standing.GetFaction("hero", "crown"));
        Assert.Equal(1, log.Names.Count(n => n == "dialog.ended"));

        var second = engine.CreateSessionForCharacter("hero", "mira", "en");
        await second.StartAsync();
        var again = Assert.IsType<ChoiceStep>(await second.AdvanceAsync());
        Assert.Equal(new[] { "no" }, again.Options.Select(o => o.Id)); // once-only option is gone
    }
}
