using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using ContainersExtension.Dock;
using ContainersExtension.Docker;
using ContainersExtension.Helpers;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using Windows.System;

namespace ContainersExtension.Commands;

internal sealed record ComposeProject(string Name, string? WorkingDirectory, IReadOnlyList<string> ConfigFiles, IReadOnlyList<ContainerSummary> Containers)
{
    public int RunningCount => Containers.Count(c => c.IsRunning());

    /// <summary>The project's compose files are known but none of them exist, usually because its folder moved.</summary>
    public bool FolderMissing => ConfigFiles.Count > 0 && !ConfigFiles.Any(File.Exists);

    public static IReadOnlyList<ComposeProject> FromContainers(IEnumerable<ContainerSummary> containers, ProjectFolders? folders = null) =>
        containers
            .Where(c => c.ComposeProject() is not null)
            .GroupBy(c => c.ComposeProject()!, StringComparer.Ordinal)
            .Select(g =>
            {
                var source = LocationSource([.. g]);
                var directory = source.Label(ContainerExtensions.ComposeWorkingDirLabel);
                var files = ConfigFilesOf(source);
                if ((folders ?? ProjectFolders.Instance).Resolve(g.Key, directory, files) is { } chosen)
                {
                    (directory, files) = chosen;
                }

                return new ComposeProject(g.Key, directory, files, g.ToList());
            })
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // Compose recreates only changed services, so after the project folder moves, unchanged containers keep the old path in their labels.
    private static ContainerSummary LocationSource(List<ContainerSummary> containers)
    {
        var newestFirst = containers.OrderByDescending(c => c.Created).ToList();
        if (newestFirst.Select(c => c.Label(ContainerExtensions.ComposeConfigFilesLabel)).Distinct().Count() == 1)
        {
            return newestFirst[0];
        }

        return newestFirst.FirstOrDefault(c => ConfigFilesOf(c) is { Length: > 0 } files && files.All(File.Exists)) ?? newestFirst[0];
    }

