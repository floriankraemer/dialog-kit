using System;

namespace DialogKit.GodotTests;

/// <summary>Check counter handed to every Godot-side test class.</summary>
public sealed class T
{
    public int Checks { get; private set; }
    public int Failures { get; private set; }

    public void Check(bool cond, string msg)
    {
        Checks++;
        if (cond) return;
        Failures++;
        Console.Error.WriteLine("  FAIL: " + msg);
    }

    public void Eq<TV>(TV got, TV expected, string msg) =>
        Check(Equals(got, expected), $"{msg} (got {got}, expected {expected})");
}
