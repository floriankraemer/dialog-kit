using System;
using System.IO;
using DialogKit.Core;
using DialogKit.Mcp;
using DialogKit.Serialization;
using Xunit;

namespace DialogKit.Tests.Mcp;

public sealed class WorkspaceHardeningTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "dk-wsh-" + Guid.NewGuid().ToString("N"));
    private string Root => Path.Combine(_base, "root");
    private string Outside => Path.Combine(_base, "outside");

    public WorkspaceHardeningTests()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Outside);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(Path.Combine(Root, "link"))) Directory.Delete(Path.Combine(Root, "link")); } catch { }
        Directory.Delete(_base, true);
    }

    private bool TryLink()
    {
        var link = Path.Combine(Root, "link");
        try
        {
            Directory.CreateSymbolicLink(link, Outside);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            if (!OperatingSystem.IsWindows()) return false;
        }
        // Windows without symlink privilege: a junction needs none.
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{Outside}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            p.WaitForExit();
            return Directory.Exists(link);
        }
        catch (Exception)
        {
            return false;
        }
    }

    [Fact]
    public void SymlinkedDirectory_IsRejectedForReadAndWrite()
    {
        if (!TryLink()) return; // links not permitted on this machine
        File.WriteAllText(Path.Combine(Outside, "x.dialog.json"), "{}");
        File.WriteAllText(Path.Combine(Outside, "data.json"), "{}");
        var ws = new FileSystemWorkspace(Root);
        Assert.Throws<DialogException>(() => ws.WriteFile("link/new.json", "{}"));
        Assert.Throws<DialogException>(() => ws.ReadFile("link/data.json"));
        Assert.Null(ws.Read(ContentKind.Graph, "x")); // links are not even enumerated
        Assert.False(File.Exists(Path.Combine(Outside, "new.json")));
    }

    [Fact]
    public void OversizeFiles_AreRejected()
    {
        var big = new string(' ', (int)ContentFileNames.MaxFileBytes + 1);
        File.WriteAllText(Path.Combine(Root, "big.dialog.json"), big);
        File.WriteAllText(Path.Combine(Root, "big.json"), big);
        var ws = new FileSystemWorkspace(Root);
        Assert.Throws<DialogException>(() => ws.Read(ContentKind.Graph, "big"));
        Assert.Throws<DialogException>(() => ws.ReadFile("big.json"));
    }

    [Fact]
    public void WorkspaceLoad_ReportsOversizeAsIssueInsteadOfThrowing()
    {
        File.WriteAllText(Path.Combine(Root, "big.character.json"), new string(' ', (int)ContentFileNames.MaxFileBytes + 1));
        var result = WorkspaceContent.Load(new FileSystemWorkspace(Root), new DialogJsonSerializer());
        Assert.Contains(result.Issues, i => i.Message.Contains("big.character.json"));
    }
}
