using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;

namespace RobocopyGui;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        switch (e.Args)
        {
            case ["register-menu"]:
                RunMenuCommand(ExplorerContextMenu.Register);
                return;
            case ["unregister-menu"]:
                RunMenuCommand(ExplorerContextMenu.Unregister);
                return;
        }

        try
        {
            MainWindow = e.Args switch
            {
                [] => new MainWindow(),
                ["copy", "--source", var source, "--destination", var destination] => new CopyWindow(source, destination, false),
                ["copy", "--destination", var destination, "--source", var source] => new CopyWindow(source, destination, false),
                ["paste", "--destination", var destination] => new CopyWindow(null, destination, false, ReadClipboardPaths()),
                ["shell-paste", "--request", var requestPath] => OpenShellCopy(requestPath),
                _ => throw new ArgumentException(
                    "用法：RobocopyGui.exe copy --source <源目录> --destination <目标目录>\n"
                    + "或 RobocopyGui.exe paste --destination <目标目录>\n"
                    + "用 register-menu 注册右键菜单，用 unregister-menu 移除。"),
            };
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(error.Message, "Robocopy GUI", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(2);
            return;
        }

        MainWindow.Show();
    }

    private static CopyWindow OpenShellCopy(string requestPath)
    {
        var (destination, paths) = ExplorerPasteShortcut.ReadRequest(requestPath);
        return new CopyWindow(null, destination, false, paths);
    }

    private void RunMenuCommand(Action command)
    {
        var exitCode = 0;
        try
        {
            command();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
                                          or InvalidOperationException)
        {
            MessageBox.Show($"无法更新资源管理器菜单：{error.Message}", "Robocopy GUI",
                MessageBoxButton.OK, MessageBoxImage.Error);
            exitCode = 1;
        }

        Shutdown(exitCode);
    }

    private static string[] ReadClipboardPaths()
    {
        const string preferredDropEffect = "Preferred DropEffect";
        const uint dropEffectMove = 2;

        try
        {
            if (Clipboard.GetDataObject() is not ITypedDataObject clipboard
                || !clipboard.TryGetData<string[]>(DataFormats.FileDrop, autoConvert: false, out var paths)
                || paths.Length == 0)
            {
                throw new ArgumentException("剪贴板中没有可复制的文件或文件夹。请在资源管理器中选中项目并按 Ctrl+C。");
            }

            if (clipboard.GetDataPresent(preferredDropEffect, autoConvert: false))
            {
                if (!clipboard.TryGetData<MemoryStream>(preferredDropEffect, autoConvert: false, out var effect)
                    || effect.Length < sizeof(uint))
                {
                    throw new ArgumentException("无法识别剪贴板中的文件操作。请重新按 Ctrl+C 后再试。");
                }

                using var reader = new BinaryReader(effect);
                if ((reader.ReadUInt32() & dropEffectMove) != 0)
                {
                    throw new ArgumentException("剪贴板中的项目已剪切。请使用系统粘贴完成移动。");
                }
            }

            return paths;
        }
        catch (ExternalException error)
        {
            throw new ArgumentException("无法读取剪贴板，请稍后再试。", error);
        }
    }
}
