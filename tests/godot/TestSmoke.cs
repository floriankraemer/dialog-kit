using DialogKit.Core;

namespace DialogKit.GodotTests;

/// <summary>Proves the runner works and the pure layers compile into the Godot assembly.</summary>
public class TestSmoke
{
    public void Run(T t)
    {
        var p = ParamBag.Of(("x", 1));
        t.Eq(p.GetInt("x"), 1, "ParamBag usable from Godot assembly");
    }
}
