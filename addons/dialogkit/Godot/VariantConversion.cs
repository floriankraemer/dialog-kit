using System.Collections.Generic;
using System.Globalization;
using DialogKit.Core;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Converts between the toolkit's plain values (<see cref="ParamBag"/> rules) and Godot variants,
/// and turns <see cref="DialogStep"/>s into dictionaries that GDScript can consume directly.
/// </summary>
public static class VariantConversion
{
    /// <summary>Converts a <see cref="ParamBag"/> value (null, string, double, bool, list, map) to a Variant.</summary>
    public static Variant ToVariant(object? value) => value switch
    {
        null => default,
        string s => s,
        bool b => b,
        double d => d,
        ParamBag pb => ToDictionary(pb),
        IReadOnlyDictionary<string, object?> map => ToDictionary(map),
        IReadOnlyList<object?> list => ToArray(list),
        _ => ToVariant(ParamBag.Normalize(value)),
    };

    /// <summary>Converts a Variant to a <see cref="ParamBag"/> value; unsupported types become their string form.</summary>
    public static object? FromVariant(Variant v) => v.VariantType switch
    {
        Variant.Type.Nil => null,
        Variant.Type.Bool => v.AsBool(),
        Variant.Type.Int or Variant.Type.Float => v.AsDouble(),
        Variant.Type.String or Variant.Type.StringName => v.AsString(),
        Variant.Type.Dictionary => ToParamBag(v.AsGodotDictionary()),
        Variant.Type.Array => FromArray(v.AsGodotArray()),
        _ => v.ToString(),
    };

    public static GDictionary ToDictionary(IEnumerable<KeyValuePair<string, object?>> values)
    {
        var d = new GDictionary();
        foreach (var kv in values) d[kv.Key] = ToVariant(kv.Value);
        return d;
    }

    public static GArray ToArray(IEnumerable<object?> values)
    {
        var a = new GArray();
        foreach (var v in values) a.Add(ToVariant(v));
        return a;
    }

    public static ParamBag ToParamBag(GDictionary dict)
    {
        var values = new List<KeyValuePair<string, object?>>();
        foreach (var kv in dict)
            values.Add(new(kv.Key.AsString(), FromVariant(kv.Value)));
        return new ParamBag(values);
    }

    private static IReadOnlyList<object?> FromArray(GArray array)
    {
        var list = new List<object?>(array.Count);
        foreach (var v in array) list.Add(FromVariant(v));
        return list.AsReadOnly();
    }

    /// <summary>
    /// Dictionary with keys kind ("line"/"choice"/"end"), node, speaker, text, ai, prompt, options
    /// (each {id, text, enabled, reason, voice}), voice (line or prompt audio path) and outcome. Missing values are empty strings, false or empty arrays.
    /// </summary>
    public static GDictionary StepToDictionary(DialogStep step)
    {
        var d = new GDictionary
        {
            ["kind"] = "", ["node"] = step.NodeId ?? "", ["speaker"] = "", ["text"] = "", ["ai"] = false,
            ["prompt"] = "", ["options"] = new GArray(), ["outcome"] = "", ["voice"] = "",
        };
        switch (step)
        {
            case LineStep l:
                d["kind"] = "line"; d["speaker"] = l.SpeakerId; d["text"] = l.Text; d["ai"] = l.IsAiGenerated; d["voice"] = l.VoicePath ?? "";
                break;
            case ChoiceStep c:
                d["kind"] = "choice"; d["prompt"] = c.Prompt ?? ""; d["voice"] = c.PromptVoicePath ?? ""; d["options"] = OptionsToArray(c.Options);
                break;
            case EndStep e:
                d["kind"] = "end"; d["outcome"] = e.Outcome ?? "";
                break;
        }
        return d;
    }

    /// <summary>Array of {id, text, enabled, reason, voice} dictionaries.</summary>
    public static GArray OptionsToArray(IEnumerable<PresentedOption> options)
    {
        var a = new GArray();
        foreach (var o in options)
            a.Add(new GDictionary { ["id"] = o.Id, ["text"] = o.Text, ["enabled"] = o.Enabled, ["reason"] = o.DisabledReason ?? "", ["voice"] = o.VoicePath ?? "" });
        return a;
    }

    internal static string Invariant(object? v) => v switch
    {
        null => "",
        double d => d.ToString(CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        _ => System.Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };
}
