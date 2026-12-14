using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Core;
using DialogKit.Mcp;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Lets an MCP client look into a running game. Add it to a scene and call <see cref="Initialize"/>. In debug builds,
/// when a port is configured, it listens on 127.0.0.1 and serves the content, simulation and validation tools (when a
/// workspace is given) plus <c>dialog_runtime_sessions</c> and <c>dialog_runtime_choose</c>. Editor tools are not
/// available. In release builds it does nothing. It is off unless <see cref="Port"/> or the environment variable
/// <c>DIALOGKIT_MCP_PORT</c> names a port.
/// </summary>
[GlobalClass]
public partial class DialogMcpRuntimeBridge : Node
{
    private LineBridgeServer? _server;
    private DialogToolHost? _host;
    private BridgeDispatcher? _dispatcher;

    /// <summary>Test seam: tells whether this is a debug build.</summary>
    internal static Func<bool> IsDebugBuild { get; set; } = OS.IsDebugBuild;

    /// <summary>Port to listen on. 0 means: use <see cref="BridgePort.Resolve()"/> (environment variable), which is off when unset.</summary>
    [Export(PropertyHint.Range, "0,65535,1")] public int Port { get; set; }

    /// <summary>True while the bridge listens.</summary>
    public bool IsActive => _server?.IsListening ?? false;

    /// <summary>The port in use, or 0.</summary>
    public int ActivePort => _server?.Port ?? 0;

    /// <summary>
    /// Connects the bridge to a running game. Starts listening when this is a debug build and a port resolves.
    /// Calling it again restarts the bridge with the new objects.
    /// </summary>
    /// <param name="engine">The game's dialog engine; its registry is used for validation and simulation.</param>
    /// <param name="workspace">Authored content for the content tools, or null for none (an empty in-memory workspace).</param>
    /// <param name="ai">Provider for AI tools, or null.</param>
    /// <param name="contributors">Extensions that also implement <see cref="IDialogMcpToolContributor"/>; their tools are added to the bridge. Null for none.</param>
    public void Initialize(IDialogEngine engine, IDialogWorkspace? workspace = null, IDialogAiProvider? ai = null,
        IEnumerable<IDialogMcpToolContributor>? contributors = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        Shutdown();
        if (!IsDebugBuild()) return;
        var port = Port == 0 ? BridgePort.Resolve() : BridgePort.Parse(Port.ToString());
        if (port == BridgePort.Off) return;

        _host = new DialogToolHost(
            new DialogToolContext { Workspace = workspace ?? new InMemoryWorkspace(), Registry = engine.Services.Registry, Ai = ai, ProjectFiles = new GodotProjectFiles() },
            contributors: new IDialogMcpToolContributor[] { new DialogRuntimeTools(Runners) }.Concat(contributors ?? Array.Empty<IDialogMcpToolContributor>()));
        _dispatcher = new BridgeDispatcher(_host);
        var server = new LineBridgeServer(line => _dispatcher.HandleLine(line));
        if (!server.Start(port))
        {
            GD.PushWarning($"DialogKit runtime bridge could not listen on {LineBridgeServer.Host}:{port} (port busy?). The bridge stays off.");
            Shutdown();
            return;
        }
        _server = server;
        GD.Print($"DialogKit MCP bridge listening on {LineBridgeServer.Host}:{port}");
    }

    /// <inheritdoc />
    public override void _Process(double delta) => _server?.Poll();

    /// <inheritdoc />
    public override void _ExitTree() => Shutdown();

    private IEnumerable<DialogRunner> Runners() =>
        IsInsideTree() ? GetTree().GetNodesInGroup(DialogRunner.GroupName).OfType<DialogRunner>() : Enumerable.Empty<DialogRunner>();

    private void Shutdown()
    {
        _server?.Dispose();
        _server = null;
        _host?.Dispose();
        _host = null;
        _dispatcher = null;
    }
}
