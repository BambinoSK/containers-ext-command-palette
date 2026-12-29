using System;
using System.Collections.Generic;
using System.Linq;
using ContainersExtension.Commands;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using Windows.System;

namespace ContainersExtension.Pages;

/// <summary>Offers the best-matching container, with its actions, for text typed in the main search box.</summary>
internal sealed partial class ContainerFallbackItem : SearchFallbackItem
{
    internal const string FallbackId = ExtensionIdentity.ProviderId + ".fallback.containers";

    public ContainerFallbackItem()
        : base(FallbackId, "Find Docker containers", Icons.Container)
    {
    }

    protected override bool ShowBestMatch(IReadOnlyList<ContainerSummary> containers, string query)
    {
        var match = containers
            .Select(c => (Container: c, Name: c.DisplayName()))
            .Where(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(x => x.Container.IsRunning() ? 0 : 1)
            .ThenBy(x => x.Name.Length)
            .Select(x => x.Container)
            .FirstOrDefault();

        if (match is null)
        {
            return false;
        }

        Show(match);
        return true;
    }

    internal void Show(ContainerSummary container)
    {
        // Enter opens the actions page here, so Start/Stop gets the shortcut it has on a Compose project.
        List<CommandSpec> actions =
        [
            ContainerCommands.Primary(container) with { Shortcut = CommandSpec.Ctrl(VirtualKey.S) },
            .. ContainerCommands.Secondary(container),
        ];

        // The titles include the ports and IP address, which change when a container restarts.
        var shown = string.Join('\n', actions.Select(a => a.Title).Prepend(container.State).Prepend(container.Id));
        if (shown == Shown)
        {
            return;
        }

        Shown = shown;
        var name = container.DisplayName();
        Show(name, $"Docker container · {container.State} · {container.Image}", new ContainerActionsPage(container), CommandSpec.ToContextItems(actions), PinIds.Container(name));
    }
}
