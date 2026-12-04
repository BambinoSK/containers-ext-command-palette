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

    /// <summary>Keys each item by its section and title.</summary>
    public IListItem[] Sync(IEnumerable<IListItem> fresh) =>
        Sync(fresh.Select(item => (item.Section + "\n" + item.Title, (ListItem)item)));

    /// <summary>Keys missing from this call are forgotten.</summary>
    public IListItem[] Sync(IEnumerable<(string Key, ListItem Item)> fresh)
    {
        var result = new List<IListItem>();
        var next = new Dictionary<string, ListItem>();
        lock (_gate)
        {
            foreach (var (baseKey, item) in fresh)
            {
                // A repeated key gets a counter so two rows never share one object.
                var key = baseKey;
                var n = 1;
                while (next.ContainsKey(key))
                {
                    key = $"{baseKey}#{++n}";
                }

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
        }

        return [.. result];
    }

    private static void CopyInto(ListItem target, ListItem source)
    {
        target.Command = source.Command;
        target.Title = source.Title;
        target.Subtitle = source.Subtitle;
        target.Icon = source.Icon;
        target.Tags = source.Tags;
        target.MoreCommands = source.MoreCommands;
        target.Details = source.Details;
        target.Section = source.Section;
    }
}
