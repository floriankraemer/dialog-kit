using System.Collections.Generic;
using DialogKit.Core;

namespace DialogKit.Tests.Serialization;

/// <summary>Shared content used by serialization and validation tests.</summary>
internal static class Samples
{
    public static DialogGraph FullGraph() => new()
    {
        Id = "merchant_intro",
        CharacterId = "merchant",
        EntryNodeId = "greet",
        LocalVariables = ParamBag.Of(("met", false), ("visits", 2), ("tags", new object?[] { "a", 1, ParamBag.Of(("x", true)) })),
        Layout = new Dictionary<string, NodePosition> { ["greet"] = new(10, 20.5f), ["ask"] = new(300, 20) },
        Nodes = new DialogNode[]
        {
            new LineNode { Id = "greet", Speaker = "merchant", Text = new LocalizedText("merchant.greet", "Welcome!"), Next = "ask", Comment = "opening" },
            new ChoiceNode
            {
                Id = "ask",
                Prompt = new LocalizedText("merchant.prompt", "What do you want?"),
                Options = new[]
                {
                    new DialogOption
                    {
                        Id = "buy", Text = new LocalizedText("merchant.buy", "Show me your wares."),
                        Condition = new AllCondition(new ConditionExpr[]
                        {
                            new LeafCondition("quest_state", ParamBag.Of(("quest", "q1"), ("state", "active"))),
                            new AnyCondition(new ConditionExpr[] { new NotCondition(new LeafCondition("flag", ParamBag.Of(("name", "x")))), new LeafCondition("flag", ParamBag.Empty) }),
                        }),
                        Visibility = OptionVisibility.ShowDisabled,
                        DisabledReason = new LocalizedText("merchant.buy.off", "Not yet."),
                        Effects = new[] { new EffectDef("set_flag", ParamBag.Of(("name", "shopped"))) },
                        Events = new[] { new EventDef("shop.open", ParamBag.Of(("shop", "main"))) },
                        Target = "route", OnceOnly = true,
                    },
                    new DialogOption { Id = "bye", Text = new LocalizedText("", "Goodbye."), Target = null },
                },
            },
            new BranchNode
            {
                Id = "route",
                Routes = new[] { new BranchRoute(new LeafCondition("flag", ParamBag.Of(("name", "y"))), "act") },
                DefaultTarget = "ai",
            },
            new ActionNode
            {
                Id = "act",
                Effects = new[] { new EffectDef("set_flag", ParamBag.Of(("name", "z"))) },
                Events = new[] { new EventDef("quest.reward") },
                Next = "jmp",
            },
            new JumpNode { Id = "jmp", GraphId = "other", NodeId = "start" },
            new AiLineNode
            {
                Id = "ai", Speaker = "player", Instruction = "Greet", MaxTokens = 120,
                Fallback = new LocalizedText("merchant.ai", "Hi."), Next = "cust",
            },
            new CustomNode { Id = "cust", Type = "shop_ui", Params = ParamBag.Of(("shop", "main")), Next = "fin" },
            new EndNode { Id = "fin", Outcome = "done", Events = new[] { new EventDef("dialog.custom", ParamBag.Of(("n", 3))) } },
        },
    };

    public static CharacterDef FullCharacter() => new()
    {
        Id = "merchant",
        Name = new LocalizedText("merchant.name", "Mira"),
        FactionId = "guild",
        Tags = new[] { "trader", "human" },
        DefaultDialogId = "merchant_intro",
        Persona = new Persona
        {
            Description = "A trader.", Personality = "Shrewd.", SpeechStyle = "Brisk.", Knowledge = "Roads.",
            Secrets = "Smuggler.", Goals = "Profit.", Boundaries = "No politics.", ExampleLines = new[] { "Fresh stock!", "Careful." },
        },
        Attributes = ParamBag.Of(("portrait", "res://m.png"), ("voice", 3)),
    };

    public static FactionDef FullFaction() => new()
    {
        Id = "guild",
        Name = new LocalizedText("guild.name", "Merchant Guild"),
        Relations = new Dictionary<string, double> { ["thieves"] = -0.5, ["crown"] = 0.25 },
        Attributes = ParamBag.Of(("color", "gold")),
    };
}
