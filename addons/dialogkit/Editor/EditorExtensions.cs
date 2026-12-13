#if TOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DialogKit.Core;
using DialogKit.Mcp;
using Godot;

namespace DialogKit.Editor;

/// <summary>The registry built from the configured extensions, the MCP tool contributors among them, and load problems.</summary>
public sealed record EditorExtensions(
    DialogExtensionRegistry Registry,
    IReadOnlyList<IDialogMcpToolContributor> Contributors,
    IReadOnlyList<string> Errors)
{
    /// <summary>Project setting (PackedStringArray) with the type names of the game's <see cref="IDialogExtension"/> classes.</summary>
    public const string Setting = "dialogkit/extensions";

    /// <summary>The type names in the project setting (empty when unset).</summary>
    public static string[] ReadSetting() => ProjectSettings.GetSetting(Setting, Array.Empty<string>()).AsStringArray();

    /// <summary>Builds from the project setting.</summary>
    public static EditorExtensions FromProjectSettings() => Build(ReadSetting());

    /// <summary>
    /// Resolves <paramref name="typeNames"/> against the plugin's own assembly (the game's assembly) first, then every loaded
    /// assembly, and builds one registry with the built-ins plus the extensions. Never throws for a bad entry.
    /// </summary>
    public static EditorExtensions Build(IEnumerable<string> typeNames)
    {
        var assemblies = new List<Assembly> { typeof(EditorExtensions).Assembly };
        assemblies.AddRange(AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a != assemblies[0]));
        var loaded = ExtensionLoader.FromTypeNames(typeNames, assemblies);
        var registry = DialogExtensionRegistry.CreateWith(loaded.Extensions, out var registryErrors);
        return new EditorExtensions(
            registry,
            loaded.Extensions.OfType<IDialogMcpToolContributor>().ToList(),
            loaded.Errors.Concat(registryErrors).ToList());
    }
}
#endif
