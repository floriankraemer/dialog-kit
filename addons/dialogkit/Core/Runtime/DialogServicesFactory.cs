namespace DialogKit.Core;

/// <summary>Builds <see cref="DialogServices"/> wired with the in-memory defaults (prototypes, tests, previews).</summary>
public static class DialogServicesFactory
{
    /// <param name="content">Authored content; also resolves factions for standing spillover.</param>
    /// <param name="localizer">Defaults to <see cref="PassThroughLocalizer"/> (authored fallback text).</param>
    /// <param name="synthesizer">Optional AI line synthesizer.</param>
    /// <param name="registry">Defaults to <see cref="DialogExtensionRegistry.CreateWithBuiltins"/>.</param>
    public static DialogServices CreateInMemory(
        IDialogContentProvider content,
        ILocalizer? localizer = null,
        ILineSynthesizer? synthesizer = null,
        IHandlerRegistry? registry = null) => new()
    {
        Content = content,
        Registry = registry ?? DialogExtensionRegistry.CreateWithBuiltins(),
        Standing = new StandingService(new InMemoryStandingStore(), new WeightedStandingPolicy(), StandingTiers.Default, content.GetFaction),
        Quests = new InMemoryQuestService(),
        Variables = new InMemoryVariableStore(),
        Visits = new InMemoryVisitHistory(),
        Localizer = localizer ?? new PassThroughLocalizer(),
        Events = new DialogEventBus(),
        Random = new SystemRandomSource(),
        Synthesizer = synthesizer,
    };
}
