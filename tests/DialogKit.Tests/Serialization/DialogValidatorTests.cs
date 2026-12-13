using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using DialogKit.Serialization;
using DialogKit.Tests.Serialization.Fakes;
using Xunit;

namespace DialogKit.Tests.Serialization;

public class DialogValidatorTests
{
    private readonly DialogValidator _v = new();

    private static DialogDatabase Db(params DialogGraph[] graphs)
    {
        var db = new DialogDatabase();
        db.AddOrReplace(Samples.FullCharacter());
        db.AddOrReplace(Samples.FullFaction());
        foreach (var g in graphs) db.AddOrReplace(g);
        return db;
    }

    private IReadOnlyList<ValidationIssue> Run(DialogGraph g, DialogDatabase? db = null, ValidationOptions? o = null) =>
        _v.ValidateGraph(g, db ?? Db(g), FakeRegistry.ForSamples(), o);

    private static LineNode L(string id, string? next = null, string text = "hi") =>
        new() { Id = id, Text = new LocalizedText("k." + id, text), Next = next };

    private static DialogGraph G(string entry, params DialogNode[] nodes) =>
        new() { Id = "g", CharacterId = "merchant", EntryNodeId = entry, Nodes = nodes };

    private static void Has(IReadOnlyList<ValidationIssue> issues, string code, IssueSeverity sev, string? nodeId = null)
    {
        var hit = issues.FirstOrDefault(i => i.Code == code && (nodeId is null || i.NodeId == nodeId));
        Assert.True(hit is not null, $"expected {code} but got: {string.Join(", ", issues.Select(i => i.Code + "@" + i.NodeId))}");
        Assert.Equal(sev, hit!.Severity);
        Assert.Equal("g", hit.GraphId);
    }

    private static void Lacks(IReadOnlyList<ValidationIssue> issues, string code) =>
        Assert.DoesNotContain(issues, i => i.Code == code);

    [Fact]
    public void Sample_graph_has_no_errors_or_warnings()
    {
        var g = Samples.FullGraph();
        var issues = Run(g);
        Assert.DoesNotContain(issues, i => i.Severity != IssueSeverity.Info && i.Code != "jump_target_missing");
    }

    [Fact]
    public void Missing_entry()
    {
        var issues = Run(G("nope", L("a")));
        Has(issues, "missing_entry", IssueSeverity.Error);
        Lacks(issues, "unreachable_node");
    }

    [Fact]
    public void Duplicate_node_id()
        => Has(Run(G("a", L("a"), L("a"))), "duplicate_node_id", IssueSeverity.Error, "a");

    [Fact]
    public void Dangling_target_for_next_option_route_default()
    {
        var g = G("a",
            L("a", "missing1"),
            new ChoiceNode { Id = "c", Options = new[] { new DialogOption { Id = "o", Text = new LocalizedText("k", "t"), Target = "missing2" } } },
            new BranchNode { Id = "b", Routes = new[] { new BranchRoute(new LeafCondition("flag", ParamBag.Empty), "missing3") }, DefaultTarget = "missing4" });
        var d = Run(g).Where(i => i.Code == "dangling_target").ToList();
        Assert.Equal(4, d.Count);
        Assert.All(d, i => Assert.Equal(IssueSeverity.Error, i.Severity));
        Assert.Contains(d, i => i.NodeId == "c" && i.OptionId == "o");
    }

    [Fact]
    public void Unreachable_node_is_warning()
    {
        var issues = Run(G("a", L("a"), L("island")));
        Has(issues, "unreachable_node", IssueSeverity.Warning, "island");
        Assert.DoesNotContain(issues, i => i.Code == "unreachable_node" && i.NodeId == "a");
    }

    [Fact]
    public void Reachability_follows_all_edge_kinds()
    {
        var g = G("a",
            L("a", "c"),
            new ChoiceNode { Id = "c", Options = new[] { new DialogOption { Id = "o", Text = new LocalizedText("k", "t"), Target = "b" } } },
            new BranchNode { Id = "b", Routes = new[] { new BranchRoute(new LeafCondition("flag", ParamBag.Empty), "r") }, DefaultTarget = "d" },
            new EndNode { Id = "r" }, new EndNode { Id = "d" });
        Lacks(Run(g), "unreachable_node");
    }

    [Fact]
    public void Jump_to_other_graph_does_not_make_that_graphs_nodes_reachable()
    {
        var other = new DialogGraph { Id = "other", EntryNodeId = "x", Nodes = new DialogNode[] { new EndNode { Id = "x" } } };
        var g = G("a", new JumpNode { Id = "a", GraphId = "other", NodeId = "x" }, new EndNode { Id = "unused" });
        var issues = Run(g, Db(g, other));
        Has(issues, "unreachable_node", IssueSeverity.Warning, "unused");
        Lacks(issues, "jump_target_missing");
    }

