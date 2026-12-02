using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace RobocopyGui;

public partial class MainWindow : Window
{
    private readonly bool _startAutomatically;
    private readonly string[]? _clipboardPaths;
    private CancellationTokenSource? _copyCancellation;
    private bool _closeWhenStopped;
    private string? _logPath;

    public MainWindow(string? source, string? destination, string[]? clipboardPaths = null)
    {
        InitializeComponent();
        SourceBox.Text = source ?? string.Empty;
        DestinationBox.Text = destination ?? string.Empty;
        _startAutomatically = source is not null || clipboardPaths is not null;
        _clipboardPaths = clipboardPaths;

        if (clipboardPaths is not null)
        {
            HeadingText.Text = "粘贴文件和文件夹";
            DescriptionText.Text = "将剪贴板中的文件和文件夹复制到目标目录。";
            SourceLabel.Content = "剪贴板";
            SourceBox.Text = clipboardPaths.Length == 1 ? clipboardPaths[0] : $"已选中 {clipboardPaths.Length} 个项目";
            SourceBox.IsReadOnly = true;
            SourceBrowseButton.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnWindowLoaded;
        if (_startAutomatically)
        {
            var task = await Dispatcher.InvokeAsync(StartCopyAsync, DispatcherPriority.Background);
            await task;
        }
        else
        {
            SourceBox.Focus();
        }
    }

    private void OnBrowseSource(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择源目录" };
        if (dialog.ShowDialog(this) == true)
        {
            SourceBox.Text = dialog.FolderName;
        }
    }

    private void OnBrowseDestination(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择目标目录" };
        if (dialog.ShowDialog(this) == true)
        {
            DestinationBox.Text = dialog.FolderName;
        }
    }

    private async void OnStart(object sender, RoutedEventArgs e) => await StartCopyAsync();

    private async Task StartCopyAsync()
    {
        if (_copyCancellation is not null)
        {
            return;
        }

        var source = SourceBox.Text;
        var destination = DestinationBox.Text;
        var overwrite = OverwriteBox.IsChecked == true;
        using var cancellation = new CancellationTokenSource();
        _copyCancellation = cancellation;
        _logPath = null;
        OpenLogButton.IsEnabled = false;
        LogBox.Clear();
        StatusText.Text = "正在执行复制任务…";
        SetRunning(true);

        try
        {
            var result = await Task.Run(() => _clipboardPaths is null
                ? RobocopyRunner.CopyAsync(source, destination, overwrite, cancellation.Token)
                : RobocopyRunner.PasteAsync(_clipboardPaths, destination, overwrite, cancellation.Token));

            _logPath = result.LogPath;
            OpenLogButton.IsEnabled = _logPath is not null;
            LogBox.Text = result.Log;
            LogBox.ScrollToEnd();
            StatusText.Text = result.ExitCode switch
            {
                null => "任务已取消。",
                >= 8 => $"至少有一项复制失败（返回码 {result.ExitCode}）。",
                _ => $"任务完成（返回码 {result.ExitCode}）。",
            };
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            StatusText.Text = "任务已取消。";
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException
                                          or Win32Exception or InvalidOperationException)
        {
            StatusText.Text = error.Message;
        }
        finally
        {
            _copyCancellation = null;
            SetRunning(false);
            if (_closeWhenStopped)
            {
                Close();
            }
        }
    }

    private void SetRunning(bool running)
    {
        SourceBox.IsEnabled = !running;
        DestinationBox.IsEnabled = !running;
        SourceBrowseButton.IsEnabled = !running;
        DestinationBrowseButton.IsEnabled = !running;
        OverwriteBox.IsEnabled = !running;
        StartButton.IsEnabled = !running;
        CancelButton.IsEnabled = running;
        CopyProgress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        StatusText.Text = "正在取消…";
        _copyCancellation?.Cancel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_copyCancellation is not null)
        {
            e.Cancel = true;
            _closeWhenStopped = true;
            _copyCancellation.Cancel();
        }
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (_logPath is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(_logPath) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception error)
        {
            StatusText.Text = $"无法打开日志：{error.Message}";
        }
    }
}
