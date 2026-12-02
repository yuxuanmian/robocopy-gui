using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace RobocopyGui;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateIntegrationControls();
        SourceBox.Focus();
    }

    private void OnBrowseSource(object sender, RoutedEventArgs e) => ChooseFolder(SourceBox, "选择源目录");

    private void OnBrowseDestination(object sender, RoutedEventArgs e) => ChooseFolder(DestinationBox, "选择目标目录");

    private void ChooseFolder(TextBox field, string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (dialog.ShowDialog(this) == true)
        {
            field.Text = dialog.FolderName;
        }
    }

    private void OnStartCopy(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SourceBox.Text) || string.IsNullOrWhiteSpace(DestinationBox.Text))
        {
            MessageBox.Show(this, "请输入源目录和目标目录。", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        new CopyWindow(SourceBox.Text, DestinationBox.Text, OverwriteBox.IsChecked == true).Show();
    }

    private void OnShortcutChanged(object sender, RoutedEventArgs e)
    {
        UpdateIntegration(ShortcutBox.IsChecked == true
            ? ExplorerPasteShortcut.Register
            : ExplorerPasteShortcut.Unregister);
    }

    private void OnContextMenuChanged(object sender, RoutedEventArgs e)
    {
        UpdateIntegration(ContextMenuBox.IsChecked == true ? ExplorerContextMenu.Register : ExplorerContextMenu.Unregister);
    }

    private void UpdateIntegration(Action update)
    {
        try
        {
            update();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
                                      or InvalidOperationException)
        {
            MessageBox.Show(this, error.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        UpdateIntegrationControls();
    }

    private void UpdateIntegrationControls()
    {
        var shortcut = ExplorerPasteShortcut.GetStatus();
        ShortcutBox.IsChecked = shortcut.Enabled;
        ShortcutBox.IsEnabled = shortcut.Enabled || shortcut.UnavailableReason is null;
        ShortcutStatus.Text = shortcut.UnavailableReason
            ?? (shortcut.Enabled
                ? "已启用。关闭此窗口后，仍可从资源管理器发起任务。"
                : "已关闭。");
        ContextMenuBox.IsChecked = ExplorerContextMenu.IsRegistered();
        ContextMenuBox.IsEnabled = ExplorerContextMenu.ApplicationExecutable is not null;
    }
}