    [Fact]
    public void Jump_inside_graph_reaches_target_and_defaults_to_entry()
    {
        var g = G("a", new JumpNode { Id = "a", NodeId = "b" }, new JumpNode { Id = "b" });
        var issues = Run(g);
        Lacks(issues, "unreachable_node");
        Lacks(issues, "jump_target_missing");
    }

    [Fact]
    public void Jump_target_missing_cases()
    {
        var other = new DialogGraph { Id = "other", EntryNodeId = "x", Nodes = new DialogNode[] { new EndNode { Id = "x" } } };
        var g = G("a",
            L("a", "j1"),
            new JumpNode { Id = "j1", GraphId = "ghost" },
            new JumpNode { Id = "j2", GraphId = "other", NodeId = "nope" },
            new JumpNode { Id = "j3", NodeId = "nope" });
        var hits = Run(g, Db(g, other)).Where(i => i.Code == "jump_target_missing").Select(i => i.NodeId).OrderBy(x => x).ToList();
        Assert.Equal(new[] { "j1", "j2", "j3" }, hits);
    }

    [Fact]
    public void Implicit_end_is_info_for_line_action_ai_custom()
    {
        var g = G("a", L("a", "b"),
            new ActionNode { Id = "b", Next = "c" },
            new AiLineNode { Id = "c", Instruction = "x", Fallback = new LocalizedText("k", "f"), Next = "d" },
            new CustomNode { Id = "d", Type = "shop_ui", Params = ParamBag.Of(("shop", "m")), Next = "e" },
            L("e"));
        var issues = Run(g);
        Assert.Equal(new[] { "e" }, issues.Where(i => i.Code == "implicit_end").Select(i => i.NodeId).ToArray());
        Has(issues, "implicit_end", IssueSeverity.Info, "e");
    }

    [Fact]
    public void Empty_choice_is_error()
        => Has(Run(G("a", new ChoiceNode { Id = "a" })), "empty_choice", IssueSeverity.Error, "a");

    [Fact]
    public void Duplicate_option_id_is_error()
    {
        var o = new DialogOption { Id = "o", Text = new LocalizedText("k", "t") };
        var issues = Run(G("a", new ChoiceNode { Id = "a", Options = new[] { o, o } }));
        Has(issues, "duplicate_option_id", IssueSeverity.Error, "a");
        Assert.Equal("o", issues.First(i => i.Code == "duplicate_option_id").OptionId);
    }

    [Fact]
    public void Unknown_condition_effect_and_node_handler()
    {
        var g = G("a",
            new ChoiceNode { Id = "a", Options = new[]
            {
                new DialogOption { Id = "o", Text = new LocalizedText("k", "t"),
                    Condition = new NotCondition(new LeafCondition("ghost_cond", ParamBag.Empty)),
                    Effects = new[] { new EffectDef("ghost_effect") } },
            } },
            new ActionNode { Id = "b", Effects = new[] { new EffectDef("ghost_effect2") } },
            new BranchNode { Id = "c", Routes = new[] { new BranchRoute(new LeafCondition("ghost_cond2", ParamBag.Empty), "a") } },
            new CustomNode { Id = "d", Type = "ghost_node" });
        var issues = Run(g);
        Assert.Equal(2, issues.Count(i => i.Code == "unknown_condition"));
        Assert.Equal(2, issues.Count(i => i.Code == "unknown_effect"));
        Has(issues, "unknown_node_handler", IssueSeverity.Error, "d");
        Assert.All(issues.Where(i => i.Code.StartsWith("unknown_") && i.Code != "unknown_character"), i => Assert.Equal(IssueSeverity.Error, i.Severity));
    }

    [Fact]
    public void Missing_required_param_in_condition_effect_and_custom_node()
    {
        var g = G("a",
            new ActionNode { Id = "a", Effects = new[] { new EffectDef("set_flag") }, Next = "b" },
            new BranchNode { Id = "b", Routes = new[] { new BranchRoute(new LeafCondition("quest_state", ParamBag.Of(("quest", "q"))), "c") } },
            new CustomNode { Id = "c", Type = "shop_ui", Next = "a" });
        var issues = Run(g).Where(i => i.Code == "missing_param").ToList();
        Assert.Equal(3, issues.Count);
        Assert.All(issues, i => Assert.Equal(IssueSeverity.Error, i.Severity));
        Assert.Contains(issues, i => i.NodeId == "b" && i.Message.Contains("state"));
    }

