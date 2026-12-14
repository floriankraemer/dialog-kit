#if TOOLS
using System.Linq;
using DialogKit.Core;
using DialogKit.Editor;
using Godot;
using static DialogKit.GodotTests.PanelFixture;

namespace DialogKit.GodotTests;

public class TestVoiceEditor
{
    private const string Greet = "res://demo/voice/en/dlg.fenn_main.greet.wav";
    private const string GreetDe = "res://demo/voice/de/dlg.fenn_main.greet.wav";

    public void Run(T t)
    {
        LineVoice(t);
        ChoiceVoice(t);
        PreviewVoice(t);
        PreviewRefresh(t);
    }

    private static void Select(PanelFixture f, string id) => f.Panel.View.HandleNodeSelected(f.NameOf(id));

    private static void LineVoice(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        f.Voices.Table["en/dlg.town.greet"] = Greet;
        f.Voices.Table["de/dlg.town.greet"] = GreetDe;
        Select(f, "greet");
        t.Eq(f.Find<Label>("voice_status").Text, "no voice file for en", "no key, no file");
        t.Check(f.Find<Button>("voice_play").Disabled, "play disabled without a file");
        Press(f.Find<Button>("text_autokey"));
        Select(f, "ask");
        Select(f, "greet");
        t.Eq(f.Find<Label>("voice_status").Text, "voice: " + Greet, "status shows the convention path");
        var field = f.Find<VoiceField>("voice_voice_field");
        t.Eq(field.ResolvedPath, Greet, "field resolves the path");
        Press(f.Find<Button>("voice_play"));
        t.Eq(field.LastPlayedPath, Greet, "play button plays the resolved file");
        t.Check(field.FindChild("voice_player", true, false) is AudioStreamPlayer { Playing: true }, "audio player running");

        f.Panel.PreviewTab.ContextEditors.Locale.Text = "de";
        Select(f, "ask");
        Select(f, "greet");
        t.Eq(f.Find<Label>("voice_status").Text, "voice: " + GreetDe, "preview locale picks the file");
        f.Panel.PreviewTab.ContextEditors.Locale.Text = "fr";
        Select(f, "ask");
        Select(f, "greet");
        t.Eq(f.Find<Label>("voice_status").Text, "no voice file for fr", "missing locale reported");
        t.Check(!field.PlayNow(), "play on a missing file returns false");
        f.Panel.PreviewTab.ContextEditors.Locale.Text = "en";

        Type(f.Find<LineEdit>("voice"), "res://demo/voice/{locale}/custom.wav");
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Voice, "res://demo/voice/{locale}/custom.wav", "override stored on the node");
        t.Eq(f.Find<Label>("voice_status").Text, "voice: res://demo/voice/en/custom.wav", "status follows the override");
        f.Panel.Undo();
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Voice, null, "override edit is one undo step");
        Type(f.Find<LineEdit>("voice"), "x.wav");
        Type(f.Find<LineEdit>("voice"), "  ");
        t.Eq(((LineNode)ed.Graph.FindNode("greet")!).Voice, null, "blank clears the override");

        ed.AddNode("ai_line", "gen");
        Select(f, "gen");
        Type(f.Find<LineEdit>("voice"), "res://v/gen.wav");
        t.Eq(((AiLineNode)ed.Graph.FindNode("gen")!).Voice, "res://v/gen.wav", "ai_line voice override");
    }

    private static void ChoiceVoice(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        Select(f, "ask");
        Type(f.Find<LineEdit>("prompt_voice"), "res://v/prompt.wav");
        t.Eq(((ChoiceNode)ed.Graph.FindNode("ask")!).PromptVoice, "res://v/prompt.wav", "prompt voice stored");
        Type(f.Find<LineEdit>("opt_o1_voice"), "res://v/o1.wav");
        var n = (ChoiceNode)ed.Graph.FindNode("ask")!;
        t.Eq(n.Options[0].Voice, "res://v/o1.wav", "option voice stored");
        t.Eq(n.Options[1].Voice, null, "other option untouched");
        t.Eq(n.PromptVoice, "res://v/prompt.wav", "prompt voice kept");
        t.Eq(f.Find<Label>("opt_o1_voice_status").Text, "voice: res://v/o1.wav", "option status");
        Press(f.Find<Button>("opt_o1_voice_play"));
        t.Eq(f.Find<VoiceField>("opt_o1_voice_voice_field").LastPlayedPath, "res://v/o1.wav", "option play");
    }

    private static void PreviewVoice(T t)
    {
        using var f = new PanelFixture();
        var ed = f.Open();
        ed.ReplaceNode(((LineNode)ed.Graph.FindNode("greet")!) with { Text = new LocalizedText("dlg.town.greet", "Hello") });
        f.Voices.Table["en/dlg.town.greet"] = Greet;
        var p = f.Panel.PreviewTab;
        t.Check(p.VoiceToggle.ButtonPressed, "voice toggle on by default");
        p.StartAsync().GetAwaiter().GetResult();
        t.Eq(p.CurrentVoicePath, Greet, "preview resolves the line's voice");
        t.Eq(p.VoiceStatusText, "voice: " + Greet, "status line shows the path");
        t.Eq(p.LastPlayedVoice, Greet, "voice played when the line is reached");
        t.Check(p.TranscriptText.Contains("[voice: " + Greet + "]"), "transcript tags the line");
        p.ContinueAsync().GetAwaiter().GetResult();
        t.Eq(p.CurrentVoicePath, "", "choice without prompt has no voice");
        t.Eq(p.VoiceStatusText, "", "no status at a choice without prompt");

        p.VoiceToggle.ButtonPressed = false;
        p.StartAsync().GetAwaiter().GetResult();
        t.Eq(p.CurrentVoicePath, Greet, "path still shown with voice off");
        p.StartAsync().GetAwaiter().GetResult();
        t.Eq(p.LastPlayedVoice, "", "voice off: nothing played");

        p.VoiceToggle.ButtonPressed = true;
        ed.ReplaceNode(((LineNode)ed.Graph.FindNode("greet")!) with { Text = new LocalizedText("dlg.town.other", "Hello") });
        p.StartAsync().GetAwaiter().GetResult();
        t.Eq(p.VoiceStatusText, "no voice file for en", "missing file reported");
        ed.ReplaceNode(((LineNode)ed.Graph.FindNode("greet")!) with { Voice = "res://v/{locale}/x.wav" });
        p.StartAsync().GetAwaiter().GetResult();
        t.Eq(p.CurrentVoicePath, "res://v/en/x.wav", "node override used");
    }

    private static void PreviewRefresh(T t)
    {
        using var f = new PanelFixture();
        f.Open();
        var p = f.Panel.PreviewTab;
        t.Check(f.Find<Button>("preview_refresh") is not null, "refresh button exists");
        p.Refresh();
        t.Eq(p.TranscriptText, "", "refresh before start does nothing");
        p.StartAsync().GetAwaiter().GetResult();
        var calls = 0;
        p.RefreshHook = _ => { calls++; return new LineStep("greet", "elder", "Changed", false); };
        p.ContextEditors.Standing.Text = "elder=10";
        Press(f.Find<Button>("preview_refresh"));
        t.Eq(calls, 1, "refresh asks the session");
        t.Check(p.CurrentStep is LineStep, "still at the line");
        p.ContextEditors.Standing.Text = "elder=oops";
        Press(f.Find<Button>("preview_refresh"));
        t.Check(p.ErrorText.Contains("not a number") && calls == 1, "bad context is reported, session not asked");
    }
}
#endif
