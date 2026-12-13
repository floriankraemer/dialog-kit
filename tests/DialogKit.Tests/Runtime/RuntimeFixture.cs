using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;
using DialogKit.Serialization;

namespace DialogKit.Tests.Runtime;

/// <summary>Real in-memory services plus an event log, shared by the runtime tests.</summary>
internal sealed class RuntimeFixture : IDisposable
{
    public const string Player = "p1";

    public DialogDatabase Db { get; } = new();
    public DialogServices Services { get; private set; }
    public DialogEngine Engine { get; private set; }
    public EventLog Log { get; }
    public InMemoryQuestService Quests => (InMemoryQuestService)Services.Quests;
    public InMemoryVisitHistory Visits => (InMemoryVisitHistory)Services.Visits;

    public RuntimeFixture(ILineSynthesizer? synthesizer = null, DialogExtensionRegistry? registry = null, TimeSpan? aiTimeout = null, params DialogGraph[] graphs)
    {
        Db.AddOrReplace(new CharacterDef { Id = "mira", Name = new LocalizedText("", "Mira"), DefaultDialogId = "main", FactionId = "guild" });
        Db.AddOrReplace(new CharacterDef { Id = "borin" });
        Db.AddOrReplace(new FactionDef { Id = "guild", Relations = new Dictionary<string, double> { ["crown"] = 0.5 } });
        foreach (var g in graphs) Db.AddOrReplace(g);
        var baseServices = DialogServicesFactory.CreateInMemory(Db, synthesizer: synthesizer, registry: registry);
        Services = aiTimeout is { } t ? baseServices with { AiTimeout = t } : baseServices;
        Engine = new DialogEngine(Services);
        Log = new EventLog(Services.Events);
    }

    /// <summary>Swaps the services (same stores and bus) and rebuilds the engine.</summary>
    public RuntimeFixture WithServices(DialogServices services)
    {
        Engine.Dispose();
        Services = services;
        Engine = new DialogEngine(services);
        return this;
    }

    public IDialogSession Session(string graphId = "main", string locale = "en") => Engine.CreateSession(Player, graphId, locale);

    public void Dispose() { Log.Dispose(); Engine.Dispose(); }

    public static LocalizedText T(string text, string key = "") => new(key, text);
    public static LineNode Line(string id, string text, string? next, string? speaker = null) =>
        new() { Id = id, Text = T(text), Next = next, Speaker = speaker };
    public static DialogGraph Graph(string id, string entry, string? character, params DialogNode[] nodes) =>
        new() { Id = id, EntryNodeId = entry, CharacterId = character, Nodes = nodes };
}

internal sealed class FakeSynthesizer : ILineSynthesizer
{
    public Func<AiLineNode, CancellationToken, Task<string>> Behavior { get; set; } = (_, _) => Task.FromResult("generated");
    public int Calls { get; private set; }
    public Task<string> SynthesizeAsync(AiLineNode node, DialogContext context, CancellationToken ct = default)
    {
        Calls++;
        return Behavior(node, ct);
    }
}
