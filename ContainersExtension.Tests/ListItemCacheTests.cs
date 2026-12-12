using ContainersExtension.Helpers;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Tests;

public class ListItemCacheTests
{
    private static ListItem Item(string title, string subtitle = "") =>
        new(new NoOpCommand()) { Title = title, Subtitle = subtitle };

    private static ListItem WithMenu(string title, string primary, string menuEntry) =>
        new(new NoOpCommand { Name = primary })
        {
            Title = title,
            MoreCommands = [new CommandContextItem(new NoOpCommand { Name = menuEntry }) { Title = menuEntry }],
        };

    [Fact]
    public void Sync_ReturnsTheSameObjectForAKey_WithFreshValues()
    {
        var cache = new ListItemCache();
        var first = cache.Sync([("a", Item("web", "Up 2 seconds"))]);
        var second = cache.Sync([("a", Item("web", "Exited (0)"))]);

        Assert.Same(first[0], second[0]);
        Assert.Equal("Exited (0)", second[0].Subtitle);
    }

    [Fact]
    public void Sync_KeepsCommandObjects_WhenTheyDescribeTheSameActions()
    {
        var cache = new ListItemCache();
        var first = cache.Sync([("a", WithMenu("web", "Stop", "Restart"))])[0];
        var oldMenu = first.MoreCommands;
        var oldCommand = first.Command;

        var second = cache.Sync([("a", WithMenu("web", "Stop", "Restart"))])[0];

        Assert.Same(oldMenu, second.MoreCommands);
        Assert.Same(oldCommand, second.Command);
    }

    [Fact]
    public void Sync_ReplacesCommands_WhenTheActionsChange()
    {
        var cache = new ListItemCache();
        var oldMenu = cache.Sync([("a", WithMenu("web", "Stop", "Pause"))])[0].MoreCommands;

        var second = cache.Sync([("a", WithMenu("web", "Start", "Remove"))])[0];

        Assert.NotSame(oldMenu, second.MoreCommands);
        Assert.Equal("Start", second.Command!.Name);
        Assert.Equal("Remove", ((CommandContextItem)second.MoreCommands[0]).Title);
    }

    [Fact]
    public void Sync_ForgetsKeysMissingFromTheLastCall()
    {
        var cache = new ListItemCache();
        var first = cache.Sync([("a", Item("web"))]);
        cache.Sync([("b", Item("cache"))]);
        var third = cache.Sync([("a", Item("web"))]);

        Assert.NotSame(first[0], third[0]);
    }

    [Fact]
    public void Sync_GivesRepeatedKeysTheirOwnObjects()
    {
        var cache = new ListItemCache();
        var items = cache.Sync([Item("<none>"), Item("<none>")]);

        Assert.NotSame(items[0], items[1]);
        Assert.Same(items[1], cache.Sync([Item("<none>"), Item("<none>")])[1]);
    }
}
