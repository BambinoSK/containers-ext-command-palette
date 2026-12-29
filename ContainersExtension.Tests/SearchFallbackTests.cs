using System.Collections.Generic;
using System.Linq;
using ContainersExtension.Commands;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Pages;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Tests;

public class SearchFallbackTests
{
    [Fact]
    public void BestMatch_CountsTheProjectsContainers_IgnoringCase()
    {
        ContainerSummary[] containers =
        [
            Container("web", "running", "Shop"),
            Container("db", "exited", "Shop"),
            Container("shop-standalone", "running"),
        ];

        Assert.Equal(("Shop", 1, 2), ComposeProjectFallbackItem.BestMatch(containers, "sho"));
    }

    [Theory]
    [InlineData("web")]
    [InlineData("standalone")]
    public void BestMatch_IgnoresContainerNames(string query)
    {
        ContainerSummary[] containers = [Container("web", "running", "shop"), Container("standalone", "running")];

        Assert.Null(ComposeProjectFallbackItem.BestMatch(containers, query));
    }

    [Theory]
    [InlineData("shop", "shop-old")]
    [InlineData("api", "api-tests")]
    public void BestMatch_PrefersPrefixThenRunningThenShortest(string query, string expected)
    {
        ContainerSummary[] containers =
        [
            Container("a", "running", "my-shop"),
            Container("b", "exited", "shop"),
            Container("c", "running", "shop-old"),
            Container("d", "running", "api-tests"),
            Container("e", "running", "api-integration"),
        ];

        Assert.Equal(expected, ComposeProjectFallbackItem.BestMatch(containers, query)?.Name);
    }

    [Fact]
    public void Fallbacks_KeepTheirCommandId_WhateverTheyShow()
    {
        var project = new ComposeProjectFallbackItem();
        var container = new ContainerFallbackItem();
        Assert.Equal(ComposeProjectFallbackItem.FallbackId, project.Command!.Id);
        Assert.Equal(ContainerFallbackItem.FallbackId, container.Command!.Id);

        project.Show(Project("shop", "running", "exited"));
        container.Show(Container("web", "running"));
        Assert.Equal(ComposeProjectFallbackItem.FallbackId, project.Command.Id);
        Assert.Equal(ContainerFallbackItem.FallbackId, container.Command.Id);
        Assert.Equal("Open", project.Command.Name);
        Assert.Equal("Show actions", container.Command.Name);

        project.Clear();
        container.Clear();
        Assert.Equal(ComposeProjectFallbackItem.FallbackId, project.Command.Id);
        Assert.Equal(ContainerFallbackItem.FallbackId, container.Command.Id);
    }

    [Fact]
    public void Show_OffersTheSameActionsAsTheProjectsPage()
    {
        var shop = Project("shop", "running", "exited");
        var item = new ComposeProjectFallbackItem();

        item.Show(shop);

        Assert.Equal(ComposeCommands.For(shop).Select(s => s.Title), item.MoreCommands.Cast<CommandContextItem>().Select(c => c.Title));
        Assert.Equal(PinIds.Project("shop"), item.GetProperties()["Microsoft.CommandPalette.DockCommandId"]);

        item.Clear();
        Assert.Empty(item.MoreCommands);
        Assert.Empty(item.Title);
    }

    [Fact]
    public void Show_Container_OffersStartOrStopThenThePageActions()
    {
        var web = Container("web", "running", "shop");
        var item = new ContainerFallbackItem();

        item.Show(web);

        Assert.Equal(["Stop", .. ContainerCommands.Secondary(web).Select(s => s.Title)], item.MoreCommands.Cast<CommandContextItem>().Select(c => c.Title));
        Assert.Equal(PinIds.Container("web"), item.GetProperties()["Microsoft.CommandPalette.DockCommandId"]);
    }

    [Fact]
    public void Show_Container_KeepsTheMenuUntilTheContainerChanges()
    {
        var item = new ContainerFallbackItem();
        item.Show(Container("web", "running"));
        var menu = item.MoreCommands;

        item.Show(Container("web", "running"));
        Assert.Same(menu, item.MoreCommands);

        item.Show(Container("web", "exited"));
        Assert.Equal("Start", ((CommandContextItem)item.MoreCommands[0]).Title);
        Assert.StartsWith("Docker container · exited", item.Subtitle);
    }

    private static ComposeProject Project(string name, params string[] states) =>
        ComposeProject.FromContainers(states.Select((s, i) => Container($"{name}-{i}", s, name))).Single();

    private static ContainerSummary Container(string name, string state, string? project = null) => new()
    {
        Id = name + "-id",
        Names = ["/" + name],
        State = state,
        Labels = project is null ? null : new Dictionary<string, string> { [ContainerExtensions.ComposeProjectLabel] = project },
    };
}
