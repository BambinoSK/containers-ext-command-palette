using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ContainersExtension.Commands;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;

namespace ContainersExtension.Pages;

/// <summary>Offers the best-matching Compose project, with its actions, for text typed in the main search box.</summary>
internal sealed partial class ComposeProjectFallbackItem : SearchFallbackItem
{
    internal const string FallbackId = ExtensionIdentity.ProviderId + ".fallback.compose";

    // Separate from ComposeProjectsPage.PageFor, whose pages carry the project's pin id. Reused because each page subscribes to engine changes.
    private readonly ConcurrentDictionary<string, ContainersPage> _pages = new();

    public ComposeProjectFallbackItem()
        : base(FallbackId, "Find Docker Compose projects", Icons.Compose)
    {
    }

    protected override bool ShowBestMatch(IReadOnlyList<ContainerSummary> containers, string query)
    {
        if (BestMatch(containers, query) is not { } match)
        {
            return false;
        }

        if (Describe(match.Name, match.Running, match.Total) != Shown)
        {
            Show(ComposeProject.FromContainers(containers.Where(c => c.ComposeProject() == match.Name))[0]);
        }

        return true;
    }

    internal void Show(ComposeProject project)
    {
        var (name, running, total) = (project.Name, project.RunningCount, project.Containers.Count);
        Shown = Describe(name, running, total);
        Show(
            name,
            $"Compose project · {running}/{total} running",
            _pages.GetOrAdd(name, n => new ContainersPage(n)),
            CommandSpec.ToContextItems(ComposeCommands.For(project)),
            PinIds.Project(name));
    }

    // ComposeProject.FromContainers checks the project's files on disk, so names are matched on the labels alone.
    internal static (string Name, int Running, int Total)? BestMatch(IEnumerable<ContainerSummary> containers, string query) =>
        containers
            .Where(c => c.ComposeProject()?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            .GroupBy(c => c.ComposeProject()!, StringComparer.Ordinal)
            .Select(g => (Name: g.Key, Running: g.Count(c => c.IsRunning()), Total: g.Count()))
            .OrderBy(p => p.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(p => p.Running > 0 ? 0 : 1)
            .ThenBy(p => p.Name.Length)
            .Cast<(string, int, int)?>()
            .FirstOrDefault();

    private static string Describe(string name, int running, int total) => $"{name}|{running}|{total}";
}
