using System;
using System.IO;
using System.Text;
using DialogKit.Ai;
using DialogKit.Mcp;

namespace DialogKit.McpServer;

/// <summary>
/// Stdio MCP server for DialogKit. Environment: DIALOGKIT_MCP_PORT (forward to the editor bridge) or DIALOGKIT_CONTENT_DIR
/// (work on a content folder), DIALOGKIT_AI_PROVIDER and its settings. Stdout carries protocol messages only; logs go to stderr.
/// </summary>
internal static class Program
{
    private const string PortVariable = "DIALOGKIT_MCP_PORT";
    private const string ContentVariable = "DIALOGKIT_CONTENT_DIR";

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
                backend = new LocalBackend(new FileSystemWorkspace(dir), AiProviderFactory.FromEnvironment());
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

    private static int Fail(string message)
    {
        Console.Error.WriteLine("dialogkit MCP server: " + message);
        return 2;
    }
}
