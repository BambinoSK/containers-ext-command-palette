// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using ContainersExtension.Pages;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension;

public partial class ContainersExtensionCommandsProvider : CommandProvider
{
    private readonly ContainersExtensionPage _home;
    private readonly ICommandItem[] _commands;
    private readonly IFallbackCommandItem[] _fallbacks;
    private readonly ICommandItem[] _bands;
    private readonly PinnedItems _pins = new();

    // Command Palette recognizes a pin by its command id, so these pages carry the id that was saved.
    private readonly Lazy<CommandItem> _containersPin = new(() =>
        new CommandItem(new ContainersPage { Id = ContainerFallbackItem.FallbackId }) { Title = "Containers", Icon = Icons.Container });

    private readonly Lazy<CommandItem> _composePin = new(() =>
        new CommandItem(new ComposeProjectsPage { Id = ComposeProjectFallbackItem.FallbackId }) { Title = "Compose projects", Icon = Icons.Compose });

    public ContainersExtensionCommandsProvider()
    {
        Id = ExtensionIdentity.ProviderId;
        DisplayName = ExtensionIdentity.DisplayName;
        Icon = Icons.App;

        var settings = SettingsManager.Instance.Settings;
        _home = new ContainersExtensionPage(settings.SettingsPage);

        _commands =
        [
            new CommandItem(_home)
            {
                Title = ExtensionIdentity.DisplayName,
                Subtitle = "Containers, Compose, images, volumes, networks and system",
                Icon = Icons.App,
                MoreCommands = [new CommandContextItem(settings.SettingsPage) { Title = "Extension settings", Icon = Icons.Settings }],
            },
        ];

        _fallbacks = [new ContainerFallbackItem(), new ComposeProjectFallbackItem()];
        _bands = [new EngineStatusBand(_home.SectionFor("docker.containers")!.Command, _home.SectionFor("docker.compose")!.Command, settings.SettingsPage).BandItem];

        Settings = settings;
    }

    public override ICommandItem[] TopLevelCommands() => _commands;

    public override IFallbackCommandItem[] FallbackCommands()
    {
        // The fallbacks read the cached container list, so it is loaded before the first search.
        if (SettingsManager.Instance.FallbackEnabled)
        {
            DockerService.Instance.EnsureStarted();
        }

        return _fallbacks;
    }

    public override ICommandItem[]? GetDockBands() => _bands;

    // Pin to Home on a main-search row saves the fallback's id, which does not say what was found, so the pin opens the list.
    public override ICommandItem? GetCommandItem(string id) => id switch
    {
        ContainerFallbackItem.FallbackId => _containersPin.Value,
        ComposeProjectFallbackItem.FallbackId => _composePin.Value,
        _ => _home.SectionFor(id) ?? _pins.Get(id),
    };

    public override void Dispose()
    {
        DockerService.Instance.Dispose();
        base.Dispose();
        GC.SuppressFinalize(this);
    }
}
