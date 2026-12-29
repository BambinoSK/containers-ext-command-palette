using ContainersExtension.Helpers;
using ContainersExtension.Pages;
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

    private static ListItem WithDetails(string status, string state = "running", string body = "") =>
        new(new NoOpCommand())
        {
            Title = "web",
            Details = new Details
            {
                Title = "web",
                Body = body,
                Metadata = [StatusItems.Tags("State", new Tag(state)), StatusItems.Text("Status", status), StatusItems.Separator()],
            },
        };

    [Fact]
    public void Sync_KeepsTheDetailsAndMetadata_WhenTheContentIsTheSame()
    {
        var cache = new ListItemCache();
        var details = (Details)cache.Sync([("a", WithDetails("Up 2 minutes"))])[0].Details!;
        var metadata = details.Metadata;
        var changes = 0;
        details.PropChanged += (_, _) => changes++;

        var second = cache.Sync([("a", WithDetails("Up 2 minutes"))])[0];

        Assert.Same(details, second.Details);
        Assert.Same(metadata, details.Metadata);
        Assert.Equal(0, changes);
    }

    [Theory]
    [InlineData("Up 3 minutes", "running", "")]
    [InlineData("Up 2 minutes", "paused", "")]
    [InlineData("Up 2 minutes", "running", "note")]
    public void TryUpdateInPlace_ChangedDetails_UpdatesTheSameDetailsObject(string status, string state, string body)
    {
        var cache = new ListItemCache();
        var row = cache.Sync([("a", WithDetails("Up 2 minutes"))])[0];
        var details = (Details)row.Details!;

        Assert.True(cache.TryUpdateInPlace([("a", WithDetails(status, state, body))]));

        Assert.Same(details, row.Details);
        Assert.Equal(body, details.Body);
        Assert.Equal(state, ((DetailsTags)details.Metadata[0].Data!).Tags[0].Text);
        Assert.Equal(status, ((DetailsLink)details.Metadata[1].Data!).Text);
    }

    [Fact]
    public void Sync_AddsAndRemovesDetails()
    {
        var cache = new ListItemCache();
        var row = cache.Sync([("a", Item("web"))])[0];

        cache.Sync([("a", WithDetails("Up 2 minutes"))]);
        Assert.NotNull(row.Details);

        cache.Sync([("a", Item("web"))]);
        Assert.Null(row.Details);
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
