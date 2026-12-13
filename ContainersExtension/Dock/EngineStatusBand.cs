using System.Linq;
using System.Threading;
using ContainersExtension.Commands;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Dock;

/// <summary>
/// Dock band with one live button: how many containers run, or a way to bring the engine up.
/// The dock shows a band's list items as its buttons.
/// </summary>
internal sealed partial class EngineStatusBand : ListPage
{
    private readonly Lock _gate = new();
    private readonly ListItem _button;
    private readonly ICommand _containersPage;
    private readonly IContextItem[] _onlineMenu;
    private readonly IContextItem _settings;
    private bool? _online;

    public EngineStatusBand(ICommand containersPage, ICommand composePage, ICommand settingsPage)
    {
        Id = PinIds.EngineBand;
        Name = "Containers status";
        Title = Name;
        Icon = Icons.App;

        _containersPage = containersPage;
        _settings = new CommandContextItem(settingsPage) { Title = "Extension settings", Icon = Icons.Settings };
        _onlineMenu = [new CommandContextItem(composePage) { Title = "Compose projects", Icon = Icons.Compose }, _settings];
        _button = new ListItem(containersPage) { Title = "Containers", Subtitle = "Connecting…", Icon = Icons.App, MoreCommands = _onlineMenu };
        BandItem = new CommandItem(this) { Title = Name, Subtitle = "Running containers, or a button to start the engine", Icon = Icons.App };

        DockerService.Instance.Changed += changed =>
        {
            if (changed is DockerResource.Containers or DockerResource.Engine)
            {
                Update();
            }
        };
    }

    public CommandItem BandItem { get; }

    public override IListItem[] GetItems()
    {
        DockerService.Instance.EnsureStarted();
        Update();
        return [_button];
    }

    private void Update()
    {
        var service = DockerService.Instance;
        lock (_gate)
        {
            if (service.LastError is not null)
            {
                _button.Title = "Engine offline";
                _button.Subtitle = DockerDesktop.IsInstalled ? "Start Docker Desktop" : "Retry";
                _button.Icon = Icons.Warning;
                if (_online != false)
                {
                    _online = false;
                    var command = DockerDesktop.IsInstalled ? DockerDesktop.StartCommand() : ResourceCommands.Retry();
                    command.Id = "containers.dock.start-engine";
                    _button.Command = command;
                    _button.MoreCommands = DockerDesktop.IsInstalled ? [new CommandContextItem(ResourceCommands.Retry()), _settings] : [_settings];
                }

                return;
            }

            if (service.HasLoadedContainers)
            {
                _button.Title = $"{service.Containers.Count(c => c.IsRunning())} running";
                _button.Subtitle = Format.Plural(service.Containers.Count, "container");
            }
            else
            {
                _button.Title = "Containers";
                _button.Subtitle = "Connecting…";
            }

            _button.Icon = Icons.App;
            if (_online != true)
            {
                _online = true;
                _button.Command = _containersPage;
                _button.MoreCommands = _onlineMenu;
            }
        }
    }
}
