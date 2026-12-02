using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace RobocopyGui;

internal static class ExplorerContextMenu
{
    private const string MenuKeyPath = @"Software\Classes\Directory\Background\shell\RobocopyGui.Paste";
    private const int AssociationsChanged = 0x08000000;
    private const uint IdList = 0;

    internal static void Register()
    {
        var executable = Environment.ProcessPath;
        if (executable is null || string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("请直接运行 RobocopyGui.exe 来注册右键菜单。");
        }

        // End the destination with a dot so a drive root's backslash cannot escape the closing quote.
        var commandLine = $"\"{executable}\" paste --destination \"%V\\.\"";
        using (var menu = Registry.CurrentUser.CreateSubKey(MenuKeyPath))
        {
            menu.SetValue("MUIVerb", "用 Robocopy 粘贴", RegistryValueKind.String);
            menu.SetValue("Icon", $"\"{executable}\",0", RegistryValueKind.String);
            using var command = menu.CreateSubKey("command");
            command.SetValue(string.Empty, commandLine, RegistryValueKind.String);
        }

        SHChangeNotify(AssociationsChanged, IdList, IntPtr.Zero, IntPtr.Zero);
    }

    internal static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(MenuKeyPath, throwOnMissingSubKey: false);
        SHChangeNotify(AssociationsChanged, IdList, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
