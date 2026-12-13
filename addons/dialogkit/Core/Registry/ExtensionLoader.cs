using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace DialogKit.Core;

/// <summary>Extensions that could be created plus one message per entry that could not.</summary>
public sealed record ExtensionLoadResult(IReadOnlyList<IDialogExtension> Extensions, IReadOnlyList<string> Errors);

/// <summary>
/// Creates <see cref="IDialogExtension"/> instances from configuration (type names or assembly files) so hosts that cannot
/// reference the game's code at compile time, such as the editor plugin and the stdio MCP server, can still know custom
/// handlers. A bad entry never throws; it adds a message to <see cref="ExtensionLoadResult.Errors"/>.
/// </summary>
/// <remarks>
/// Loading an assembly runs its code. Only pass paths that the user configured, never paths taken from tool arguments
/// or content files.
/// </remarks>
public static class ExtensionLoader
{
    /// <summary>
    /// Resolves each name (full name or assembly-qualified name) to a public, non-abstract class that implements
    /// <see cref="IDialogExtension"/> and has a public parameterless constructor, and creates it.
    /// Blank names are ignored. Full names are searched in <paramref name="searchAssemblies"/> in order.
    /// </summary>
    public static ExtensionLoadResult FromTypeNames(IEnumerable<string> typeNames, IEnumerable<Assembly> searchAssemblies)
    {
        var assemblies = searchAssemblies.ToList();
        var extensions = new List<IDialogExtension>();
        var errors = new List<string>();
        foreach (var raw in typeNames)
        {
            var name = raw?.Trim();
            if (string.IsNullOrEmpty(name)) continue;
            var type = Resolve(name, assemblies);
            if (type is null)
            {
                errors.Add($"Extension type '{name}' was not found.");
                continue;
            }
            Instantiate(type, extensions, errors);
        }
        return new ExtensionLoadResult(extensions, errors);
    }

    /// <summary>
    /// Loads each assembly into the default load context and creates every exported
    /// <see cref="IDialogExtension"/> class that is non-abstract and has a public parameterless constructor.
    /// Types that do not fit are skipped silently (they may be helpers); an assembly that cannot be loaded is an error.
    /// </summary>
    public static ExtensionLoadResult FromAssemblyFiles(IEnumerable<string> dllPaths)
    {
        var extensions = new List<IDialogExtension>();
        var errors = new List<string>();
        foreach (var raw in dllPaths)
        {
            var path = raw?.Trim();
            if (string.IsNullOrEmpty(path)) continue;
            try
            {
                var full = Path.GetFullPath(path);
                if (!File.Exists(full))
                {
                    errors.Add($"Extension assembly '{path}' does not exist.");
                    continue;
                }
                var assembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(a =>
                        !a.IsDynamic && string.Equals(a.Location, full, StringComparison.OrdinalIgnoreCase))
                    ?? AssemblyLoadContext.Default.LoadFromAssemblyPath(full);
                foreach (var type in ExportedTypes(assembly))
                {
                    if (!IsConstructible(type)) continue;
                    Instantiate(type, extensions, errors);
                }
            }
            catch (Exception e)
            {
                errors.Add($"Cannot load extension assembly '{path}': {e.Message}");
            }
        }
        return new ExtensionLoadResult(extensions, errors);
    }

    private static IEnumerable<Type> ExportedTypes(Assembly assembly)
    {
        try { return assembly.GetExportedTypes(); }
        catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t is not null)!; }
    }

    private static bool IsConstructible(Type type) =>
        type.IsClass && !type.IsAbstract && typeof(IDialogExtension).IsAssignableFrom(type) && type.GetConstructor(Type.EmptyTypes) is not null;

    private static Type? Resolve(string name, List<Assembly> assemblies)
    {
        foreach (var assembly in assemblies)
        {
            try
            {
                if (assembly.GetType(name, throwOnError: false) is { } found) return found;
            }
            catch (Exception) { /* try the next assembly */ }
        }
        try { return Type.GetType(name, throwOnError: false); }
        catch (Exception) { return null; }
    }

    private static void Instantiate(Type type, List<IDialogExtension> extensions, List<string> errors)
    {
        var label = type.FullName ?? type.Name;
        if (!typeof(IDialogExtension).IsAssignableFrom(type))
        {
            errors.Add($"Type '{label}' does not implement IDialogExtension.");
            return;
        }
        if (!type.IsClass || type.IsAbstract)
        {
            errors.Add($"Type '{label}' must be a non-abstract class.");
            return;
        }
        if (!type.IsPublic && !type.IsNestedPublic)
        {
            errors.Add($"Type '{label}' must be public.");
            return;
        }
        if (type.GetConstructor(Type.EmptyTypes) is null)
        {
            errors.Add($"Type '{label}' needs a public parameterless constructor.");
            return;
        }
        try
        {
            extensions.Add((IDialogExtension)Activator.CreateInstance(type)!);
        }
        catch (Exception e)
        {
            var inner = e is TargetInvocationException { InnerException: { } i } ? i : e;
            errors.Add($"Type '{label}' could not be created: {inner.Message}");
        }
    }
}
