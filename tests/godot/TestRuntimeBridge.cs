using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Godot;
using static DialogKit.GodotTests.BridgeTestIo;

namespace DialogKit.GodotTests;

public class TestRuntimeBridge
{
    public void Run(T t)
    {
        RunnerJoinsGroup(t);
        Sessions(t);
        Gating(t);
    }

    private static Node Root => ((SceneTree)Engine.GetMainLoop()).Root;

    private static FakeEngine MakeEngine() => new(TestServices.Make(new FakeLocalizer(), new DialogDatabase(), new DialogEventBus()))
    {
        Script = _ => new DialogStep[]
        {
            new LineStep("n1", "npc", "Hello", false),
            new ChoiceStep("n2", "Pick", new[] { new PresentedOption("a", "A", true, null), new PresentedOption("b", "B", false, "locked") }),
            new EndStep("n3", "done"),
        },
    };

    private static void RunnerJoinsGroup(T t)
    {
        var runner = new DialogRunner();
        Root.AddChild(runner);
        t.Check(runner.IsInGroup(DialogRunner.GroupName), "a runner in the tree is in the dialogkit_runners group");
        Root.RemoveChild(runner);
        runner.Free();
    }

    private static void Sessions(T t)
    {
        var engine = MakeEngine();
        var runner = new DialogRunner { Name = "BridgeRunner" };
        var bridge = new DialogMcpRuntimeBridge { Port = FreePort() };
        Root.AddChild(runner);
        Root.AddChild(bridge);
        try
        {
            runner.Initialize(engine);
            bridge.Initialize(engine, new InMemoryWorkspace());
            t.Check(bridge.IsActive && bridge.ActivePort == bridge.Port, "the bridge listens in a debug build with a port");
            void Poll() => bridge._Process(0);

            var tools = (JsonArray)Call(bridge.Port, "list_tools", null, Poll).Result!;
            var names = tools.Select(n => n!["name"]!.GetValue<string>()).ToList();
            t.Check(names.Contains("dialog_runtime_sessions") && names.Contains("dialog_runtime_choose"), "runtime tools are listed");
            t.Check(names.Contains("dialog_validate") && names.Contains("dialog_sim_start"), "content and simulation tools are listed");

            var none = Data(Call(bridge.Port, "dialog_runtime_sessions", null, Poll));
            t.Eq(none?["sessions"]?.AsArray().Count, 1, "one runner is listed");
            t.Eq(none?["sessions"]?[0]?["running"]?.GetValue<bool>(), false, "it is not running yet");

            runner.StartDialog("p1", "town");
            var started = Data(Call(bridge.Port, "dialog_runtime_sessions", null, Poll))!["sessions"]![0]!;
            t.Eq(started["step"]?["kind"]?.GetValue<string>(), "line", "the current step is a line");
            t.Eq(started["step"]?["text"]?.GetValue<string>(), "Hello", "with its text");
            t.Eq(started["graph"]?.GetValue<string>(), "g", "graph id of the session");
            t.Check(started["runner"]!.GetValue<string>().EndsWith("BridgeRunner"), "runner path");

            runner.Advance();
            var atChoice = Data(Call(bridge.Port, "dialog_runtime_sessions", null, Poll))!["sessions"]![0]!;
            t.Eq(atChoice["step"]?["kind"]?.GetValue<string>(), "choice", "now at a choice");
            t.Eq(atChoice["node"]?.GetValue<string>(), "n2", "node id");

            var disabled = Call(bridge.Port, "dialog_runtime_choose", new JsonObject { ["option"] = "b" }, Poll);
            t.Check(disabled.Result?["isError"]?.GetValue<bool>() == true, "a disabled option is refused");
            var unknown = Call(bridge.Port, "dialog_runtime_choose", new JsonObject { ["option"] = "zzz" }, Poll);
            t.Check(unknown.Result?["isError"]?.GetValue<bool>() == true, "an unknown option is refused");

            var chosen = Data(Call(bridge.Port, "dialog_runtime_choose", new JsonObject { ["option"] = "a", ["runner"] = 0 }, Poll));
            t.Eq(engine.Last!.LastChosen, "a", "the runner received the choice");
            t.Eq(chosen?["step"]?["kind"]?.GetValue<string>(), "end", "the dialog advanced to its end");
            t.Check(!runner.IsRunning, "the runner is finished");

            var noEditor = Call(bridge.Port, "dialog_editor_status", null, Poll);
            t.Check(noEditor.Result?["isError"]?.GetValue<bool>() == true && noEditor.Result["text"]!.GetValue<string>().Contains("No editor"), "editor tools are unavailable");
        }
        finally
        {
            Root.RemoveChild(bridge);
            Root.RemoveChild(runner);
            bridge.Free();
            runner.Free();
        }
    }

    private static void Gating(T t)
    {
        var engine = MakeEngine();
        var previous = DialogMcpRuntimeBridge.IsDebugBuild;
        try
        {
            DialogMcpRuntimeBridge.IsDebugBuild = () => false;
            var release = new DialogMcpRuntimeBridge { Port = FreePort() };
            release.Initialize(engine);
            t.Check(!release.IsActive, "a release build never listens");
            release.Free();

            DialogMcpRuntimeBridge.IsDebugBuild = () => true;
            var off = new DialogMcpRuntimeBridge();
            if (BridgePort.Resolve() == 0)
            {
                off.Initialize(engine);
                t.Check(!off.IsActive, "port 0 without the environment variable keeps it off");
            }
            off.Free();

            var invalid = new DialogMcpRuntimeBridge { Port = 70000 };
            invalid.Initialize(engine);
            t.Check(!invalid.IsActive, "an invalid port keeps it off");
            invalid.Free();

            var port = FreePort();
            using var blocker = new LineBridgeServer(s => s);
            blocker.Start(port);
            var busy = new DialogMcpRuntimeBridge { Port = port };
            busy.Initialize(engine);
            t.Check(!busy.IsActive, "a busy port leaves it off without crashing");
            busy.Free();
        }
        finally
        {
            DialogMcpRuntimeBridge.IsDebugBuild = previous;
        }
    }
}
