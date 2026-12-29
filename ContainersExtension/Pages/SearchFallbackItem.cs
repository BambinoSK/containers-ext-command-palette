using System.Collections.Generic;
using System.Threading;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Pages;

/// <summary>
/// One row in Command Palette's main search, kept current while containers change. The host hides it while its Title is empty.
/// Command Palette keys its settings (such as Include in main results) by the current Command.Id,
/// so every command it shows carries the fallback's id.
/// </summary>
internal abstract partial class SearchFallbackItem : FallbackCommandItem
{
    private const int MinQueryLength = 2;

    private readonly Lock _gate = new();
    private readonly string _fallbackId;
    private string _query = string.Empty;

    protected SearchFallbackItem(string fallbackId, string displayTitle, IconInfo icon)
        : base(new NoOpCommand { Id = fallbackId }, displayTitle, fallbackId)
    {
        _fallbackId = fallbackId;
        Title = string.Empty;
        Icon = icon;

        DockerService.Instance.Changed += changed =>
        {
            if (changed is DockerResource.Containers or DockerResource.Engine)
            {
                Refresh();
            }
        };
    }

    /// <summary>Describes what the row shows, null while it is empty. An unchanged row is left alone: new menu objects reset an open Ctrl+K menu.</summary>
    protected string? Shown { get; set; }

    // Called on every keystroke: reads only the cached container list.
    public override void UpdateQuery(string query)
    {
        lock (_gate)
        {
            _query = query?.Trim() ?? string.Empty;
        }

        Refresh();
    }

    /// <summary>Returns false when nothing matches.</summary>
    protected abstract bool ShowBestMatch(IReadOnlyList<ContainerSummary> containers, string query);

    protected void Show(string title, string subtitle, Command command, IContextItem[] menu, string dockId)
    {
        PinIds.SetDockId(this, dockId);
        OnPropertyChanged("Properties");
        Title = title;
        Subtitle = subtitle;
        this.ReplaceCommand(command, _fallbackId);
        MoreCommands = menu;
    }

    internal void Clear()
    {
        if (Shown is null)
        {
            return;
        }

        Shown = null;
        Title = string.Empty;
        Subtitle = string.Empty;
        Command = new NoOpCommand { Id = _fallbackId };
        MoreCommands = [];
    }

    private void Refresh()
    {
        lock (_gate)
        {
            if (!SettingsManager.Instance.FallbackEnabled || _query.Length < MinQueryLength)
            {
                Clear();
                return;
            }

            var service = DockerService.Instance;
            service.EnsureStarted();
            if (!ShowBestMatch(service.Containers, _query))
            {
                Clear();
            }
        }
    }
}