    [Fact]
    public void Optional_param_may_be_absent()
    {
        var reg = new FakeRegistry().Add(new FakeEffect("e", ParamSchema.Of(new ParamSpec("p", ParamType.String, Required: false))));
        var g = G("a", new ActionNode { Id = "a", Effects = new[] { new EffectDef("e") } });
        Assert.DoesNotContain(_v.ValidateGraph(g, Db(g), reg), i => i.Code == "missing_param");
    }

    [Fact]
    public void Unknown_character_for_graph_and_speaker_but_player_and_narrator_ok()
    {
        var g = G("a",
            new LineNode { Id = "a", Speaker = "player", Text = new LocalizedText("k", "t"), Next = "b" },
            new LineNode { Id = "b", Speaker = "narrator", Text = new LocalizedText("k", "t"), Next = "c" },
            new LineNode { Id = "c", Speaker = "ghost", Text = new LocalizedText("k", "t"), Next = "d" },
            new AiLineNode { Id = "d", Speaker = "ghost2", Instruction = "x", Fallback = new LocalizedText("k", "f") }) with { CharacterId = "nobody" };
        var issues = Run(g).Where(i => i.Code == "unknown_character").ToList();
        Assert.Equal(3, issues.Count);
        Assert.Contains(issues, i => i.NodeId is null && i.CharacterId == "nobody");
        Assert.Contains(issues, i => i.NodeId == "c" && i.CharacterId == "ghost");
        Assert.Contains(issues, i => i.NodeId == "d");
        Assert.All(issues, i => Assert.Equal(IssueSeverity.Error, i.Severity));
    }

    [Fact]
    public void Unknown_faction_and_missing_default_dialog_for_characters()
    {
        var db = new DialogDatabase();
        db.AddOrReplace(new CharacterDef { Id = "c1", FactionId = "ghost", DefaultDialogId = "ghost_dialog" });
        db.AddOrReplace(new FactionDef { Id = "f1", Relations = new Dictionary<string, double> { ["ghost"] = 1 } });
        var issues = _v.ValidateAll(db, FakeRegistry.ForSamples());
        var f = Assert.Single(issues, i => i.Code == "unknown_faction" && i.CharacterId == "c1");
        Assert.Equal(IssueSeverity.Error, f.Severity);
        var d = Assert.Single(issues, i => i.Code == "missing_default_dialog");
        Assert.Equal("c1", d.CharacterId);
        Assert.Equal(IssueSeverity.Error, d.Severity);
        Assert.Contains(issues, i => i.Code == "unknown_faction" && i.FactionId == "f1");
    }

    [Fact]
    public void ValidateAll_covers_every_graph_and_character()
    {
        var bad = new DialogGraph { Id = "bad", EntryNodeId = "zzz", Nodes = new DialogNode[] { new EndNode { Id = "a" } } };
        var db = Db(Samples.FullGraph(), bad);
        var issues = _v.ValidateAll(db, FakeRegistry.ForSamples());
        Assert.Contains(issues, i => i.Code == "missing_entry" && i.GraphId == "bad");
    }

    [Fact]
    public void Ai_line_without_fallback_is_warning()
    {
        var issues = Run(G("a", new AiLineNode { Id = "a", Instruction = "x", Next = "b" }, new EndNode { Id = "b" }));
        Has(issues, "ai_line_without_fallback", IssueSeverity.Warning, "a");
    }

    [Fact]
    public void Missing_key_is_info_when_text_has_no_key()
    {
        var issues = Run(G("a", new LineNode { Id = "a", Text = new LocalizedText("", "hi"), Next = "b" }, new EndNode { Id = "b" }));
        Has(issues, "missing_key", IssueSeverity.Info, "a");
        Lacks(Run(G("a", new LineNode { Id = "a", Text = LocalizedText.Empty, Next = "b" }, new EndNode { Id = "b" })), "missing_key");
    }

    private sealed class FakeLocalizer : ILocalizer
    {
        public string Translate(LocalizedText text, string locale, IReadOnlyDictionary<string, object?>? args = null) => text.Fallback;
        public bool HasKey(string key, string locale) => locale == "en" || key == "k.a";
    }

    [Fact]
    public void Missing_translation_only_with_localizer_and_locales()
    {
        var g = G("a", new LineNode { Id = "a", Text = new LocalizedText("k.a", "x"), Next = "b" }, new LineNode { Id = "b", Text = new LocalizedText("k.b", "y") });
        Lacks(Run(g), "missing_translation");
        Lacks(Run(g, null, new ValidationOptions { Localizer = new FakeLocalizer() }), "missing_translation");
        var issues = Run(g, null, new ValidationOptions { Localizer = new FakeLocalizer(), Locales = new[] { "en", "de" } });
        var m = Assert.Single(issues, i => i.Code == "missing_translation");
        Assert.Equal(IssueSeverity.Warning, m.Severity);
        Assert.Equal("b", m.NodeId);
        Assert.Contains("de", m.Message);
    }
}
