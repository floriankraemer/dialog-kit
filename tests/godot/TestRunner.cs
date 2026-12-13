using System;
using System.Linq;
using System.Reflection;
using Godot;

namespace DialogKit.GodotTests;

/// <summary>
/// Headless runner for tests that need Godot: godot --headless --path . res://tests/godot/run_tests.tscn
/// Runs every class in DialogKit.GodotTests with an instance method <c>void Run(T t)</c>, ordered by name.
/// Optional filter after <c>--</c>: a substring of the class name. Prints "N checks, M failures".
/// </summary>
public partial class TestRunner : Node
{
    public override void _Ready() => CallDeferred(nameof(RunAll));

    private void RunAll()
    {
        var filter = OS.GetCmdlineUserArgs().FirstOrDefault() ?? "";
        var t = new T();
        var types = Assembly.GetExecutingAssembly().GetTypes()
            .Where(x => x.Namespace == typeof(T).Namespace && x != typeof(T) && x != typeof(TestRunner))
            .Where(x => x.GetMethod("Run", new[] { typeof(T) }) != null && x.Name.Contains(filter))
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .ToList();
        foreach (var type in types)
        {
            Console.WriteLine("== " + type.Name);
            try
            {
                var inst = Activator.CreateInstance(type);
                type.GetMethod("Run", new[] { typeof(T) })!.Invoke(inst, new object[] { t });
            }
            catch (Exception e)
            {
                var ex = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
                t.Check(false, $"{type.Name} threw {ex}");
            }
        }
        Console.WriteLine($"{t.Checks} checks, {t.Failures} failures");
        GetTree().Quit(t.Failures > 0 ? 1 : 0);
    }
}
