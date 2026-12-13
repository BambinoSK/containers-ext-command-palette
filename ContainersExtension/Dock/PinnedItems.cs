using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ContainersExtension.Commands;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using ContainersExtension.Pages;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Dock;

/// <summary>Resolves pinned ids to live items: one item per id, updated on every engine change.</summary>
internal sealed class PinnedItems
{
    private readonly ConcurrentDictionary<string, PinnedItem> _items = new();

    public PinnedItems()
    {
        DockerService.Instance.Changed += changed =>
        {
            if (changed is DockerResource.Containers or DockerResource.Engine)
            {
                foreach (var item in _items.Values)
                {
                    item.Update();
                }
            }
        };
    }

    public ICommandItem? Get(string id)
    {
        if (!PinIds.TryParse(id, out var kind, out var name))
        {
            return null;
        }

        if (kind == PinKind.ProjectPage)
        {
            return new ListItem(ComposeProjectsPage.PageFor(name)) { Title = name, Subtitle = "Compose project", Icon = Icons.Compose };
        }

        DockerService.Instance.EnsureStarted();
        var item = _items.GetOrAdd(id, _ => kind == PinKind.Container ? new ContainerPin(id, name) : new ProjectPin(id, name));
        item.Update();
        return item;
    }
}

internal abstract partial class PinnedItem : ListItem
{
    private readonly Lock _gate = new();
    private readonly string _id;
    private string? _state;

    protected PinnedItem(string id, string name, IconInfo icon)
        : base(new NoOpCommand { Id = id })
    {
        _id = id;
        PinName = name;
        Title = name;
        Subtitle = "Connecting…";
        Icon = icon;
    }

    protected string PinName { get; }

    public void Update()
    {
        var service = DockerService.Instance;
        lock (_gate)
        {
            if (service.LastError is not null)
            {
                SetState("offline", "Engine offline", Icons.Warning, EngineOfflineCommands);
            }
            else if (service.HasLoadedContainers)
            {
                UpdateFrom(service.Containers);
            }
        }
    }

    protected abstract void UpdateFrom(IReadOnlyList<ContainerSummary> containers);

    // Commands are replaced only when the state changes, so an open context menu keeps its selection.
    protected void SetState(string state, string subtitle, IconInfo icon, Func<(ICommand Command, IContextItem[] Menu)> build)
    {
        Subtitle = subtitle;
        Icon = icon;
        if (_state == state)
        {
            return;
        }

        _state = state;
        var (command, menu) = build();
        ((Command)command).Id = _id;
        Command = command;
        MoreCommands = menu;
    }

    protected (ICommand, IContextItem[]) NotFound(string message) =>
        (new ActionCommand(PinName, Icons.Warning, () => Toast.Error(message)), []);

    protected static IContextItem[] Menu(IEnumerable<CommandSpec> specs) =>
        CommandSpec.ToContextItems(specs.Where(s => !s.Critical));

    private static (ICommand, IContextItem[]) EngineOfflineCommands() =>
        DockerDesktop.IsInstalled
            ? (DockerDesktop.StartCommand(), [new CommandContextItem(ResourceCommands.Retry())])
            : (ResourceCommands.Retry(), []);
}

/// <summary>Click starts or stops the container; the icon shows whether it runs.</summary>
internal sealed partial class ContainerPin(string id, string name) : PinnedItem(id, name, Icons.Container)
{
    protected override void UpdateFrom(IReadOnlyList<ContainerSummary> containers)
    {
        if (containers.FirstOrDefault(c => c.DisplayName() == PinName) is not { } container)
        {
            SetState("missing", "Not found", Icons.Warning, () => NotFound($"Container {PinName} doesn't exist any more."));
            return;
        }

        var running = container.IsRunning() || container.IsPaused();
        SetState(
            $"{container.Id}|{container.State}",
            container.State,
            running ? Icons.Start : Icons.Stop,
            () => (ContainerCommands.Primary(container).Command, Menu(ContainerCommands.Secondary(container, includeComposeLink: false))));
    }
}

/// <summary>Click starts or stops the whole project, like Ctrl+S on its page.</summary>
internal sealed partial class ProjectPin(string id, string name) : PinnedItem(id, name, Icons.Compose)
{
    // Remembered so a project taken down with "compose down" can be brought up again from its files.
    private ComposeProject? _lastSeen;

    protected override void UpdateFrom(IReadOnlyList<ContainerSummary> containers)
    {
        var project = ComposeProject.FromContainers(containers).FirstOrDefault(p => p.Name == PinName);
        if (project is null)
        {
            if (_lastSeen is { ConfigFiles.Count: > 0 } last)
            {
                SetState("down", "Down", Icons.Stop, () => (ComposeCommands.Up(last).Command, []));
            }
            else
            {
                SetState("missing", "Not found", Icons.Warning, () => NotFound($"Compose project {PinName} has no containers. Run docker compose up in its folder."));
            }

            return;
        }

        _lastSeen = project;
        var running = project.RunningCount;
        var total = project.Containers.Count;
        var toggle = ComposeCommands.Toggle(project);
        SetState(
            $"{toggle.Title}|{running > 0}|{project.WorkingDirectory}",
            $"{running}/{total} running",
            running == total ? Icons.Start : running == 0 ? Icons.Stop : Icons.Compose,
            () => (toggle.Command, [
                new CommandContextItem(ComposeProjectsPage.PageFor(PinName)) { Title = "Open project", Icon = Icons.Compose },
                .. Menu(ComposeCommands.For(project).Where(s => s.Command.Id != toggle.Command.Id)),
            ]));
    }
}
