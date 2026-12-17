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

    [Fact]
    public void TryUpdateInPlace_SameRows_UpdatesTheReturnedObjects()
    {
        var cache = new ListItemCache();
        var rows = cache.Sync([("a", Item("web", "Up 2 seconds")), ("b", Item("db"))]);

        var updated = cache.TryUpdateInPlace([("a", Item("web", "Up 3 minutes (healthy)")), ("b", Item("db"))]);

        Assert.True(updated);
        Assert.Equal("Up 3 minutes (healthy)", rows[0].Subtitle);
    }

    [Theory]
    [InlineData("b", "a")]
    [InlineData("a", "c")]
    public void TryUpdateInPlace_DifferentRowsOrOrder_LeavesTheRowsAlone(string first, string second)
    {
        var cache = new ListItemCache();
        var rows = cache.Sync([("a", Item("web", "old")), ("b", Item("db", "old"))]);

        var updated = cache.TryUpdateInPlace([(first, Item("web", "new")), (second, Item("db", "new"))]);

        Assert.False(updated);
        Assert.Equal("old", rows[0].Subtitle);
    }

    [Fact]
    public void TryUpdateInPlace_SectionChange_NeedsAReload()
    {
        var cache = new ListItemCache();
        cache.Sync([("a", Item("web"))]);
        var moved = Item("web");
        moved.Section = "Compose · shop";

        Assert.False(cache.TryUpdateInPlace([("a", moved)]));
    }

    [Fact]
    public void TryUpdateInPlace_BeforeSyncOrAfterReset_NeedsAReload()
    {
        var cache = new ListItemCache();
        Assert.False(cache.TryUpdateInPlace([("a", Item("web"))]));

        cache.Sync([("a", Item("web"))]);
        cache.Reset();

        Assert.False(cache.TryUpdateInPlace([("a", Item("web"))]));
    }
}
