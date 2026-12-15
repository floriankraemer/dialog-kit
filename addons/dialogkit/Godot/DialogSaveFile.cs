using System.Collections.Generic;
using DialogKit.Core;
using DialogKit.Serialization;
using Godot;

namespace DialogKit.GodotAdapters;

/// <summary>
/// Saves and loads dialog state as a JSON file through Godot's <see cref="FileAccess"/>, so <c>user://</c> paths work.
/// DialogKit never calls it on its own: the game decides when to save and load.
/// </summary>
public static class DialogSaveFile
{
    /// <summary>
    /// Captures the state of <paramref name="services"/> (and the open <paramref name="sessions"/>) and writes it to
    /// <paramref name="path"/>. The folder is created. The file is written to <c>path + ".tmp"</c> first and renamed,
    /// so a crash while writing leaves the previous save intact.
    /// </summary>
    /// <returns>What was captured, including <see cref="DialogSaveData.SkippedParts"/>.</returns>
    /// <exception cref="DialogException">The file cannot be written.</exception>
    public static DialogSaveData Save(string path, DialogServices services, IEnumerable<IDialogSession>? sessions = null)
    {
        var data = DialogSaveState.Capture(services, sessions);
        var json = DialogSaveJson.Write(data);

        var folder = path.GetBaseDir();
        if (folder.Length > 0 && !folder.EndsWith("://") && !DirAccess.DirExistsAbsolute(folder))
        {
            var made = DirAccess.MakeDirRecursiveAbsolute(folder);
            if (made != Error.Ok) throw new DialogException($"Cannot create folder '{folder}': {made}.");
        }

        var temp = path + ".tmp";
        using (var file = FileAccess.Open(temp, FileAccess.ModeFlags.Write))
        {
            if (file == null) throw new DialogException($"Cannot write '{temp}': {FileAccess.GetOpenError()}.");
            file.StoreString(json);
        }

        var renamed = DirAccess.RenameAbsolute(temp, path);
        if (renamed != Error.Ok)
        {
            // Some platforms refuse to rename over an existing file.
            if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
            renamed = DirAccess.RenameAbsolute(temp, path);
        }
        if (renamed != Error.Ok)
        {
            DirAccess.RemoveAbsolute(temp);
            throw new DialogException($"Cannot write '{path}': {renamed}.");
        }
        return data;
    }

    /// <summary>
    /// Reads the file at <paramref name="path"/> and restores it into <paramref name="services"/>. Returns null when
    /// the file does not exist. Resume open sessions with <c>DialogRunner.Restore</c> or <c>IDialogEngine.Restore</c>
    /// for each entry of <see cref="DialogSaveData.Sessions"/>.
    /// </summary>
    /// <exception cref="DialogFormatException">The file is not valid save data or has a newer format.</exception>
    /// <exception cref="DialogException">The file cannot be read.</exception>
    public static DialogSaveData? Load(string path, DialogServices services)
    {
        if (!FileAccess.FileExists(path)) return null;
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file == null) throw new DialogException($"Cannot read '{path}': {FileAccess.GetOpenError()}.");
        var data = DialogSaveJson.Read(file.GetAsText());
        DialogSaveState.Restore(services, data);
        return data;
    }
}
