using System.Collections.Generic;
using System.Linq;
using ContainersExtension.Commands;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Windows.System;

namespace ContainersExtension.Tests;

public class PinTests
{
    [Theory]
    [InlineData("container:web-1", (int)PinKind.Container, "web-1")]
    [InlineData("compose:shop", (int)PinKind.Project, "shop")]
    [InlineData("compose-page:shop", (int)PinKind.ProjectPage, "shop")]
    [InlineData("container:a:b", (int)PinKind.Container, "a:b")]
    public void TryParse_ReadsWhatTheIdHelpersWrite(string id, int kind, string name)
    {
        Assert.True(PinIds.TryParse(id, out var parsedKind, out var parsedName));
        Assert.Equal((PinKind)kind, parsedKind);
        Assert.Equal(name, parsedName);
    }

    [Theory]
    [InlineData("docker.containers")]
    [InlineData("container:")]
    [InlineData("")]
    public void TryParse_RejectsOtherIds(string id) => Assert.False(PinIds.TryParse(id, out _, out _));

    [Fact]
    public void SetDockId_StoresTheIdUnderTheDockProperty()
    {
        var item = new ListItem(new NoOpCommand { Id = "compose-page:shop" });

        PinIds.SetDockId(item, "compose:shop");

        Assert.Equal("compose:shop", item.GetProperties()["Microsoft.CommandPalette.DockCommandId"]);
    }

    [Fact]
    public void ContainerPrimary_HasTheNameBasedPinId_ForStartAndStop()
    {
        Assert.Equal("container:web-1", ContainerCommands.Primary(Container("web-1", "running")).Command.Id);
        Assert.Equal("container:web-1", ContainerCommands.Primary(Container("web-1", "exited")).Command.Id);
    }

    [Theory]
    [InlineData(new[] { "exited", "exited" }, "Start")]
    [InlineData(new[] { "running", "exited" }, "Start")]
    [InlineData(new[] { "running", "running" }, "Stop")]
    public void ComposeToggle_StartsUntilEverythingRuns_WithTheProjectPinId(string[] states, string expected)
    {
        var project = Project("shop", states);

        var toggle = ComposeCommands.Toggle(project);

        Assert.Equal(expected, toggle.Title);
        Assert.Equal("compose:shop", toggle.Command.Id);
        Assert.Single(ComposeCommands.For(project), s => s.Command.Id == "compose:shop");
    }

    [Fact]
    public void ComposeFor_PartlyRunningProject_OffersStartAndStop()
    {
        var titles = ComposeCommands.For(Project("shop", ["running", "exited"])).Select(s => s.Title).ToList();

        Assert.Contains("Start", titles);
        Assert.Contains("Stop", titles);
    }

    [Fact]
    public void ComposeFor_OffersUpAndRebuild_RightAfterUp()
    {
        var specs = ComposeCommands.For(Project("shop", ["exited"]));

        Assert.Equal(["Up", "Up and rebuild"], specs.Take(2).Select(s => s.Title));
        Assert.Equal(CommandSpec.CtrlShift(VirtualKey.U), specs[1].Shortcut);
    }

    private static ContainerSummary Container(string name, string state, string? project = null) => new()
    {
        Id = name + "-id",
        Names = ["/" + name],
        State = state,
        Labels = project is null ? null : new Dictionary<string, string> { ["com.docker.compose.project"] = project },
    };

    private static ComposeProject Project(string name, string[] states) =>
        ComposeProject.FromContainers(states.Select((s, i) => Container($"{name}-{i}", s, name))).Single();
}
