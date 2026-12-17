using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Helpers;

/// <summary>
/// Folders the user chose for Compose projects that moved. Containers that Compose did not recreate keep the old
/// path in their labels, so a choice applies until one of the labelled compose files exists again.
/// </summary>
internal sealed class ProjectFolders
{
    private static readonly Lazy<ProjectFolders> Default = new(() =>
        new ProjectFolders(Path.Combine(Utilities.BaseSettingsPath(ExtensionIdentity.StorageName), "project-folders.json")));

    private readonly Lock _gate = new();
    private readonly string _path;
    private Dictionary<string, string>? _folders;

    public ProjectFolders(string path) => _path = path;

    public static ProjectFolders Instance => Default.Value;

    /// <summary>The chosen folder and compose files, when the project has a chosen folder and none of its labelled files exist.</summary>
    public (string Directory, string[] Files)? Resolve(string project, string? labelDirectory, string[] labelFiles)
    {
        string? folder;
        lock (_gate)
        {
            Load().TryGetValue(project, out folder);
        }

        if (folder is null)
        {
            return null;
        }

        if (labelFiles.Any(File.Exists))
        {
            Remove(project);
            return null;
        }

        return (folder, Remap(labelDirectory, labelFiles, folder));
    }

    public void Set(string project, string folder)
    {
        lock (_gate)
        {
            Load()[project] = folder;
            Save();
        }
    }

    /// <summary>Moves compose files from the old project folder into the new one; files outside the old folder stay where they are.</summary>
    public static string[] Remap(string? oldDirectory, IEnumerable<string> files, string newDirectory) =>
    [
        .. files.Select(file =>
        {
            if (oldDirectory is null)
            {
                return Path.Combine(newDirectory, Path.GetFileName(file));
            }

            var relative = Path.GetRelativePath(oldDirectory, file);
            return Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal)
                ? file
                : Path.Combine(newDirectory, relative);
        }),
    ];

    private void Remove(string project)
    {
        lock (_gate)
        {
            if (Load().Remove(project))
            {
                Save();
            }
        }
    }

    private Dictionary<string, string> Load()
    {
        if (_folders is not null)
        {
            return _folders;
        }

        try
        {
            _folders = File.Exists(_path)
                ? JsonSerializer.Deserialize(File.ReadAllText(_path), ContainersJsonContext.Default.DictionaryStringString)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _folders = null;
        }

        return _folders ??= [];
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_folders, ContainersJsonContext.Default.DictionaryStringString));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The choice still applies until the extension restarts.
        }
    }
}
