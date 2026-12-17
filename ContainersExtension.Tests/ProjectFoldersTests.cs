using System.IO;
using ContainersExtension.Commands;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;

namespace ContainersExtension.Tests;

public sealed class ProjectFoldersTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cmdpal-test-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Remap_MovesFilesInsideTheOldFolder_AndKeepsOthers()
    {
        var files = ProjectFolders.Remap(@"C:\src\shop", [@"C:\src\shop\compose.yaml", @"C:\src\shop\deploy\override.yaml", @"D:\shared\base.yaml"], @"C:\src\shop2");

        Assert.Equal([@"C:\src\shop2\compose.yaml", @"C:\src\shop2\deploy\override.yaml", @"D:\shared\base.yaml"], files);
    }

    [Fact]
    public void ChosenFolder_IsUsed_WhileTheLabelledFilesAreMissing_AndKeptAcrossRestarts()
    {
        var newDir = Directory.CreateDirectory(Path.Combine(_root, "shop2")).FullName;
        File.WriteAllText(Path.Combine(newDir, "compose.yaml"), "services: {}");
        var store = Path.Combine(_root, "folders.json");
        new ProjectFolders(store).Set("shop", newDir);

        var project = Assert.Single(ComposeProject.FromContainers([Container(@"C:\gone\shop")], new ProjectFolders(store)));

        Assert.Equal(newDir, project.WorkingDirectory);
        Assert.Equal([Path.Combine(newDir, "compose.yaml")], project.ConfigFiles);
        Assert.False(project.FolderMissing);
    }

    [Fact]
    public void ChosenFolder_IsForgotten_OnceTheLabelledFilesExistAgain()
    {
        var labelled = Directory.CreateDirectory(Path.Combine(_root, "shop")).FullName;
        File.WriteAllText(Path.Combine(labelled, "compose.yaml"), "services: {}");
        var store = Path.Combine(_root, "folders.json");
        new ProjectFolders(store).Set("shop", @"C:\elsewhere");

        var project = Assert.Single(ComposeProject.FromContainers([Container(labelled)], new ProjectFolders(store)));

        Assert.Equal(labelled, project.WorkingDirectory);
        Assert.Null(new ProjectFolders(store).Resolve("shop", @"C:\gone", [@"C:\gone\compose.yaml"]));
    }

    [Fact]
    public void MissingFolder_OffersChoosingTheNewFolderFirst()
    {
        var project = Assert.Single(ComposeProject.FromContainers([Container(@"C:\gone\shop")], new ProjectFolders(Path.Combine(_root, "none.json"))));

        Assert.True(project.FolderMissing);
        Assert.Equal("Choose the new project folder", ComposeCommands.For(project)[0].Title);
    }

    private static ContainerSummary Container(string workingDir) => new()
    {
        Id = "shop-web-1-id",
        Names = ["/shop-web-1"],
        State = "exited",
        Labels = new Dictionary<string, string>
        {
            [ContainerExtensions.ComposeProjectLabel] = "shop",
            [ContainerExtensions.ComposeWorkingDirLabel] = workingDir,
            [ContainerExtensions.ComposeConfigFilesLabel] = Path.Combine(workingDir, "compose.yaml"),
        },
    };
}
