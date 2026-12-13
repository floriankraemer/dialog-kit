using System;
using System.IO;
using System.Linq;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public sealed class WorkspaceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dk-ws-" + Guid.NewGuid().ToString("N"));

    public WorkspaceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    public static TheoryData<string> Kinds() => new() { "memory", "disk" };

    private IDialogWorkspace Make(string which) => which == "memory" ? new InMemoryWorkspace() : new FileSystemWorkspace(_dir);

    [Theory, MemberData(nameof(Kinds))]
    public void WriteReadListDelete(string which)
    {
        var ws = Make(which);
        Assert.Null(ws.Read(ContentKind.Character, "a"));
        ws.Write(ContentKind.Character, "a", "{\"id\":\"a\"}");
        ws.Write(ContentKind.Character, "b", "{}");
        ws.Write(ContentKind.Graph, "a", "{}");
        Assert.Equal("{\"id\":\"a\"}", ws.Read(ContentKind.Character, "a"));
        Assert.Equal(new[] { "a", "b" }, ws.List(ContentKind.Character).OrderBy(x => x));
        Assert.Equal(new[] { "a" }, ws.List(ContentKind.Graph));
        Assert.Empty(ws.List(ContentKind.Faction));
        Assert.True(ws.Delete(ContentKind.Character, "a"));
        Assert.False(ws.Delete(ContentKind.Character, "a"));
        Assert.Null(ws.Read(ContentKind.Character, "a"));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void OverwriteReplacesContent(string which)
    {
        var ws = Make(which);
        ws.Write(ContentKind.Faction, "f", "one");
        ws.Write(ContentKind.Faction, "f", "two");
        Assert.Equal("two", ws.Read(ContentKind.Faction, "f"));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void RejectsUnsafeIds(string which)
    {
        var ws = Make(which);
        foreach (var bad in new[] { "../x", "..", "a/b", "a\\b", "C:\\x", "/abs", "", ".hidden", "UP", "a b", new string('a', 65) })
        {
            Assert.Throws<DialogException>(() => ws.Write(ContentKind.Graph, bad, "{}"));
            Assert.Throws<DialogException>(() => ws.Read(ContentKind.Graph, bad));
            Assert.Throws<DialogException>(() => ws.Delete(ContentKind.Graph, bad));
        }
    }

    [Theory, MemberData(nameof(Kinds))]
    public void FilesRoundTripAndMissingIsNull(string which)
    {
        var ws = Make(which);
        Assert.Null(ws.ReadFile("i18n/dialog.csv"));
        ws.WriteFile("i18n/dialog.csv", "keys,en\n");
        ws.WriteFile("notes.json", "{}");
        Assert.Equal("keys,en\n", ws.ReadFile("i18n/dialog.csv"));
        Assert.Equal("{}", ws.ReadFile("notes.json"));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void RejectsUnsafeFilePaths(string which)
    {
        var ws = Make(which);
        var bad = new[]
        {
            "../x.csv", "i18n/../../x.csv", "/etc/x.csv", "C:/x.csv", "C:\\x.csv", "\\x.csv", "i18n\\dialog.csv", "",
            "x.exe", "x.cs", "x", "i18n/", "a/./b.csv", "//x.csv", "i18n//x.csv", ".csv.hidden",
        };
        foreach (var path in bad)
        {
            Assert.Throws<DialogException>(() => ws.WriteFile(path, "x"));
            Assert.Throws<DialogException>(() => ws.ReadFile(path));
        }
    }

    [Fact]
    public void DiskWritesLeaveNoTempFilesAndStayInsideRoot()
    {
        var ws = new FileSystemWorkspace(_dir);
        ws.Write(ContentKind.Graph, "g", "{}");
        ws.WriteFile("i18n/d.csv", "x");
        var files = Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_dir, f).Replace('\\', '/')).OrderBy(x => x).ToList();
        Assert.Equal(new[] { "g.dialog.json", "i18n/d.csv" }, files);
    }

    [Fact]
    public void DiskUsesContentFileNames()
    {
        var ws = new FileSystemWorkspace(_dir);
        ws.Write(ContentKind.Character, "c", "{}");
        ws.Write(ContentKind.Faction, "f", "{}");
        Assert.True(File.Exists(Path.Combine(_dir, "c.character.json")));
        Assert.True(File.Exists(Path.Combine(_dir, "f.faction.json")));
    }

    [Fact]
    public void DiskFindsContentInSubFoldersAndRewritesInPlace()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "npcs"));
        File.WriteAllText(Path.Combine(_dir, "npcs", "x.character.json"), "old");
        var ws = new FileSystemWorkspace(_dir);
        Assert.Contains("x", ws.List(ContentKind.Character));
        Assert.Equal("old", ws.Read(ContentKind.Character, "x"));
        ws.Write(ContentKind.Character, "x", "new");
        Assert.Equal("new", File.ReadAllText(Path.Combine(_dir, "npcs", "x.character.json")));
        Assert.False(File.Exists(Path.Combine(_dir, "x.character.json")));
    }

    [Fact]
    public void DiskCreatesMissingRootOnWrite()
    {
        var root = Path.Combine(_dir, "new", "root");
        var ws = new FileSystemWorkspace(root);
        Assert.Empty(ws.List(ContentKind.Graph));
        ws.Write(ContentKind.Graph, "g", "{}");
        Assert.True(File.Exists(Path.Combine(root, "g.dialog.json")));
    }

    [Fact]
    public void LoadsDatabaseAndReportsBrokenFiles()
    {
        var ws = McpKit.Workspace();
        ws.Write(ContentKind.Graph, "broken", "{ not json");
        var load = WorkspaceContent.Load(ws, new DialogJsonSerializer());
        Assert.NotNull(load.Database.GetGraph("g1"));
        Assert.NotNull(load.Database.GetCharacter("npc"));
        Assert.NotNull(load.Database.GetFaction("town"));
        Assert.Contains(load.Issues, i => i.Code == DialogContentLoader.ParseErrorCode);
    }
}
