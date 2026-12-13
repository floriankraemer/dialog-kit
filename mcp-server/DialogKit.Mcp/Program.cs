using System;
using System.IO;
using System.Linq;
using System.Text;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.Mcp;

namespace DialogKit.McpServer;

/// <summary>
/// Stdio MCP server for DialogKit. Environment: DIALOGKIT_MCP_PORT (forward to the editor bridge) or DIALOGKIT_CONTENT_DIR
/// (work on a content folder), DIALOGKIT_EXTENSIONS (local mode only: assembly paths separated by ';' or the platform path separator;
/// only paths the user configured here are loaded, never paths from tool arguments), DIALOGKIT_AI_PROVIDER and its settings. Stdout carries protocol messages only; logs go to stderr.
/// </summary>
internal static class Program
{
    private const string PortVariable = "DIALOGKIT_MCP_PORT";
    private const string ContentVariable = "DIALOGKIT_CONTENT_DIR";
    private const string ExtensionsVariable = "DIALOGKIT_EXTENSIONS";

    private static int Main()
    {
        IMcpBackend backend;
        string mode;
        try
        {
            if (Environment.GetEnvironmentVariable(PortVariable) is { Length: > 0 } portText)
            {
                if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
                    return Fail($"{PortVariable} must be a port number between 1 and 65535, got '{portText}'.");
                backend = new BridgeBackend(new BridgeClient(port), port);
                mode = $"forwarding to the editor bridge on {BridgeClient.Host}:{port}";
            }
            else
            {
                if (Environment.GetEnvironmentVariable(ContentVariable) is not { Length: > 0 } dir)
                    return Fail($"Set {ContentVariable} to the folder with your dialog content, or set {PortVariable} to use a running editor.");
                backend = CreateLocalBackend(dir);
                mode = $"working on {Path.GetFullPath(dir)}";
            }
        }
        catch (Exception e)
        {
            return Fail("Cannot start: " + e.Message);
        }

        Console.Error.WriteLine($"dialogkit MCP server: {mode}");
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        new McpStdioServer(input, output, backend).Run();
        return 0;
    }

    private static LocalBackend CreateLocalBackend(string contentDir)
    {
        var loaded = ExtensionLoader.FromAssemblyFiles(ParsePaths(Environment.GetEnvironmentVariable(ExtensionsVariable)));
        var registry = DialogExtensionRegistry.CreateWith(loaded.Extensions, out var registryErrors);
        foreach (var error in loaded.Errors.Concat(registryErrors)) Console.Error.WriteLine("dialogkit MCP server: extension: " + error);
        var host = new DialogToolHost(
            new DialogToolContext
            {
                Workspace = new FileSystemWorkspace(contentDir),
                Registry = registry,
                Ai = AiProviderFactory.FromEnvironment(),
            },
            contributors: loaded.Extensions.OfType<IDialogMcpToolContributor>());
        return new LocalBackend(host);
    }

    /// <summary>Splits a path list on ';' and the platform path separator; blank entries are dropped.</summary>
    internal static string[] ParsePaths(string? value) =>
        (value ?? "").Split(new[] { ';', Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int Fail(string message)
    {
        Console.Error.WriteLine("dialogkit MCP server: " + message);
        return 2;
    }
}
