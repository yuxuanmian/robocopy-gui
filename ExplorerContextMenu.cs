using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RobocopyGui;

internal static class ExplorerContextMenu
{
    private const string MenuKeyPath = @"Software\Classes\Directory\Background\shell\RobocopyGui.Paste";
    private const int AssociationsChanged = 0x08000000;
    private const uint Flush = 0x1000;

    internal static bool IsRegistered()
    {
        using var command = Registry.CurrentUser.OpenSubKey($@"{MenuKeyPath}\command");
        return ApplicationExecutable is { } executable
            && string.Equals(command?.GetValue(null) as string, GetCommand(executable), StringComparison.OrdinalIgnoreCase);
    }

    internal static void Register()
    {
        var executable = GetExecutable();
        using (var menu = Registry.CurrentUser.CreateSubKey(MenuKeyPath))
        {
            menu.SetValue("MUIVerb", "用 Robocopy 粘贴", RegistryValueKind.String);
            menu.SetValue("Icon", $"\"{executable}\",0", RegistryValueKind.String);
            using var command = menu.CreateSubKey("command");
            command.SetValue(string.Empty, GetCommand(executable), RegistryValueKind.String);
        }

        NotifyExplorer();
    }

    internal static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(MenuKeyPath, throwOnMissingSubKey: false);
        NotifyExplorer();
    }

    internal static string? ApplicationExecutable =>
        Environment.ProcessPath is { } path
        && !string.Equals(Path.GetFileName(path), "dotnet.exe", StringComparison.OrdinalIgnoreCase) ? path : null;

    internal static string GetExecutable() => ApplicationExecutable
        ?? throw new InvalidOperationException("请直接运行 RobocopyGui.exe 来设置资源管理器集成。");

    private static string GetCommand(string executable)
    {
        // End the destination with a dot so a drive root's backslash cannot escape the closing quote.
        return $"\"{executable}\" paste --destination \"%V\\.\"";
    }

    internal static void NotifyExplorer() => SHChangeNotify(AssociationsChanged, Flush, IntPtr.Zero, IntPtr.Zero);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
