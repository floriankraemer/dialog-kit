using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DialogKit.Core;
using Xunit;
using static DialogKit.Tests.Runtime.RuntimeFixture;

namespace DialogKit.Tests.Runtime;

public class DialogEngineTests
{
    private static RuntimeFixture Make() => new(graphs: new[]
    {
        Graph("main", "a", "mira", Line("a", "Hi", null)),
        Graph("free", "a", null, Line("a", "Free", null)),
    });

    [Fact]
    public async Task CreateSession_UsesGraphCharacterOrOverride()
    {
        using var f = Make();
        Assert.Equal("mira", f.Engine.CreateSession("p", "main", "en").Context.Character?.Id);
        Assert.Equal("borin", f.Engine.CreateSession("p", "main", "en", "borin").Context.Character?.Id);
        var s = f.Engine.CreateSession("p", "free", "de");
        Assert.Null(s.Context.Character);
        Assert.Equal("de", s.Context.Locale);
        Assert.Equal("p", s.PlayerId);
        Assert.Null(s.Current);
        Assert.NotEqual(s.SessionId, f.Engine.CreateSession("p", "free", "de").SessionId);
        Assert.Equal("Free", ((LineStep)await s.StartAsync()).Text);
    }

    [Fact]
    public void UnknownIds_Throw()
    {
        using var f = Make();
        Assert.Throws<DialogException>(() => f.Engine.CreateSession("p", "nope", "en"));
        Assert.Throws<DialogException>(() => f.Engine.CreateSession("p", "main", "en", "ghost"));
        Assert.Throws<DialogException>(() => f.Engine.CreateSessionForCharacter("p", "ghost", "en"));
        Assert.Throws<DialogException>(() => f.Engine.CreateSessionForCharacter("p", "borin", "en")); // no default dialog
    }

    [Fact]
    public void CreateSessionForCharacter_UsesDefaultDialog()
    {
        using var f = Make();
        var s = f.Engine.CreateSessionForCharacter("p", "mira", "en");
        Assert.Equal("main", s.Context.Graph.Id);
        Assert.Equal("mira", s.Context.Character?.Id);
    }

    [Fact]
    public void DefaultDialogUnknown_Throws()
    {
        using var f = Make();
        f.Db.AddOrReplace(new CharacterDef { Id = "lost", DefaultDialogId = "missing" });
        Assert.Throws<DialogException>(() => f.Engine.CreateSessionForCharacter("p", "lost", "en"));
    }

    [Fact]
    public async Task RegistryListenersAreSubscribedAndRemovedOnDispose()
    {
        var registry = DialogExtensionRegistry.CreateWithBuiltins();
        var seen = new List<string>();
        registry.AddEventListener("dialog.started", e => seen.Add(e.Name));
        var db = new DialogKit.Serialization.DialogDatabase();
        db.AddOrReplace(Graph("main", "a", null, Line("a", "x", null)));
        var services = DialogServicesFactory.CreateInMemory(db, registry: registry);
        var engine = new DialogEngine(services);
        await engine.CreateSession("p", "main", "en").StartAsync();
        Assert.Equal(new[] { "dialog.started" }, seen);
        engine.Dispose();
        await new DialogEngine(services with { Registry = DialogExtensionRegistry.CreateWithBuiltins() }).CreateSession("p", "main", "en").StartAsync();
        Assert.Single(seen);
    }

    [Fact]
    public void Factory_WiresDefaults()
    {
        using var f = Make();
        var s = f.Services;
        Assert.NotNull(s.Registry.GetEffect("set_var"));
        Assert.Null(s.Synthesizer);
        Assert.Equal("Hi {a}", s.Localizer.Translate(new LocalizedText("k", "Hi {a}"), "en"));
        Assert.Equal("Hi Bo", s.Localizer.Translate(new LocalizedText("k", "Hi {a}"), "en", new Dictionary<string, object?> { ["a"] = "Bo" }));
        s.Standing.ChangeFaction("p", "guild", 10);
        Assert.Equal(5, s.Standing.GetFaction("p", "crown")); // faction lookup from content drives spillover
    }
}
