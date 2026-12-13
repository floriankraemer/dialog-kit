#if TOOLS
using System;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Core;
using DialogKit.Editor;
using DialogKit.GodotAdapters;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Godot;
using static DialogKit.GodotTests.BridgeTestIo;

namespace DialogKit.GodotTests;

/// <summary>Custom condition used to test that configured extensions reach the editor and the bridges.</summary>
public sealed class AlwaysCondition : IConditionHandler
{
    public string Type => "test_always";
    public string Description => "Always true.";
    public ParamSchema Schema => ParamSchema.Empty;
    public bool Evaluate(ParamBag parameters, DialogContext context) => true;
}

/// <summary>Extension with a condition and an MCP tool, created by name from the project setting.</summary>
public sealed class AlwaysExtension : IDialogExtension, IDialogMcpToolContributor
{
    public string Id => "test.always";
    public void Register(IDialogExtensionRegistry registry) => registry.AddCondition(new AlwaysCondition());
    public System.Collections.Generic.IEnumerable<IDialogMcpTool> GetTools() { yield return new PingTool(); }
}

public sealed class PingTool : IDialogMcpTool
{
    public string Name => "test_ping";
    public string Description => "Answers pong.";
    public JsonObject InputSchema => new() { ["type"] = "object", ["properties"] = new JsonObject() };
    public bool ReadOnly => true;
    public JsonNode? Invoke(JsonObject arguments, DialogToolContext context) => new JsonObject { ["pong"] = true };
}

public class TestExtensions
{
    public void Run(T t)
    {
        SettingIsRegistered(t);
        EditorKnowsConfiguredExtensions(t);
        BadNamesAreReported(t);
        RuntimeBridgeTakesContributors(t);
    }

    private static void SettingIsRegistered(T t)
    {
        DialogKitPlugin.RegisterSettings();
        t.Check(ProjectSettings.HasSetting(DialogKitPlugin.ExtensionsSetting), "extensions setting registered");
        t.Eq(EditorExtensions.ReadSetting().Length, 0, "no extensions by default");
    }

    private static void EditorKnowsConfiguredExtensions(T t)
    {
        ProjectSettings.SetSetting(DialogKitPlugin.ExtensionsSetting, new[] { typeof(AlwaysExtension).FullName! });
        try
        {
            var ext = EditorExtensions.FromProjectSettings();
            t.Eq(ext.Errors.Count, 0, "no load errors");
            t.Check(ext.Registry.GetCondition("test_always") is not null, "the registry knows the custom condition");
            t.Check(ext.Registry.GetCondition("quest_state") is not null, "built-ins are still there");
            t.Eq(ext.Contributors.Count, 1, "the extension is an MCP contributor");

            using var f = new PanelFixture();
            var graph = new DialogGraph
            {
                Id = "custom",
                EntryNodeId = "ask",
                Nodes = new DialogNode[]
                {
                    new ChoiceNode
                    {
                        Id = "ask",
                        Options = new[]
                        {
                            new DialogOption { Id = "o", Text = new LocalizedText("", "Go"), Target = "bye", Condition = new LeafCondition("test_always", ParamBag.Empty) },
                        },
                    },
                    new EndNode { Id = "bye", Outcome = "done" },
                },
            };
            f.Workspace.Write(ContentKind.Graph, "custom", f.Serializer.Write(graph));

            f.Panel.Initialize(f.Workspace, DialogExtensionRegistry.CreateWithBuiltins());
            t.Check(f.Panel.ValidateNow().Any(i => i.Code == "unknown_condition"), "without the extension the condition is unknown");

            f.Panel.Initialize(f.Workspace, ext.Registry);
            t.Check(!f.Panel.ValidateNow().Any(i => i.Code == "unknown_condition"), "with the extension the validator accepts it");

            using var host = EditorBridgeHost.Create(f.Panel, f.Workspace, ext.Registry, null, ext.Contributors);
            var listed = host.ListTools().Select(n => n!["name"]!.GetValue<string>()).ToList();
            t.Check(listed.Contains("test_ping"), "the editor bridge host lists the contributed tool");
            t.Check(!host.Call("test_ping", new JsonObject()).IsError, "and runs it");
            var types = host.Call("dialog_list_condition_types", new JsonObject());
            t.Check(types.Text.Contains("test_always"), "condition type listing includes the custom type");
        }
        finally
        {
            ProjectSettings.SetSetting(DialogKitPlugin.ExtensionsSetting, Array.Empty<string>());
        }
    }

    private static void BadNamesAreReported(T t)
    {
        var ext = EditorExtensions.Build(new[] { "No.Such.Type", typeof(AlwaysExtension).FullName! });
        t.Eq(ext.Errors.Count, 1, "one error for the bad name");
        t.Check(ext.Registry.GetCondition("test_always") is not null, "the good one still loads");
    }

    private static void RuntimeBridgeTakesContributors(T t)
    {
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        var engine = new FakeEngine(TestServices.Make(new FakeLocalizer(), new DialogDatabase(), new DialogEventBus()));
        var bridge = new DialogMcpRuntimeBridge { Port = FreePort() };
        root.AddChild(bridge);
        try
        {
            bridge.Initialize(engine, new InMemoryWorkspace(), contributors: new IDialogMcpToolContributor[] { new AlwaysExtension() });
            void Poll() => bridge._Process(0);
            var tools = (JsonArray)Call(bridge.Port, "list_tools", null, Poll).Result!;
            t.Check(tools.Any(n => n!["name"]!.GetValue<string>() == "test_ping"), "the runtime bridge lists a game tool");
        }
        finally
        {
            root.RemoveChild(bridge);
            bridge.Free();
        }
    }
}
#endif
