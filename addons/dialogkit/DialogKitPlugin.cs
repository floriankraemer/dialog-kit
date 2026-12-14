#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using DialogKit.Ai;
using DialogKit.Core;
using DialogKit.GodotAdapters;
using DialogKit.Mcp;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Editor entry point. Adds the "Dialog" main screen dock (see <see cref="DialogEditorPanel"/>), the project setting
/// <c>dialogkit/content_root</c> (default <c>res://dialog</c>) that tells it where the content files live, the project setting
/// <c>dialogkit/voice_pattern</c> and <c>dialogkit/voice_fallback_locale</c> (voice file lookup, see <see cref="GodotVoice"/>), the project setting
/// <c>dialogkit/extensions</c> (type names of the game's <c>IDialogExtension</c> classes, default none) and, when a
/// port is configured, the editor MCP bridge.
/// </summary>
/// <remarks>
/// The bridge is off by default. It starts when the environment variable <c>DIALOGKIT_MCP_PORT</c> or the project
/// setting <c>dialogkit/mcp_port</c> holds a port from 1 to 65535 (the variable wins). It listens on 127.0.0.1 only.
/// </remarks>
[Tool]
public partial class DialogKitPlugin : EditorPlugin
{
    /// <summary>Project setting holding the content folder.</summary>
    public const string ContentRootSetting = "dialogkit/content_root";

    /// <summary>Content folder used when the setting is not changed.</summary>
    public const string DefaultContentRoot = "res://dialog";

    /// <summary>Project setting holding the editor bridge port (0 = off).</summary>
    public const string McpPortSetting = "dialogkit/mcp_port";

    /// <summary>Project setting (PackedStringArray) naming the game's <c>IDialogExtension</c> types the editor should load.</summary>
    public const string ExtensionsSetting = EditorExtensions.Setting;

    private DialogEditorPanel? _panel;
    private EditorDock? _dock;
    private LineBridgeServer? _bridge;
    private DialogToolHost? _host;
    private BridgeDispatcher? _dispatcher;
    private IHandlerRegistry? _registry;
    private EditorExtensions? _extensions;
    private string[] _extensionNames = Array.Empty<string>();
    private readonly HashSet<string> _warned = new();
    private GodotWorkspace? _workspace;

    /// <summary>The live editor panel while the plugin is enabled.</summary>
    public DialogEditorPanel? Panel => _panel;

    /// <summary>The port the editor bridge listens on, or 0 when it is off.</summary>
    public int BridgePortInUse => _bridge?.Port ?? 0;

    /// <summary>Adds the plugin's project settings when they are missing.</summary>
    public static void RegisterSettings()
    {
        Register(ContentRootSetting, DefaultContentRoot, Variant.Type.String, PropertyHint.Dir, "");
        Register(McpPortSetting, 0, Variant.Type.Int, PropertyHint.Range, "0,65535,1");
        Register(GodotVoice.PatternSetting, ConventionVoiceResolver.DefaultPattern, Variant.Type.String, PropertyHint.None, "");
        Register(GodotVoice.FallbackLocaleSetting, "", Variant.Type.String, PropertyHint.None, "");
        Register(ExtensionsSetting, Array.Empty<string>(), Variant.Type.PackedStringArray, PropertyHint.None, "");
    }

    /// <summary>The bridge port: the environment variable if valid, else the project setting, else 0 (off).</summary>
    public static int ResolveBridgePort()
    {
        var port = BridgePort.Resolve();
        if (port != BridgePort.Off) return port;
        var setting = ProjectSettings.GetSetting(McpPortSetting, 0).AsInt32();
        return setting is >= 1 and <= 65535 ? setting : BridgePort.Off;
    }

