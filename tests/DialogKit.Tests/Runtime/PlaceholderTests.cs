using System.Collections.Generic;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.Localization;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class PlaceholderTests
{
    private sealed class GoldProvider : ITextArgumentsProvider
    {
        public void Contribute(DialogContext context, IDictionary<string, object?> args)
        {
            args["gold"] = 12.5;
            args["character"] = "Override";
        }
    }

    private static DialogGraph FullGraph()
    {
        var falseCond = new LeafCondition("flag", ParamBag.Of(("name", "never")));
        var choice = new ChoiceNode
        {
            Id = "c",
            Prompt = T("{player}, choose {mood}"),
            Options = new[]
            {
                new DialogOption { Id = "a", Text = T("Ask {character}"), Target = "ai" },
                new DialogOption { Id = "d", Text = T("Hidden {mood}"), Condition = falseCond, Visibility = OptionVisibility.ShowDisabled, DisabledReason = T("{character} refuses, {unknown}") },
            },
        };
        var ai = new AiLineNode { Id = "ai", Fallback = T("Fallback {mood} from {character}"), Next = "e" };
        return Graph("main", "l", "mira", Line("l", "Hi {player}, I am {character}, feeling {mood}.", "c"), choice, ai, new EndNode { Id = "e" })
            with { LocalVariables = ParamBag.Of(("mood", "happy")) };
    }

    private static RuntimeFixture Fixture() => new(graphs: FullGraph());

    [Fact]
    public async Task PassThrough_FillsLinePromptOptionAndDisabledReason()
    {
        using var f = Fixture();
        var s = f.Session();
        Assert.Equal("Hi p1, I am Mira, feeling happy.", Assert.IsType<LineStep>(await s.StartAsync()).Text);
        var choice = Assert.IsType<ChoiceStep>(await s.AdvanceAsync());
        Assert.Equal("p1, choose happy", choice.Prompt);
        Assert.Equal("Ask Mira", choice.Options[0].Text);
        Assert.Equal("Hidden happy", choice.Options[1].Text);
        Assert.Equal("Mira refuses, {unknown}", choice.Options[1].DisabledReason);
    }

    [Fact]
    public async Task AiFallback_IsFormatted()
    {
        using var f = Fixture();
        var s = f.Session();
        await s.StartAsync();
        await s.AdvanceAsync();
        var step = Assert.IsType<LineStep>(await s.ChooseAsync("a"));
        Assert.Equal("Fallback happy from Mira", step.Text);
    }

    [Fact]
    public async Task InMemoryLocalizer_TranslatedTextGetsArguments()
    {
        var table = new LocalizationTable(new[] { "de" }, new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["de"] = new Dictionary<string, string> { ["k.line"] = "Hallo {player}, ich bin {character}." },
        });
        var graph = Graph("main", "l", "mira", new LineNode { Id = "l", Text = new LocalizedText("k.line", "Hi"), Next = null });
        var f = new RuntimeFixture(graphs: graph);
        using var f2 = f.WithServices(f.Services with { Localizer = new InMemoryLocalizer(table) });
        var step = Assert.IsType<LineStep>(await f2.Session(locale: "de").StartAsync());
        Assert.Equal("Hallo p1, ich bin Mira.", step.Text);
    }

    [Fact]
    public async Task GameProvider_AddsAndOverrides_NumbersInvariant()
    {
        var graph = Graph("main", "l", "mira", Line("l", "{character} has {gold} gold", null));
        var f = new RuntimeFixture(graphs: graph);
        using var f2 = f.WithServices(f.Services with { TextArguments = new[] { new GoldProvider() } });
        Assert.Equal("Override has 12.5 gold", Assert.IsType<LineStep>(await f2.Session().StartAsync()).Text);
    }

    [Fact]
    public async Task NoCharacter_GivesEmptyName()
    {
        var graph = Graph("main", "l", null, Line("l", "[{character}]", null));
        using var f = new RuntimeFixture(graphs: graph);
        Assert.Equal("[]", Assert.IsType<LineStep>(await f.Session().StartAsync()).Text);
    }

    [Fact]
    public async Task Restore_RendersWithCurrentVariableValues()
    {
        using var f = Fixture();
        var s = f.Session();
        await s.StartAsync();
        var snap = s.Snapshot();
        f.Services.Variables.Set(new VariableKey(VariableScope.Dialog, snap.SessionId, "mood"), "angry");
        var restored = f.Engine.Restore(snap);
        Assert.Equal("Hi p1, I am Mira, feeling angry.", Assert.IsType<LineStep>(restored.Current).Text);
    }
}
