using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using DialogKit.Serialization;
using DialogKit.Core;
using DialogKit.Mcp;
using Xunit;

namespace DialogKit.Tests.Mcp;

public class VoiceToolsTests
{
    private static InMemoryWorkspace Ws()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "v", McpKit.Serializer.Write(new DialogGraph
        {
            Id = "v", CharacterId = "npc", EntryNodeId = "hi",
            Nodes = new DialogNode[]
            {
                new LineNode { Id = "hi", Text = new LocalizedText("v.hi", "Hello"), Next = "ask" },
                new ChoiceNode
                {
                    Id = "ask", Prompt = new LocalizedText("v.p", "Well?"), Options = new[]
                    {
                        new DialogOption { Id = "a", Text = new LocalizedText("v.a", "Yes"), Condition = new LeafCondition("flag", ParamBag.Of(("name", "f"), ("scope", "global"))) },
                        new DialogOption { Id = "b", Text = new LocalizedText("v.b", "No"), Voice = "res://custom/{locale}/b.ogg" },
                    },
                },
            },
        }));
        return ws;
    }

    private static DialogToolHost Host(InMemoryWorkspace ws, params string[] files) =>
        new(new DialogToolContext { Workspace = ws, Registry = DialogExtensionRegistry.CreateWithBuiltins(), ProjectFiles = new InMemoryProjectFiles(files) });

    [Fact]
    public void MissingVoice_lists_missing_locales()
    {
        var host = Host(Ws(), "res://voice/en/v.hi.ogg", "res://voice/de/v.hi.wav", "res://custom/en/b.ogg");
        var r = McpKit.Ok(host, "dialog_missing_voice", "{\"locales\":[\"en\",\"de_AT\"],\"dialog_id\":\"v\"}");
        Assert.Equal(4, (int)r["total"]!);
        var missing = ((JsonArray)r["missing"]!).Cast<JsonObject>().ToDictionary(m => (string)m["key"]!);
        Assert.False(missing.ContainsKey("v.hi"));
        Assert.Equal(new[] { "de_AT" }, ((JsonArray)missing["v.b"]["locales"]!).Select(x => (string)x!));
        Assert.Equal("a", (string)missing["v.a"]["option"]!);
        Assert.Equal("player", (string)missing["v.a"]["speaker"]!);
        Assert.Equal("npc", (string)missing["v.p"]["speaker"]!);
        Assert.Equal(3, (int)r["counts"]!["de_AT"]!);
    }

    [Fact]
    public void MissingVoice_honours_pattern_and_fallback()
    {
        var host = Host(Ws(), "res://a/en/v.hi.ogg");
        var r = McpKit.Ok(host, "dialog_missing_voice", "{\"locales\":[\"fr\"],\"pattern\":\"res://a/{locale}/{key}\",\"fallback_locale\":\"en\",\"dialog_id\":\"v\"}");
        Assert.DoesNotContain(((JsonArray)r["missing"]!).Cast<JsonObject>(), m => (string)m["key"]! == "v.hi");
    }

    [Fact]
    public void MissingVoice_errors()
    {
        var host = Host(Ws());
        Assert.Contains("locales", McpKit.Fail(host, "dialog_missing_voice", "{\"locales\":[]}"));
        Assert.Contains("nope", McpKit.Fail(host, "dialog_missing_voice", "{\"locales\":[\"en\"],\"dialog_id\":\"nope\"}"));
        var noFiles = McpKit.Host(Ws());
        Assert.Contains("project files", McpKit.Fail(noFiles, "dialog_missing_voice", "{\"locales\":[\"en\"]}"));
    }

    [Fact]
    public void ExportVoiceScript_uses_translations_and_paths()
    {
        var ws = Ws();
        ws.WriteFile("i18n/dialog.csv", "keys,en,de\nv.hi,Hello,Hallo\n");
        var host = Host(ws, "res://voice/de/v.hi.ogg");
        var r = McpKit.Ok(host, "dialog_export_voice_script", "{\"locale\":\"de\",\"dialog_id\":\"v\"}");
        Assert.True((bool)r["translated"]!);
        var lines = ((string)r["csv"]!).TrimEnd('\n').Split('\n');
        Assert.Equal("key,speaker,graph,node,option,text,voice_path", lines[0]);
        Assert.Equal("v.hi,npc,v,hi,,Hallo,res://voice/de/v.hi.ogg", lines[1]);
        Assert.Equal("v.b,player,v,ask,b,No,res://custom/de/b.ogg", lines[4]);
    }

    [Fact]
    public void ExportVoiceScript_without_csv_or_project_files_uses_authored_text()
    {
        var r = McpKit.Ok(McpKit.Host(Ws()), "dialog_export_voice_script", "{\"locale\":\"en\",\"dialog_id\":\"v\",\"pattern\":\"res://x/{key}.ogg\"}");
        Assert.False((bool)r["translated"]!);
        Assert.Contains("v.hi,npc,v,hi,,Hello,res://x/v.hi.ogg", (string)r["csv"]!);
    }

    [Fact]
    public void GraphEdit_tools_accept_voice_fields()
    {
        var ws = Ws();
        var host = Host(ws);
        McpKit.Ok(host, "dialog_update_node", "{\"graph\":\"v\",\"node\":{\"id\":\"hi\",\"voice\":\"res://a.ogg\"}}");
        McpKit.Ok(host, "dialog_update_node", "{\"graph\":\"v\",\"node\":{\"id\":\"ask\",\"prompt_voice\":\"res://p.ogg\"}}");
        McpKit.Ok(host, "dialog_update_option", "{\"graph\":\"v\",\"choice\":\"ask\",\"option\":{\"id\":\"a\",\"voice\":\"res://o.ogg\"}}");
        McpKit.Ok(host, "dialog_add_option", "{\"graph\":\"v\",\"choice\":\"ask\",\"option\":{\"id\":\"c\",\"text\":\"Maybe\",\"voice\":\"res://c.ogg\"}}");
        var g = McpKit.ReadGraph(ws, "v");
        Assert.Equal("res://a.ogg", ((LineNode)g.FindNode("hi")!).Voice);
        var choice = (ChoiceNode)g.FindNode("ask")!;
        Assert.Equal("res://p.ogg", choice.PromptVoice);
        Assert.Equal("res://o.ogg", choice.Options.Single(o => o.Id == "a").Voice);
        Assert.Equal("res://c.ogg", choice.Options.Single(o => o.Id == "c").Voice);
        McpKit.Ok(host, "dialog_update_node", "{\"graph\":\"v\",\"node\":{\"id\":\"hi\",\"voice\":null}}");
        Assert.Null(((LineNode)McpKit.ReadGraph(ws, "v").FindNode("hi")!).Voice);
    }

    [Fact]
    public void Sim_steps_carry_voice_and_refresh_reflects_state()
    {
        var host = Host(Ws(), "res://voice/en/v.hi.ogg", "res://voice/en/v.p.ogg", "res://voice/en/v.a.ogg");
        var line = (JsonObject)McpKit.Ok(host, "dialog_sim_start", "{\"graph\":\"v\"}")["step"]!;
        Assert.Equal("res://voice/en/v.hi.ogg", (string)line["voice"]!);
        var choice = (JsonObject)McpKit.Ok(host, "dialog_sim_advance")["step"]!;
        Assert.Equal("res://voice/en/v.p.ogg", (string)choice["prompt_voice"]!);
        var options = ((JsonArray)choice["options"]!).Cast<JsonObject>().ToList();
        Assert.Single(options);
        Assert.Equal("b", (string)options[0]["id"]!);
        Assert.False(options[0].ContainsKey("voice"));

        McpKit.Ok(host, "dialog_sim_set_context", "{\"variables\":[{\"scope\":\"global\",\"name\":\"f\",\"value\":true}]}");
        var refreshed = (JsonObject)McpKit.Ok(host, "dialog_sim_refresh")["step"]!;
        var ids = ((JsonArray)refreshed["options"]!).Select(o => (string)o!["id"]!).ToList();
        Assert.Equal(new[] { "a", "b" }, ids);
        Assert.Equal("res://voice/en/v.a.ogg", (string)((JsonArray)refreshed["options"]!)[0]!["voice"]!);
    }

    [Fact]
    public void Sim_refresh_before_start_fails()
    {
        Assert.Contains("sim_start", McpKit.Fail(Host(Ws()), "dialog_sim_refresh"));
    }

    [Fact]
    public void Sim_without_project_files_has_no_voice()
    {
        var step = (JsonObject)McpKit.Ok(McpKit.Host(Ws()), "dialog_sim_start", "{\"graph\":\"v\"}")["step"]!;
        Assert.False(step.ContainsKey("voice"));
    }

    [Fact]
    public void FileSystemProjectFiles_maps_res_and_blocks_traversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "dk-proj-" + System.Guid.NewGuid().ToString("N"));
        var sub = Path.Combine(root, "game");
        Directory.CreateDirectory(Path.Combine(sub, "voice", "en"));
        File.WriteAllText(Path.Combine(sub, "voice", "en", "a.ogg"), "x");
        File.WriteAllText(Path.Combine(root, "secret.ogg"), "x");
        try
        {
            var files = new FileSystemProjectFiles(sub);
            Assert.True(files.Exists("res://voice/en/a.ogg"));
            Assert.False(files.Exists("res://voice/en/missing.ogg"));
            Assert.False(files.Exists("res://voice/en"));
            Assert.False(files.Exists("res://../secret.ogg"));
            Assert.False(files.Exists("res://voice/../../secret.ogg"));
            Assert.False(files.Exists("res://voice\\en\\a.ogg"));
            Assert.False(files.Exists("res://C:/Windows/win.ini"));
            Assert.False(files.Exists("res:///voice/en/a.ogg"));
            Assert.False(files.Exists("voice/en/a.ogg"));
            Assert.False(files.Exists(Path.Combine(sub, "voice", "en", "a.ogg")));
            Assert.False(files.Exists(""));
        }
        finally { Directory.Delete(root, true); }
    }
}
