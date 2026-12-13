using System;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Mcp;
using Godot;

namespace DialogKit.GodotTests;

/// <summary>
/// Scene script for <c>bridge_host.tscn</c>, used by <c>mcp-server/smoke-bridge.ps1</c>: serves the tools over the content
/// folder named by DIALOGKIT_CONTENT_DIR on 127.0.0.1:DIALOGKIT_MCP_PORT, like an editor bridge without the editor.
/// It quits after DIALOGKIT_HOST_SECONDS (default 120) so a forgotten process ends by itself.
/// </summary>
public partial class BridgeHost : Node
{
    private LineBridgeServer? _server;
    private DialogToolHost? _host;
    private double _left = 120;

    public override void _Ready()
    {
        var port = BridgePort.Resolve();
        var dir = System.Environment.GetEnvironmentVariable("DIALOGKIT_CONTENT_DIR");
        if (port == BridgePort.Off || string.IsNullOrEmpty(dir))
        {
            GD.PushError("bridge_host needs DIALOGKIT_MCP_PORT and DIALOGKIT_CONTENT_DIR.");
            GetTree().Quit(2);
            return;
        }
        if (double.TryParse(System.Environment.GetEnvironmentVariable("DIALOGKIT_HOST_SECONDS"), out var seconds) && seconds > 0) _left = seconds;
        _host = new DialogToolHost(new DialogToolContext
        {
            Workspace = new FileSystemWorkspace(dir),
            Registry = DialogExtensionRegistry.CreateWithBuiltins(),
        });
        var dispatcher = new BridgeDispatcher(_host);
        _server = new LineBridgeServer(dispatcher.HandleLine);
        if (!_server.Start(port)) { GD.PushError($"Port {port} is busy."); GetTree().Quit(3); return; }
        GD.Print($"DialogKit MCP bridge listening on {LineBridgeServer.Host}:{port}");
    }

    public override void _Process(double delta)
    {
        _server?.Poll();
        _left -= delta;
        if (_left <= 0) GetTree().Quit();
    }

    public override void _ExitTree()
    {
        _server?.Dispose();
        _host?.Dispose();
    }
}