    /// <inheritdoc />
    public override void _EnterTree()
    {
        RegisterSettings();
        _panel = new DialogEditorPanel();
        _panel.ContentRootChanged += OnContentRootChanged;
        ProjectSettings.SettingsChanged += OnSettingsChanged;
        Connect(_panel);
        _dock = new EditorDock
        {
            Name = "DialogDock",
            Title = "Dialog",
            DefaultSlot = EditorDock.DockSlot.MainScreen,
            DockIcon = EditorInterface.Singleton.GetEditorTheme().GetIcon("GraphEdit", "EditorIcons"),
        };
        _dock.AddChild(_panel);
        AddDock(_dock);
        StartBridge(ResolveBridgePort());
        EditorScreenshotHook.StartIfRequested(this, _panel, _dock);
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        ProjectSettings.SettingsChanged -= OnSettingsChanged;
        StopBridge();
        if (_dock is not null)
        {
            RemoveDock(_dock);
            _dock.QueueFree();
            _dock = null;
        }
        if (_panel is null) return;
        _panel.ContentRootChanged -= OnContentRootChanged;
        _panel = null; // freed with the dock
    }

    /// <inheritdoc />
    public override void _Process(double delta) => _bridge?.Poll();

    /// <inheritdoc />
    public override string _GetPluginName() => "Dialog";

    private static void Register(string name, Variant defaultValue, Variant.Type type, PropertyHint hint, string hintString)
    {
        if (!ProjectSettings.HasSetting(name)) ProjectSettings.SetSetting(name, defaultValue);
        ProjectSettings.SetInitialValue(name, defaultValue);
        ProjectSettings.AddPropertyInfo(new Godot.Collections.Dictionary
        {
            ["name"] = name,
            ["type"] = (int)type,
            ["hint"] = (int)hint,
            ["hint_string"] = hintString,
        });
    }

    private static string ContentRoot() => ProjectSettings.GetSetting(ContentRootSetting, DefaultContentRoot).AsString();

    private void Connect(DialogEditorPanel panel)
    {
        var workspace = new GodotWorkspace(ContentRoot());
        var extensions = LoadExtensions();
        var registry = extensions.Registry;
        panel.Initialize(workspace, registry);
        _registry = registry;
        _extensions = extensions;
        _workspace = workspace;
    }


    private void StartBridge(int port)
    {
        if (port == BridgePort.Off || _panel is null) return;
        RebuildHost();
        _bridge = new LineBridgeServer(line => _dispatcher?.HandleLine(line) ?? "{\"id\":null,\"ok\":false,\"error\":\"Bridge not ready.\"}");
        if (_bridge.Start(port))
        {
            GD.Print($"DialogKit MCP bridge listening on {LineBridgeServer.Host}:{port}");
            return;
        }
        GD.PushWarning($"DialogKit MCP bridge could not listen on {LineBridgeServer.Host}:{port} (port busy?). The bridge stays off.");
        _bridge.Dispose();
        _bridge = null;
        _host?.Dispose();
        _host = null;
        _dispatcher = null;
    }

    private void RebuildHost()
    {
        if (_panel is null || _workspace is null || _registry is null) return;
        _host?.Dispose();
        _host = EditorBridgeHost.Create(_panel, _workspace, _registry, AiProviderFactory.FromEnvironment(), _extensions?.Contributors);
        _dispatcher = new BridgeDispatcher(_host);
    }

    private void StopBridge()
    {
        _bridge?.Dispose();
        _bridge = null;
        _host?.Dispose();
        _host = null;
        _dispatcher = null;
    }

    private EditorExtensions LoadExtensions()
    {
        _extensionNames = EditorExtensions.ReadSetting();
        var extensions = EditorExtensions.Build(_extensionNames);
        foreach (var error in extensions.Errors)
            if (_warned.Add(error)) GD.PushWarning($"DialogKit extension: {error}");
        return extensions;
    }

    private void OnSettingsChanged()
    {
        if (_panel is null || EditorExtensions.ReadSetting().SequenceEqual(_extensionNames)) return;
        Connect(_panel);
        if (_bridge is not null) RebuildHost();
    }

    private void OnContentRootChanged(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || _panel is null) return;
        ProjectSettings.SetSetting(ContentRootSetting, root);
        ProjectSettings.Save();
        Connect(_panel);
        if (_bridge is not null) RebuildHost();
    }
}
#endif
