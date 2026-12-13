namespace DialogKit.Core;

/// <summary>The conditions and effects every game gets out of the box.</summary>
public sealed class BuiltinExtension : IDialogExtension
{
    public const string ExtensionId = "dialogkit.builtin";

    public string Id => ExtensionId;

    public void Register(IDialogExtensionRegistry registry)
    {
        registry.AddCondition(new StandingCondition());
        registry.AddCondition(new StandingTierCondition());
        registry.AddCondition(new FactionMemberCondition());
        registry.AddCondition(new QuestStateCondition());
        registry.AddCondition(new QuestObjectiveCondition());
        registry.AddCondition(new VarCondition());
        registry.AddCondition(new FlagCondition());
        registry.AddCondition(new VisitedCondition());
        registry.AddCondition(new OptionChosenCondition());
        registry.AddCondition(new RandomCondition());

        registry.AddEffect(new ChangeStandingEffect());
        registry.AddEffect(new SetVarEffect());
        registry.AddEffect(QuestEffect.Start());
        registry.AddEffect(QuestEffect.Advance());
        registry.AddEffect(QuestEffect.Complete());
        registry.AddEffect(QuestEffect.Fail());
        registry.AddEffect(new EmitEventEffect());
    }
}
