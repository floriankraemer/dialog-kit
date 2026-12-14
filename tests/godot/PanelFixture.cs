#if TOOLS
using System;
using System.Linq;
using DialogKit.Authoring;
using DialogKit.Core;
using DialogKit.Editor;
using DialogKit.GodotAdapters;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotTests;

/// <summary>A temp <c>user://</c> workspace with a small dialog ("town"), a broken one, a character and a faction, plus a panel on it.</summary>
internal sealed class PanelFixture : IDisposable
{
    public readonly string Root = "user://dialogkit_test_panel_" + OS.GetProcessId() + "_" + Guid.NewGuid().ToString("N")[..6];
    public readonly GodotWorkspace Workspace;
    public readonly DialogEditorPanel Panel = new();
    public readonly DialogJsonSerializer Serializer = new();
    public readonly FakeVoiceResolver Voices = new();

    public PanelFixture()
    {
        GodotVoice.ResolverOverride = () => Voices;
        Workspace = new GodotWorkspace(Root);
        var town = new DialogGraph
        {
            Id = "town",
            CharacterId = "elder",
            EntryNodeId = "greet",
            Nodes = new DialogNode[]
            {
                new LineNode { Id = "greet", Text = new LocalizedText("", "Hello"), Next = "ask" },
                new ChoiceNode
                {
                    Id = "ask",
                    Options = new[]
                    {
                        new DialogOption { Id = "o1", Text = new LocalizedText("", "Quest"), Target = "reward" },
                        new DialogOption { Id = "o2", Text = new LocalizedText("", "Bye"), Target = "bye" },
                    },
                },
                new ActionNode { Id = "reward", Events = new[] { new EventDef("quest.reward") }, Next = "bye" },
                new EndNode { Id = "bye", Outcome = "done" },
            },
            Layout = new System.Collections.Generic.Dictionary<string, NodePosition>
            {
                ["greet"] = new(0, 0), ["ask"] = new(300, 0), ["reward"] = new(600, 0), ["bye"] = new(900, 0),
            },
        };
        var broken = new DialogGraph
        {
            Id = "broken",
            EntryNodeId = "a",
            Nodes = new DialogNode[] { new LineNode { Id = "a", Text = new LocalizedText("", "x"), Next = "nowhere" } },
        };
        Workspace.Write(ContentKind.Graph, "town", Serializer.Write(town));
        Workspace.Write(ContentKind.Graph, "broken", Serializer.Write(broken));
        Workspace.Write(ContentKind.Character, "elder", Serializer.Write(new CharacterDef { Id = "elder", Name = new LocalizedText("chr.elder.name", "Elder"), FactionId = "guild" }));
        Workspace.Write(ContentKind.Faction, "guild", Serializer.Write(new FactionDef { Id = "guild", Name = new LocalizedText("fac.guild.name", "Guild") }));
        Workspace.Write(ContentKind.Faction, "rivals", Serializer.Write(new FactionDef { Id = "rivals" }));
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(Panel);
        Panel.Initialize(Workspace, DialogExtensionRegistry.CreateWithBuiltins());
    }

    public GraphEditor Open(string id = "town")
    {
        Panel.OpenGraph(id);
        return Panel.CurrentEditor!;
    }

    public string NameOf(string nodeId) => Panel.View.GetGraphNode(nodeId)!.Name;

    public T Find<T>(string name) where T : Node => (T?)Panel.FindChild(name, true, false)
        ?? throw new InvalidOperationException("Control not found: " + name);

    public T FindIn<T>(string parent, string name) where T : Node => (T?)Find<Control>(parent).FindChild(name, true, false)
        ?? throw new InvalidOperationException("Control not found: " + parent + "/" + name);

    public static void Type(TextEdit edit, string text)
    {
        edit.Text = text;
        edit.EmitSignal(Control.SignalName.FocusExited);
    }

    public static void Type(LineEdit edit, string text)
    {
        edit.Text = text;
        edit.EmitSignal(LineEdit.SignalName.TextSubmitted, text);
    }

    public static void Choose(OptionButton picker, string? id) => EditorUi.Choose(picker, id);

    public static void Press(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);

    public void Dispose()
    {
        GodotVoice.ResolverOverride = null;
        Panel.GetParent()?.RemoveChild(Panel);
        Panel.Free();
        TestGodotWorkspace.Cleanup(Root);
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }
}
#endif
