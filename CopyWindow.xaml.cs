using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace RobocopyGui;

public partial class CopyWindow : Window
{
    private readonly string? _source;
    private readonly string _destination;
    private readonly bool _overwrite;
    private readonly string[]? _paths;
    private CancellationTokenSource? _cancellation;
    private bool _closeWhenStopped;
    private string? _logPath;

    internal CopyWindow(string? source, string destination, bool overwrite, string[]? paths = null)
    {
        InitializeComponent();
        _source = source;
        _destination = destination;
        _overwrite = overwrite;
        _paths = paths;
        SourceBox.Text = paths switch
        {
            null => source,
            [var path] => path,
            _ => $"已选中 {paths.Length} 个项目",
        };
        DestinationBox.Text = destination;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        var elapsed = Stopwatch.StartNew();
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clock.Tick += (_, _) => ShowElapsed(elapsed.Elapsed);
        clock.Start();

        try
        {
            StatusText.Text = "正在复制…";
            var result = await Task.Run(() => _paths is null
                ? RobocopyRunner.CopyAsync(_source!, _destination, _overwrite, cancellation.Token)
                : RobocopyRunner.PasteAsync(_paths, _destination, _overwrite, cancellation.Token));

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

            if (result.Statistics is { } statistics && result.ExitCode is not null)
            {
                var seconds = elapsed.Elapsed.TotalSeconds;
                var speed = seconds > 0 ? statistics.CopiedBytes / 1048576d / seconds : 0;
                StatisticsText.Text = $"文件  已复制 {statistics.CopiedFiles:N0} · 跳过 {statistics.SkippedFiles:N0} · "
                    + $"失败 {statistics.FailedFiles:N0} · 平均 {speed:N2} MiB/s";
                StatisticsText.Visibility = Visibility.Visible;
            }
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
            clock.Stop();
            ShowElapsed(elapsed.Elapsed);
            _cancellation = null;
            CopyProgress.Visibility = Visibility.Collapsed;
            CancelButton.IsEnabled = false;
            CloseButton.IsEnabled = true;
            if (_closeWhenStopped)
            {
                Close();
            }
        }
    }

    private void ShowElapsed(TimeSpan elapsed) => ElapsedText.Text = $"耗时 {elapsed.TotalSeconds:F1} 秒";

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        CancelButton.IsEnabled = false;
        StatusText.Text = "正在取消…";
        _cancellation?.Cancel();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_cancellation is not null)
        {
            e.Cancel = true;
            _closeWhenStopped = true;
            _cancellation.Cancel();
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
