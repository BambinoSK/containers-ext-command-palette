using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ContainersExtension.Commands;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Pages;

internal sealed partial class ComposeProjectsPage : ListPage
{
    // One page per project: each page subscribes to engine changes, so they are reused rather than recreated per refresh.
    private static readonly ConcurrentDictionary<string, ContainersPage> ProjectPages = new();

    private readonly ListItemCache _itemCache = new();

    public ComposeProjectsPage()
    {
        Icon = Icons.Compose;
        Title = "Docker Compose projects";
        Name = "Open";
        PlaceholderText = "Search Compose projects";
        EmptyContent = new CommandItem(new NoOpCommand())
        {
            Title = "No Compose projects",
            Subtitle = "Projects appear here once they have containers (docker compose up)",
            Icon = Icons.Compose,
        };

        DockerService.Instance.Changed += changed =>
        {
            if (changed is DockerResource.Containers or DockerResource.Engine && !TryUpdateInPlace())
            {
                RaiseItemsChanged();
            }
        };
    }

    public static ContainersPage PageFor(string project) =>
        ProjectPages.GetOrAdd(project, p => new ContainersPage(p) { Id = PinIds.ProjectPage(p) });

    public override IListItem[] GetItems()
    {
        ShowDetails = SettingsManager.Instance.ShowDetails;
        var service = DockerService.Instance;
        service.EnsureStarted();

        if (service.LastError is { } error)
        {
            IsLoading = false;
            _itemCache.Reset();
            return StatusItems.EngineUnavailable(error);
        }

        IsLoading = !service.HasLoadedContainers;
        return _itemCache.Sync(Rows());
    }

    private bool TryUpdateInPlace() =>
        DockerService.Instance.LastError is null && _itemCache.TryUpdateInPlace(Rows());

    private static IEnumerable<(string Key, ListItem Item)> Rows() =>
        ComposeProject.FromContainers(DockerService.Instance.Containers).Select(p => (p.Name, BuildItem(p)));

    private static ListItem BuildItem(ComposeProject project)
    {
        var running = project.RunningCount;
        var total = project.Containers.Count;
        var state = running == total ? StatusItems.StateTag("running")
            : running == 0 ? new Tag("stopped")
            : StatusItems.Warn("partial");

        var metadata = project.Containers
            .OrderBy(c => c.ComposeService())
            .Select(c => (IDetailsElement)StatusItems.Tags(c.ComposeService() ?? c.DisplayName(), StatusItems.StateTag(c.State)))
            .ToList();
        metadata.Add(StatusItems.Separator());
        metadata.Add(StatusItems.Text("Folder", project.WorkingDirectory));
        foreach (var file in project.ConfigFiles)
        {
            metadata.Add(StatusItems.Text("Compose file", file));
        }

        var item = new ListItem(PageFor(project.Name))
        {
            Title = project.Name,
            Subtitle = $"{running}/{total} running" + (project.WorkingDirectory is { } dir ? $" · {dir}" : string.Empty),
            Icon = Icons.Compose,
            Tags = project.FolderMissing ? [state, StatusItems.Bad("folder missing")] : [state],
            MoreCommands = CommandSpec.ToContextItems(ComposeCommands.For(project)),
            Details = new Details { Title = project.Name, Metadata = [.. metadata] },
        };

        // Pin to Home pins the project page; Pin to Dock pins a Start/Stop button for the project.
        PinIds.SetDockId(item, PinIds.Project(project.Name));
        return item;
    }
}
