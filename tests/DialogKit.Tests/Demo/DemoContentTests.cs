using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.Localization;
using DialogKit.Serialization;
using DialogKit.Tests.Guards;
using Xunit;

namespace DialogKit.Tests.Demo;

/// <summary>The demo content must load cleanly, validate, be fully translated and be playable end to end.</summary>
public class DemoContentTests
{
    private const string Player = "hero";

    private static string DemoDir() => Path.Combine(LayerGuardTests.RepoRoot(), "demo");

    private static LoadResult Load() =>
        DialogContentLoader.Load(new FileSystemContentSource(Path.Combine(DemoDir(), "content")), new DialogJsonSerializer());

    [Fact]
    public void ContentLoadsWithoutIssues()
    {
        var result = Load();
        Assert.Empty(result.Issues);
        Assert.Equal(3, result.Database.Characters.Count());
        Assert.Equal(2, result.Database.Factions.Count());
        Assert.NotEmpty(result.Database.Graphs);
        Assert.Null(result.Database.GetCharacter("old_fenn")!.FactionId);
        Assert.True(result.Database.GetFaction("lantern_guild")!.Relations["river_watch"] < 0);
    }

    [Fact]
    public void ContentValidatesWithoutErrors()
    {
        var db = Load().Database;
        var issues = new DialogValidator().ValidateAll(db, DialogExtensionRegistry.CreateWithBuiltins());
        Assert.DoesNotContain(issues, i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public void EveryKeyIsTranslatedIntoEnglishAndGerman()
    {
        var db = Load().Database;
        var entries = LocalizationEntryCollector.Collect(db.Graphs, db.Characters, db.Factions);
        Assert.Empty(entries.Conflicts);
        var table = CsvLocalizationReader.Read(File.ReadAllText(Path.Combine(DemoDir(), "i18n", "dialog.csv")));
        Assert.Equal(new[] { "en", "de" }, table.Locales);
        foreach (var e in entries.Entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(table.Find("en", e.Key)), "missing en: " + e.Key);
            Assert.False(string.IsNullOrWhiteSpace(table.Find("de", e.Key)), "missing de: " + e.Key);
            Assert.Equal(e.SourceText, table.Find("en", e.Key));
        }
        Assert.Equal(entries.Entries.Count, table.Keys.Count);
    }

    [Fact]
    public void KeysFollowTheNamingScheme()
    {
        var db = Load().Database;
        var entries = LocalizationEntryCollector.Collect(db.Graphs, db.Characters, db.Factions);
        foreach (var e in entries.Entries)
            Assert.Matches(@"^(dlg\.[a-z_]+\.[a-z_0-9]+(\.[a-z_0-9]+){0,2}|chr\.[a-z_]+\.name|fac\.[a-z_]+\.name)$", e.Key);
    }

    // ---- scripted playthrough

    private sealed class Play
    {
        public readonly DialogServices Services;
        public readonly DialogEngine Engine;
        public readonly EventLog Log;
        public Play()
        {
            var db = Load().Database;
            Services = DialogServicesFactory.CreateInMemory(db);
            Engine = new DialogEngine(Services);
            Log = new EventLog(Services.Events);
        }

        public QuestState Quest => Services.Quests.GetState(Player, "lost_ledger");

        public async Task<DialogStep> Start(string character) =>
            await (Session = Engine.CreateSessionForCharacter(Player, character, "en")).StartAsync();

        public IDialogSession Session = null!;

        public async Task<DialogStep> Pick(DialogStep step, string optionId)
        {
            var choice = Assert.IsType<ChoiceStep>(step);
            Assert.Contains(choice.Options, o => o.Id == optionId && o.Enabled);
            return await Session.ChooseAsync(optionId);
        }

        public async Task<DialogStep> Next(DialogStep step)
        {
            Assert.IsType<LineStep>(step);
            return await Session.AdvanceAsync();
        }
    }

    [Fact]
    public async Task LostLedgerChainSpansBothCharacters()
    {
        var p = new Play();
        Assert.Equal(QuestState.NotStarted, p.Quest);

        // Mara: greeting, quest offered, quest start.
        var step = await p.Start("mara_trader");
        Assert.Equal("greet", Assert.IsType<LineStep>(step).NodeId);
        step = await p.Next(step);
        var menu = Assert.IsType<ChoiceStep>(step);
        Assert.DoesNotContain(menu.Options, o => o.Id == "return_ledger");
        var discount = menu.Options.Single(o => o.Id == "discount");
        Assert.False(discount.Enabled);
        Assert.False(string.IsNullOrEmpty(discount.DisabledReason));
        step = await p.Pick(step, "ask_ledger");
        Assert.Equal(QuestState.Active, p.Quest);
        step = await p.Next(step);
        menu = Assert.IsType<ChoiceStep>(step);
        Assert.DoesNotContain(menu.Options, o => o.Id == "ask_ledger"); // once
        Assert.Contains(menu.Options, o => o.Id == "ledger_hint");
        step = await p.Pick(step, "leave");
        step = await p.Next(step);
        Assert.Equal("goodbye", Assert.IsType<EndStep>(step).Outcome);

        // Fenn: refuses a stranger, accepts after a favour, gives the ledger.
        step = await p.Start("old_fenn");
        step = await p.Next(step);
        step = await p.Pick(step, "ask_ledger");
        Assert.Equal("refuse", Assert.IsType<LineStep>(step).NodeId);
        Assert.False(Services(p).IsObjectiveComplete(Player, "lost_ledger", "ledger_found"));
        step = await p.Next(step);
        step = await p.Pick(step, "chop_wood");
        Assert.Equal(10, p.Services.Standing.GetPersonal(Player, "old_fenn"));
        step = await p.Next(step);
        Assert.DoesNotContain(Assert.IsType<ChoiceStep>(step).Options, o => o.Id == "chop_wood");
        step = await p.Pick(step, "ask_ledger");
        Assert.Equal("ledger_given", Assert.IsType<LineStep>(step).NodeId);
        Assert.True(Services(p).IsObjectiveComplete(Player, "lost_ledger", "ledger_found"));
        Assert.Equal(QuestState.Active, p.Quest);
        step = await p.Next(step);
        step = await p.Pick(step, "leave");
        step = await p.Next(step);
        Assert.IsType<EndStep>(step);

        // Mara again: returns the ledger.
        step = await p.Start("mara_trader");
        Assert.Equal("welcome_back", Assert.IsType<LineStep>(step).NodeId); // visited route
        step = await p.Next(step);
        step = await p.Pick(step, "return_ledger");
        Assert.Equal(QuestState.Completed, p.Quest);
        var st = p.Services.Standing;
        Assert.Equal(20, st.GetFaction(Player, "lantern_guild"));
        Assert.Equal(-6, st.GetFaction(Player, "river_watch"), 6);           // spillover 20 * -0.3
        Assert.Equal(10, st.GetPersonal(Player, "mara_trader"));
        var mara = p.Services.Content.GetCharacter("mara_trader")!;
        Assert.Equal(20, st.GetEffective(Player, mara), 6);                  // 10 + 0.5 * 20
        Assert.Equal(0, st.GetPersonal(Player, "captain_ilse"));
        Assert.Equal(-3, st.GetEffective(Player, p.Services.Content.GetCharacter("captain_ilse")!), 6);

        var reward = p.Log.Events.Single(e => e.Name == "quest.reward");
        Assert.Equal(50, reward.Payload.GetInt("gold"));
        Assert.Contains("guild.ledger_returned", p.Log.Names);
        Assert.Contains("quest.started", p.Log.Names);
        Assert.Contains("quest.objective", p.Log.Names);
        step = await p.Next(step);
        menu = Assert.IsType<ChoiceStep>(step);
        Assert.True(menu.Options.Single(o => o.Id == "discount").Enabled);   // friendly now
        Assert.DoesNotContain(menu.Options, o => o.Id == "return_ledger");
        step = await p.Pick(step, "discount");
        var shop = p.Log.Events.Last(e => e.Name == "shop.open");
        Assert.Equal(0.2, shop.Payload.GetDouble("discount"), 6);

        // Captain Ilse now treats the player coldly because of the rival faction.
        step = await p.Start("captain_ilse");
        Assert.Equal("cold_line", Assert.IsType<LineStep>(step).NodeId);
        step = await p.Next(step);
        var ilse = Assert.IsType<ChoiceStep>(step);
        Assert.False(ilse.Options.Single(o => o.Id == "ask_pass").Enabled);
        Assert.Contains(ilse.Options, o => o.Id == "amends");
        step = await p.Pick(step, "amends");
        Assert.Equal(4, st.GetFaction(Player, "river_watch"), 6);
        Assert.Equal(17, st.GetFaction(Player, "lantern_guild"), 6);        // spillover back: 10 * -0.3
    }

    private static IQuestService Services(Play p) => p.Services.Quests;

    [Fact]
    public async Task SharedRumorsGraphIsReachableByJumpFromTwoCharacters()
    {
        foreach (var who in new[] { "mara_trader", "old_fenn" })
        {
            var p = new Play();
            var step = await p.Start(who);
            step = await p.Next(step);
            step = await p.Pick(step, "rumors");
            Assert.Equal("intro", Assert.IsType<LineStep>(step).NodeId);
            while (step is LineStep) step = await p.Session.AdvanceAsync();
            Assert.Equal("rumors_heard", Assert.IsType<EndStep>(step).Outcome);
        }
    }

    [Fact]
    public async Task IlseGrantsPassAfterFavourAndEmitsEvent()
    {
        var p = new Play();
        var step = await p.Start("captain_ilse");
        step = await p.Next(step);
        Assert.False(Assert.IsType<ChoiceStep>(step).Options.Single(o => o.Id == "ask_pass").Enabled);
        step = await p.Pick(step, "patrol");
        step = await p.Next(step);
        step = await p.Pick(step, "ask_pass");
        step = await p.Next(step);
        Assert.Equal("pass_granted", Assert.IsType<EndStep>(step).Outcome);
        Assert.Contains("watch.pass_granted", p.Log.Names);
        Assert.True(p.Services.Variables.Get(new VariableKey(VariableScope.Player, Player, "met_ilse")) is true);
    }
}
