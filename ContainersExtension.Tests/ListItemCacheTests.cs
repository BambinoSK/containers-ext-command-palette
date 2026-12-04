using ContainersExtension.Helpers;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Tests;

public class ListItemCacheTests
{
    private static ListItem Item(string title, string subtitle = "") =>
        new(new NoOpCommand()) { Title = title, Subtitle = subtitle };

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