    private static string[] ConfigFilesOf(ContainerSummary c) =>
        (c.Label(ContainerExtensions.ComposeConfigFilesLabel) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

internal static class ComposeCommands
{
    private static readonly TimeSpan LongTimeout = TimeSpan.FromMinutes(15);

    public static ComposeProject? Find(string name) =>
        ComposeProject.FromContainers(DockerService.Instance.Containers).FirstOrDefault(p => p.Name == name);

    // Pages keep equivalent command objects across refreshes, so commands read the project's folder and files when invoked.
    private static ComposeProject Latest(ComposeProject project) => Find(project.Name) ?? project;

    public static List<CommandSpec> For(ComposeProject project)
    {
        var running = project.RunningCount;
        var specs = new List<CommandSpec>();
        if (project.FolderMissing)
        {
            specs.Add(new CommandSpec(new ChooseProjectFolderCommand(project), "Choose the new project folder", Icons.Folder));
        }

        specs.AddRange(
        [
            Up(project) with { Shortcut = CommandSpec.Ctrl(VirtualKey.U) },
            Cli(project, "Up and rebuild", "Rebuilding and starting", "Rebuilt and started", Icons.Build, needsFiles: true, ["up", "-d", "--build"]) with { Shortcut = CommandSpec.CtrlShift(VirtualKey.U) },
        ]);

        specs.Add(Toggle(project));
        if (running > 0 && running < project.Containers.Count)
        {
            specs.Add(Stop(project));
        }

        specs.Add(Cli(project, "Restart", "Restarting", "Restarted", Icons.Restart, needsFiles: false, ["restart"]) with { Shortcut = CommandSpec.Ctrl(VirtualKey.R) });
        specs.Add(Cli(project, "Pull images", "Pulling images for", "Pulled images for", Icons.Pull, needsFiles: true, ["pull"]));
        specs.Add(new(
            new ActionCommand("View logs", Icons.Logs, () => Terminal(Latest(project), ["logs", "-f", "--tail", "200"])),
            "View logs",
            Icons.Logs,
            CommandSpec.Ctrl(VirtualKey.L)));

        if (project.WorkingDirectory is { } dir)
        {
            specs.Add(FolderTerminal(project.Name, dir));
            specs.Add(new CommandSpec(
                new ActionCommand("Open folder", Icons.Folder, () => Open("explorer.exe", Latest(project).WorkingDirectory ?? dir)),
                "Open project folder",
                Icons.Folder,
                CommandSpec.Ctrl(VirtualKey.F)));
            specs.Add(new CommandSpec(
                new ActionCommand("Open in editor", Icons.Code, () => Open(SettingsManager.Instance.EditorCommand, Latest(project).WorkingDirectory ?? dir)),
                "Open in editor",
                Icons.Code,
                CommandSpec.CtrlShift(VirtualKey.E)));
            specs.Add(new CommandSpec(
                new ActionCommand("Copy path", Icons.Copy, () =>
                {
                    ClipboardHelper.SetText(Latest(project).WorkingDirectory ?? dir);
                    return CommandResult.ShowToast("Copied to clipboard");
                }),
                "Copy project path",
                Icons.Copy));
        }

        var down = Cli(project, "Down", "Removing", "Removed", Icons.Delete, needsFiles: false, ["down"]);
        specs.Add(down with
        {
            Command = new ConfirmCommand(
                (InvokableCommand)down.Command,
                $"Take down {project.Name}?",
                "Stops and removes the project's containers and networks. Volumes are kept."),
            Critical = true,
        });

        return specs;
    }

    /// <summary>Ctrl+S: Start while anything is stopped, Stop once everything runs.</summary>
    public static CommandSpec Toggle(ComposeProject project)
    {
        var spec = project.RunningCount < project.Containers.Count
            ? Cli(project, "Start", "Starting", "Started", Icons.Start, needsFiles: false, ["start"])
            : Stop(project);
        ((Command)spec.Command).Id = PinIds.Project(project.Name);
        return spec with { Shortcut = CommandSpec.Ctrl(VirtualKey.S) };
    }

    public static CommandSpec Up(ComposeProject project) =>
        Cli(project, "Up", "Starting", "Started", Icons.Up, needsFiles: true, ["up", "-d"]);

    private static CommandSpec Stop(ComposeProject project) =>
        Cli(project, "Stop", "Stopping", "Stopped", Icons.Stop, needsFiles: false, ["stop"]);

    public static CommandSpec FolderTerminal(string projectName, string fallbackDirectory) =>
        new(
            new ActionCommand("Open terminal", Icons.Shell, () =>
            {
                var directory = Find(projectName)?.WorkingDirectory ?? fallbackDirectory;
                if (!Directory.Exists(directory))
                {
                    return Toast.Error($"Folder not found: {directory}");
                }

                try
                {
                    TerminalLauncher.OpenFolder(projectName, directory);
                    return CommandResult.Dismiss();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    return Toast.Error($"Couldn't open a terminal: {ex.Message}");
                }
            }),
            "Open terminal in project folder",
            Icons.Shell,
            CommandSpec.Ctrl(VirtualKey.T));

    private static List<string> ProjectArgs(ComposeProject project, bool withFiles)
    {
        List<string> args = ["compose", "-p", project.Name];
        if (!withFiles)
        {
            return args;
        }

        var missing = project.ConfigFiles.Where(f => !File.Exists(f)).ToList();
        if (project.ConfigFiles.Count == 0 || missing.Count == project.ConfigFiles.Count)
        {
            throw new FileNotFoundException(project.ConfigFiles.Count == 0
                ? "The project's compose file location is unknown."
                : $"Compose file not found: {missing[0]}. If the project folder moved, use 'Choose the new project folder'.");
        }

        if (project.WorkingDirectory is { } dir)
        {
            args.Add("--project-directory");
            args.Add(dir);
        }

        foreach (var file in project.ConfigFiles.Except(missing))
        {
            args.Add("-f");
            args.Add(file);
        }

        return args;
    }

    private static CommandSpec Cli(ComposeProject project, string title, string progressVerb, string doneVerb, IconInfo icon, bool needsFiles, string[] verbArgs)
    {
        var command = new ActionCommand(title, icon, () =>
            Toast.Run(
                async () =>
                {
                    var current = Latest(project);
                    var args = ProjectArgs(current, needsFiles);
                    args.AddRange(verbArgs);
                    var result = await DockerCli.RunAsync([.. args], current.WorkingDirectory, LongTimeout, CancellationToken.None).ConfigureAwait(false);
                    if (!result.Succeeded)
                    {
                        throw new InvalidOperationException(result.Message);
                    }

                    return $"{doneVerb} {project.Name}";
                },
                $"docker compose {verbArgs[0]} failed for {project.Name}",
                DockerResource.Containers,
                $"{progressVerb} {project.Name}…"));

        return new CommandSpec(command, title, icon);
    }

    private static CommandResult Terminal(ComposeProject project, string[] verbArgs)
    {
        try
        {
            TerminalLauncher.RunDocker($"{project.Name} — logs", [.. ProjectArgs(project, withFiles: false), .. verbArgs], project.WorkingDirectory);
            return CommandResult.Dismiss();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return Toast.Error($"Couldn't open a terminal: {ex.Message}");
        }
    }

    private static CommandResult Open(string program, string directory)
    {
        if (!Directory.Exists(directory))
        {
            return Toast.Error($"Folder not found: {directory}");
        }

        return ShellHelpers.OpenInShell(program, TerminalLauncher.Quote(directory), directory, ShellHelpers.ShellRunAsType.None, program != "explorer.exe")
            ? CommandResult.Dismiss()
            : ShowFailure(program);
    }

    private static CommandResult ShowFailure(string program) =>
        Toast.Error($"Couldn't start '{program}'. Check the editor command in the extension settings.");
}

/// <summary>Lets the user point a project whose folder moved at its new folder.</summary>
internal sealed partial class ChooseProjectFolderCommand : InvokableCommand
{
    private readonly ComposeProject _project;

    public ChooseProjectFolderCommand(ComposeProject project)
    {
        _project = project;
        Name = "Choose folder";
        Icon = Icons.Folder;
    }

    public override ICommandResult Invoke()
    {
        string? folder;
        try
        {
            // A renamed folder usually sits next to the old one.
            folder = FolderDialog.Pick($"New folder for {_project.Name}", Path.GetDirectoryName(_project.WorkingDirectory));
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
        {
            return Toast.Error($"Couldn't open the folder picker: {ex.Message}");
        }

        if (string.IsNullOrEmpty(folder))
        {
            return CommandResult.KeepOpen();
        }

        var files = ProjectFolders.Remap(_project.WorkingDirectory, _project.ConfigFiles, folder);
        if (!files.Any(File.Exists))
        {
            return Toast.Error($"{Path.GetFileName(files[0])} not found in {folder}");
        }

        ProjectFolders.Instance.Set(_project.Name, folder);
        DockerService.Instance.RequestRefresh(DockerResource.Containers);
        return Toast.Show($"{_project.Name} now uses {folder}", Icons.Success);
    }
}
