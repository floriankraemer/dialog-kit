using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using Godot;
using Godot.Collections;

namespace DialogKit.GodotTests;

public class TestVariantConversion
{
    public void Run(T t)
    {
        var bag = ParamBag.Of(
            ("s", "hi"), ("n", 3), ("d", 2.5), ("b", true), ("z", null),
            ("list", new List<object?> { 1, "x", false, null }),
            ("nested", ParamBag.Of(("inner", ParamBag.Of(("deep", 7))))));

        var dict = VariantConversion.ToDictionary(bag);
        t.Eq(dict["s"].AsString(), "hi", "string");
        t.Eq(dict["n"].VariantType, Variant.Type.Float, "int normalized to float");
        t.Eq(dict["b"].AsBool(), true, "bool");
        t.Eq(dict["z"].VariantType, Variant.Type.Nil, "null");
        t.Eq(dict["list"].AsGodotArray().Count, 4, "list count");
        t.Eq(dict["nested"].AsGodotDictionary()["inner"].AsGodotDictionary()["deep"].AsDouble(), 7.0, "nested map");

        var back = VariantConversion.ToParamBag(dict);
        t.Check(back.Equals(bag), "round trip equals original: " + back);

        t.Eq(VariantConversion.FromVariant(Variant.From(5)), (object?)5.0, "godot int becomes double");
        t.Eq(VariantConversion.FromVariant(default), null, "nil to null");
        t.Check(VariantConversion.FromVariant(Variant.From(new Vector2(1, 2))) is string, "unsupported type becomes string");

        var line = VariantConversion.StepToDictionary(new LineStep("n1", "npc", "Hello", true));
        t.Eq(line["kind"].AsString(), "line", "line kind");
        t.Eq(line["node"].AsString(), "n1", "line node");
        t.Eq(line["speaker"].AsString(), "npc", "line speaker");
        t.Eq(line["text"].AsString(), "Hello", "line text");
        t.Eq(line["ai"].AsBool(), true, "line ai");

        var choice = VariantConversion.StepToDictionary(new ChoiceStep("n2", "Pick",
            new[] { new PresentedOption("a", "A", true, null), new PresentedOption("b", "B", false, "locked") }));
        t.Eq(choice["kind"].AsString(), "choice", "choice kind");
        t.Eq(choice["prompt"].AsString(), "Pick", "prompt");
        var opts = choice["options"].AsGodotArray();
        t.Eq(opts.Count, 2, "two options");
        var o1 = opts[1].AsGodotDictionary();
        t.Eq(o1["id"].AsString(), "b", "opt id");
        t.Eq(o1["enabled"].AsBool(), false, "opt enabled");
        t.Eq(o1["reason"].AsString(), "locked", "opt reason");

        var end = VariantConversion.StepToDictionary(new EndStep(null, "won"));
        t.Eq(end["kind"].AsString(), "end", "end kind");
        t.Eq(end["outcome"].AsString(), "won", "outcome");
        t.Eq(end["node"].AsString(), "", "null node is empty");
    }
}
