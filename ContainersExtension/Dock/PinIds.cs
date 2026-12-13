using System;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Dock;

/// <summary>
/// Ids that Command Palette saves for pinned items. They use names, not engine ids,
/// because Compose gives a container a new id each time it recreates it.
/// </summary>
internal static class PinIds
{
    public const string EngineBand = "containers.dock.status";

    private const string DockCommandIdProperty = "Microsoft.CommandPalette.DockCommandId";

    private const string ContainerPrefix = "container:";
    private const string ProjectPrefix = "compose:";
    private const string ProjectPagePrefix = "compose-page:";

    public static string Container(string name) => ContainerPrefix + name;

    /// <summary>A project's Start/Stop toggle.</summary>
    public static string Project(string name) => ProjectPrefix + name;

    public static string ProjectPage(string name) => ProjectPagePrefix + name;

    /// <summary>Makes Pin to Dock on this row save <paramref name="commandId"/> instead of the row's own command id.</summary>
    public static void SetDockId(ListItem item, string commandId) =>
        item.GetProperties()[DockCommandIdProperty] = commandId;

    public static bool TryParse(string id, out PinKind kind, out string name)
    {
        foreach (var (prefix, k) in new[] { (ContainerPrefix, PinKind.Container), (ProjectPrefix, PinKind.Project), (ProjectPagePrefix, PinKind.ProjectPage) })
        {
            if (id.StartsWith(prefix, StringComparison.Ordinal) && id.Length > prefix.Length)
            {
                kind = k;
                name = id[prefix.Length..];
                return true;
            }
        }

        kind = default;
        name = string.Empty;
        return false;
    }
}

internal enum PinKind
{
    Container,
    Project,
    ProjectPage,
}
