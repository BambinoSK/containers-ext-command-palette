using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ContainersExtension.Helpers;

internal static class CommandItemExtensions
{
    /// <summary>
    /// Shows <paramref name="command"/> under <paramref name="id"/>. The name is set last because Command Palette
    /// labels a changed command's Ctrl+K entry with the row's title until the command's name changes.
    /// </summary>
    public static void ReplaceCommand(this CommandItem item, Command command, string id)
    {
        if (ReferenceEquals(item.Command, command))
        {
            return;
        }

        var name = command.Name;
        command.Id = id;
        command.Name = string.Empty;
        item.Command = command;
        command.Name = name;
    }
}
