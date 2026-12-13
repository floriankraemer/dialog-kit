using System.Collections.Generic;
using DialogKit.Authoring;
using DialogKit.Core;

namespace DialogKit.Tests.Authoring;

/// <summary>Shared sample graph for the authoring tests.</summary>
internal static class AuthoringFixture
{
    public static LeafCondition QuestActive(string quest = "q1") =>
        new("quest_state", ParamBag.Of(("quest", quest), ("state", "active")));

    /// <summary>
    /// greet(line) -> ask(choice: yes -> deal, no -> bye) ; deal(action) -> route(branch: [q1 active -> bye], default bye) ; bye(end).
    /// </summary>
    public static DialogGraph Sample() => new()
    {
        Id = "g1",
        CharacterId = "npc",
        EntryNodeId = "greet",
        Nodes = new DialogNode[]
        {
            new LineNode { Id = "greet", Text = new LocalizedText("k.greet", "Hello there"), Next = "ask" },
            new ChoiceNode
            {
                Id = "ask",
                Options = new[]
                {
                    new DialogOption { Id = "yes", Text = new LocalizedText("k.yes", "Yes"), Target = "deal" },
                    new DialogOption { Id = "no", Text = new LocalizedText("k.no", "No"), Target = "bye" },
                },
            },
            new ActionNode { Id = "deal", Next = "route" },
            new BranchNode
            {
                Id = "route",
                Routes = new[] { new BranchRoute(QuestActive(), "bye") },
                DefaultTarget = "bye",
            },
            new EndNode { Id = "bye", Outcome = "done" },
        },
        Layout = new Dictionary<string, NodePosition> { ["greet"] = new(0, 0), ["ask"] = new(320, 0) },
    };

    public static DialogGraph Empty() => new() { Id = "empty", EntryNodeId = "" };
}
