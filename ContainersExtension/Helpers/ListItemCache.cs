using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Helpers;

/// <summary>
/// Returns the same ListItem per key across rebuilds, with fresh values copied in.
/// Command Palette keeps the selection on a refresh only when the selected object comes back.
/// </summary>
internal sealed class ListItemCache
{
    private readonly Lock _gate = new();
    private Dictionary<string, ListItem> _items = [];
    private string[]? _layout;

    /// <summary>Keys each item by its section and title.</summary>
    public IListItem[] Sync(IEnumerable<IListItem> fresh) => Sync(BySectionAndTitle(fresh));

    /// <summary>Keys missing from this call are forgotten.</summary>
    public IListItem[] Sync(IEnumerable<(string Key, ListItem Item)> fresh)
    {
        var rows = Unique(fresh);
        var result = new List<IListItem>();
        var next = new Dictionary<string, ListItem>();
        lock (_gate)
        {
            foreach (var (key, item) in rows)
            {
                var kept = item;
                if (_items.TryGetValue(key, out var existing))
                {
                    CopyInto(existing, item);
                    kept = existing;
                }

                next[key] = kept;
                result.Add(kept);
            }

            _items = next;
            _layout = Layout(rows);
        }

        return [.. result];
    }

    /// <inheritdoc cref="TryUpdateInPlace(IEnumerable{ValueTuple{string, ListItem}})"/>
    public bool TryUpdateInPlace(IEnumerable<IListItem> fresh) => TryUpdateInPlace(BySectionAndTitle(fresh));

    /// <summary>
    /// Copies fresh values into the rows last returned by Sync when the same rows come back in the same order and sections.
    /// Returns false when the page has to raise ItemsChanged instead: that makes Command Palette scroll back to the selected row.
    /// </summary>
    public bool TryUpdateInPlace(IEnumerable<(string Key, ListItem Item)> fresh)
    {
        var rows = Unique(fresh);
        lock (_gate)
        {
            if (_layout is null || !_layout.SequenceEqual(Layout(rows)))
            {
                return false;
            }

            foreach (var (key, item) in rows)
            {
                CopyInto(_items[key], item);
            }

            return true;
        }
    }

    /// <summary>Call when the page shows rows that did not come from Sync, such as an error.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _items = [];
            _layout = null;
        }
    }

    private static IEnumerable<(string Key, ListItem Item)> BySectionAndTitle(IEnumerable<IListItem> fresh) =>
        fresh.Select(item => (item.Section + "\n" + item.Title, (ListItem)item));

    private static List<(string Key, ListItem Item)> Unique(IEnumerable<(string Key, ListItem Item)> fresh)
    {
        var rows = new List<(string Key, ListItem Item)>();
        var seen = new HashSet<string>();
        foreach (var (baseKey, item) in fresh)
        {
            // A repeated key gets a counter so two rows never share one object.
            var key = baseKey;
            var n = 1;
            while (!seen.Add(key))
            {
                key = $"{baseKey}#{++n}";
            }

            rows.Add((key, item));
        }

        return rows;
    }

    private static string[] Layout(List<(string Key, ListItem Item)> rows) =>
        [.. rows.Select(r => r.Key + "\n" + r.Item.Section)];

    private static void CopyInto(ListItem target, ListItem source)
    {
        // New command objects rebuild an open Ctrl+K menu and reset its selection, so equivalent ones are kept.
        if (target.Title != source.Title || CommandsSignature(target) != CommandsSignature(source))
        {
            target.Command = source.Command;
            target.MoreCommands = source.MoreCommands;
        }

        target.Title = source.Title;
        target.Subtitle = source.Subtitle;
        target.Icon = source.Icon;
        target.Tags = source.Tags;
        CopyDetails(target, source);
        target.Section = source.Section;
    }

    /// <summary>Copies the title, body and metadata, which are the only details the pages set.</summary>
    private static void CopyDetails(ListItem target, ListItem source)
    {
        // A new Details object scrolls the details pane to the top; property changes on the current one do not.
        if (target.Details is not Details current || source.Details is not Details fresh)
        {
            target.Details = source.Details;
            return;
        }

        current.Title = fresh.Title;
        current.Body = fresh.Body;
        if (!current.Metadata.Select(Describe).SequenceEqual(fresh.Metadata.Select(Describe)))
        {
            current.Metadata = fresh.Metadata;
        }
    }

    private static string CommandsSignature(ListItem item) =>
        string.Join('\n', item.MoreCommands.Select(Describe).Prepend(Describe(item.Command)));

    private static string Describe(ICommand? command) => command is null ? string.Empty : $"{command.Id}|{command.Name}";

    private static string Describe(IContextItem item) => item switch
    {
        CommandContextItem c => $"{c.Title}|{c.IsCritical}|{c.RequestedShortcut.Modifiers}|{c.RequestedShortcut.Vkey}|{Describe(c.Command)}",
        _ => item.GetType().Name,
    };

    private static string Describe(IDetailsElement element) => element.Key + "|" + element.Data switch
    {
        DetailsLink link => $"{link.Text}|{link.Link}",
        DetailsTags tags => string.Join('|', tags.Tags.Select(t => $"{t.Text}|{Describe(t.Foreground)}|{Describe(t.Background)}|{t.ToolTip}")),
        var data => data?.GetType().Name,
    };

    private static string Describe(OptionalColor color) =>
        color.HasValue ? $"{color.Color.R},{color.Color.G},{color.Color.B},{color.Color.A}" : string.Empty;
}
