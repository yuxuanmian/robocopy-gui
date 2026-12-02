using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace RobocopyGui;

internal static class ExplorerPasteShortcut
{
    private const string ClassId = "{6401A1F1-7D24-4FF4-AB30-92CAD74DF0A5}";
    private const string ClassPath = $@"Software\Classes\CLSID\{ClassId}";
    private const string ServerPath = $@"{ClassPath}\InprocServer32";
    private const string ExecutableValue = "Executable";
    private const string ExtensionName = "RobocopyGui.Explorer.dll";
    private const string RequestPrefix = "RobocopyGui-paste-";
    private const int MaxRequestBytes = 4 * 1024 * 1024;
    private static readonly string[] HandlerPaths =
    [
        @"Software\Classes\Directory\shellex\DragDropHandlers\RobocopyGui.PasteShortcut",
        @"Software\Classes\Folder\shellex\DragDropHandlers\RobocopyGui.PasteShortcut",
    ];

    internal static (bool Enabled, string? UnavailableReason) GetStatus()
    {
        using var server = Registry.CurrentUser.OpenSubKey(ServerPath);
        var registeredExecutable = server?.GetValue(ExecutableValue) as string;
        var enabled = registeredExecutable is not null;
        var unavailable = GetUnavailableReason();
        if (enabled && !string.Equals(registeredExecutable, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
        {
            unavailable = "已在另一程序路径注册。取消勾选后，可在当前位置重新启用。";
        }

        return (enabled, unavailable);
    }

    internal static void Register()
    {
        if (GetUnavailableReason() is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        var executable = ExplorerContextMenu.GetExecutable();
        try
        {
            using var server = Registry.CurrentUser.CreateSubKey(ServerPath);
            server.SetValue(string.Empty, Path.Combine(AppContext.BaseDirectory, ExtensionName));
            server.SetValue("ThreadingModel", "Apartment");

            foreach (var path in HandlerPaths)
            {
                using var handler = Registry.CurrentUser.CreateSubKey(path);
                handler.SetValue(string.Empty, ClassId);
            }

            server.SetValue(ExecutableValue, executable);
        }
        catch
        {
            Unregister();
            throw;
        }

        ExplorerContextMenu.NotifyExplorer();
    }

    internal static void Unregister()
    {
        // The DLL checks this value even when Explorer still has it loaded.
        using (var server = Registry.CurrentUser.OpenSubKey(ServerPath, writable: true))
        {
            server?.DeleteValue(ExecutableValue, throwOnMissingValue: false);
        }

        foreach (var path in HandlerPaths)
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }

        Registry.CurrentUser.DeleteSubKeyTree(ClassPath, throwOnMissingSubKey: false);
        ExplorerContextMenu.NotifyExplorer();
    }

    internal static (string Destination, string[] Paths) ReadRequest(string path)
    {
        path = Path.GetFullPath(path);
        var name = Path.GetFileNameWithoutExtension(path);
        var tempDirectory = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
        if (!string.Equals(Path.GetDirectoryName(path), tempDirectory, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase)
            || !name.StartsWith(RequestPrefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(name.AsSpan(RequestPrefix.Length), "N", out _))
        {
            throw new ArgumentException("资源管理器复制请求无效。");
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 4096, FileOptions.DeleteOnClose);
        if (stream.Length > MaxRequestBytes)
        {
            throw new ArgumentException("资源管理器复制请求过大。");
        }

        using var reader = new StreamReader(stream, Encoding.Unicode);
        if (reader.ReadLine() != "RobocopyGuiShellPaste/1" || reader.ReadLine() is not { } destination
            || !Path.IsPathFullyQualified(destination))
        {
            throw new ArgumentException("资源管理器复制请求无效。");
        }

        var paths = new List<string>();
        while (reader.ReadLine() is { } source)
        {
            if (!Path.IsPathFullyQualified(source))
            {
                throw new ArgumentException("资源管理器复制请求包含无效的文件路径。");
            }

            paths.Add(source);
        }

        if (paths.Count == 0)
        {
            throw new ArgumentException("资源管理器复制请求没有源文件。");
        }

        return (destination, paths.ToArray());
    }

    private static string? GetUnavailableReason()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100)
            || RuntimeInformation.OSArchitecture != Architecture.X64
            || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return "快捷键接管目前需要 Windows 11 24H2 或更新版本的 x64 程序和系统。";
        }

        if (ExplorerContextMenu.ApplicationExecutable is not { } executable)
        {
            return "请直接运行 RobocopyGui.exe 来设置快捷键接管。";
        }

        if (executable.Length >= 260)
        {
            return "请将程序移到较短的目录路径，再启用快捷键接管。";
        }

        return File.Exists(Path.Combine(AppContext.BaseDirectory, ExtensionName))
            ? null
            : "当前构建缺少资源管理器扩展，快捷键接管不可用。";
    }
}
