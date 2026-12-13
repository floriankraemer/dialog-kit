#if TOOLS
using DialogKit.Core;
using DialogKit.GodotAdapters;
using Godot;

namespace DialogKit.Editor;

/// <summary>
/// Editor entry point. Adds the "Dialog" main screen (see <see cref="DialogEditorPanel"/>) and the project setting
/// <c>dialogkit/content_root</c> (default <c>res://dialog</c>) that tells it where the content files live.
/// </summary>
[Tool]
public partial class DialogKitPlugin : EditorPlugin
{
    /// <summary>Project setting holding the content folder.</summary>
    public const string ContentRootSetting = "dialogkit/content_root";

    /// <summary>Content folder used when the setting is not changed.</summary>
    public const string DefaultContentRoot = "res://dialog";

    private DialogEditorPanel? _panel;

    /// <summary>The live editor panel while the plugin is enabled.</summary>
    public DialogEditorPanel? Panel => _panel;

    /// <summary>Adds the content root setting to the project settings when it is missing.</summary>
    public static void RegisterSettings()
    {
        if (!ProjectSettings.HasSetting(ContentRootSetting)) ProjectSettings.SetSetting(ContentRootSetting, DefaultContentRoot);
        ProjectSettings.SetInitialValue(ContentRootSetting, DefaultContentRoot);
        ProjectSettings.AddPropertyInfo(new Godot.Collections.Dictionary
        {
            ["name"] = ContentRootSetting,
            ["type"] = (int)Variant.Type.String,
            ["hint"] = (int)PropertyHint.Dir,
            ["hint_string"] = "",
        });
    }

    /// <inheritdoc />
    public override void _EnterTree()
    {
        RegisterSettings();
        _panel = new DialogEditorPanel();
        _panel.ContentRootChanged += OnContentRootChanged;
        Connect(_panel);
        EditorInterface.Singleton.GetEditorMainScreen().AddChild(_panel);
        _MakeVisible(false);
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        if (_panel is null) return;
        _panel.ContentRootChanged -= OnContentRootChanged;
        _panel.GetParent()?.RemoveChild(_panel);
        _panel.QueueFree();
        _panel = null;
    }

    /// <inheritdoc />
    public override bool _HasMainScreen() => true;

    /// <inheritdoc />
    public override string _GetPluginName() => "Dialog";

    /// <inheritdoc />
    public override Texture2D? _GetPluginIcon() =>
        EditorInterface.Singleton.GetEditorTheme().GetIcon("GraphEdit", "EditorIcons");

    /// <inheritdoc />
    public override void _MakeVisible(bool visible)
    {
        if (_panel is not null) _panel.Visible = visible;
    }

    private static string ContentRoot() => ProjectSettings.GetSetting(ContentRootSetting, DefaultContentRoot).AsString();

    private static void Connect(DialogEditorPanel panel) =>
        panel.Initialize(new GodotWorkspace(ContentRoot()), DialogExtensionRegistry.CreateWithBuiltins());

    private void OnContentRootChanged(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || _panel is null) return;
        ProjectSettings.SetSetting(ContentRootSetting, root);
        ProjectSettings.Save();
        Connect(_panel);
    }
}
#endif
