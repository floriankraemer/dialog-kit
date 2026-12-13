namespace DialogKit.Core;

/// <summary>Checks the state of a quest.</summary>
public sealed class QuestStateCondition : IConditionHandler
{
    public string Type => "quest_state";
    public string Description => "True when a quest is in the given state.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("quest", ParamType.QuestRef, "Quest id."),
        Args.Spec("state", ParamType.Enum, "Expected state.", true, null, "not_started", "active", "completed", "failed"));

    public bool Evaluate(ParamBag p, DialogContext ctx)
    {
        var quest = Args.Required(p, Type, "quest");
        var expected = Args.Required(p, Type, "state") switch
        {
            "not_started" => QuestState.NotStarted,
            "active" => QuestState.Active,
            "completed" => QuestState.Completed,
            "failed" => QuestState.Failed,
            var other => throw new DialogException($"'{Type}': unknown state '{other}'."),
        };
        return ctx.Services.Quests.GetState(ctx.PlayerId, quest) == expected;
    }
}

/// <summary>Checks whether a quest objective is complete.</summary>
public sealed class QuestObjectiveCondition : IConditionHandler
{
    public string Type => "quest_objective";
    public string Description => "True when a quest objective is (or, with complete=false, is not) complete.";
    public ParamSchema Schema { get; } = ParamSchema.Of(
        Args.Spec("quest", ParamType.QuestRef, "Quest id."),
        Args.Spec("objective", ParamType.String, "Objective id."),
        Args.Spec("complete", ParamType.Bool, "Expected completion.", false, true));

    public bool Evaluate(ParamBag p, DialogContext ctx) =>
        ctx.Services.Quests.IsObjectiveComplete(ctx.PlayerId, Args.Required(p, Type, "quest"), Args.Required(p, Type, "objective"))
        == p.GetBool("complete", true);
}
