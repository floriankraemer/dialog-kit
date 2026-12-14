using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.GodotTests;

/// <summary>Scripted session: Start returns steps[0], each Advance/Choose returns the next step.</summary>
public sealed class FakeSession : IDialogSession
{
    private readonly Queue<DialogStep> _steps;
    private readonly DialogServices _services;
    public Exception? ThrowOnNext;

    public FakeSession(DialogServices services, string id, string locale, IEnumerable<DialogStep> steps)
    {
        _services = services;
        SessionId = id;
        Locale = locale;
        _steps = new Queue<DialogStep>(steps);
    }

    public string Locale { get; }
    public string SessionId { get; }
    public string PlayerId => "p1";
    public DialogContext Context => new()
    {
        SessionId = SessionId, PlayerId = PlayerId, Locale = Locale, Services = _services,
        Graph = new DialogGraph { Id = "g", EntryNodeId = "n1" },
    };
    public DialogStep? Current { get; private set; }
    public bool IsFinished => Current is EndStep;
    public IReadOnlyList<TranscriptEntry> Transcript => Array.Empty<TranscriptEntry>();
    public string? LastChosen;

    private Task<DialogStep> Next()
    {
        if (ThrowOnNext is { } ex) { ThrowOnNext = null; return Task.FromException<DialogStep>(ex); }
        Current = _steps.Dequeue();
        return Task.FromResult(Current);
    }

    public Task<DialogStep> StartAsync(string? nodeId = null, CancellationToken ct = default) => Next();
    public Task<DialogStep> AdvanceAsync(CancellationToken ct = default) => Next();
    public Task<DialogStep> ChooseAsync(string optionId, CancellationToken ct = default) { LastChosen = optionId; return Next(); }
    public Func<DialogStep>? RefreshResult;
    public int Refreshes;
    public DialogStep Refresh()
    {
        Refreshes++;
        if (Current is null) throw new InvalidOperationException("Not started.");
        if (RefreshResult is { } r) Current = r();
        return Current;
    }
    public DialogSnapshot Snapshot() => new(SessionId, PlayerId, "g", null, null, Locale, Array.Empty<TranscriptEntry>());
}

public sealed class FakeEngine : IDialogEngine
{
    public DialogServices Services { get; }
    public FakeSession? Last;
    public Func<string, IEnumerable<DialogStep>> Script = _ => Array.Empty<DialogStep>();
    public string? LastLocale, LastGraph, LastCharacter;
    public DialogSnapshot? Restored;
    public int Counter;

    public FakeEngine(DialogServices services) => Services = services;

    private FakeSession Make(string locale)
    {
        LastLocale = locale;
        Last = new FakeSession(Services, "s" + (++Counter), locale, Script("s" + Counter));
        return Last;
    }

    public IDialogSession CreateSession(string playerId, string graphId, string locale, string? characterId = null)
    { LastGraph = graphId; return Make(locale); }
    public IDialogSession CreateSessionForCharacter(string playerId, string characterId, string locale)
    { LastCharacter = characterId; return Make(locale); }
    public IDialogSession Restore(DialogSnapshot snapshot) { Restored = snapshot; return Make(snapshot.Locale); }
}

/// <summary>Localizer returning "key:locale" for known keys, otherwise the fallback.</summary>
public sealed class FakeLocalizer : ILocalizer
{
    public HashSet<string> Known { get; } = new();
    public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null) =>
        Known.Contains(text.Key) ? text.Key + ":" + locale : text.Fallback;
    public bool HasKey(string key, string locale) => Known.Contains(key);
}

public static class TestServices
{
    public static DialogServices Make(ILocalizer localizer, DialogKit.Serialization.DialogDatabase db, IDialogEventBus bus) => new()
    {
        Content = db,
        Registry = DialogKit.Core.DialogExtensionRegistry.CreateWithBuiltins(),
        Standing = new DialogKit.Core.StandingService(new DialogKit.Core.InMemoryStandingStore(), new DialogKit.Core.WeightedStandingPolicy(),
            new[] { new StandingTier("neutral", double.NegativeInfinity, new LocalizedText("t", "Neutral")) }, _ => null),
        Quests = new DialogKit.Core.InMemoryQuestService(),
        Variables = new DialogKit.Core.InMemoryVariableStore(),
        Visits = new DialogKit.Core.InMemoryVisitHistory(),
        Localizer = localizer,
        Events = bus,
        Random = new DialogKit.Core.SystemRandomSource(),
    };
}

/// <summary>Resolver backed by a table "locale/key" -> path; an explicit override wins ({locale} replaced).</summary>
public sealed class FakeVoiceResolver : IVoiceResolver
{
    public Dictionary<string, string> Table { get; } = new();
    public string? Resolve(VoiceRequest request)
    {
        if (request.Override is { Length: > 0 } o) return o.Replace("{locale}", request.Locale);
        return Table.TryGetValue(request.Locale + "/" + request.TextKey, out var p) ? p : null;
    }
}
