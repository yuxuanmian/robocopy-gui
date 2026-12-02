using System.Diagnostics;
using System.IO;
using System.Text;

namespace RobocopyGui;

internal static class RobocopyRunner
{
    internal static async Task<CopyResult> CopyAsync(
        string source,
        string destination,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(destination))
        {
            throw new ArgumentException("请输入源目录和目标目录。");
        }

        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException("源目录不存在或无法访问。");
        }

        var sourcePrefix = Path.EndsInDirectorySeparator(source) ? source : source + Path.DirectorySeparatorChar;
        if (source.Equals(destination, StringComparison.OrdinalIgnoreCase)
            || destination.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("目标目录不能是源目录或其子目录。");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var logDirectory = Path.Combine(Path.GetTempPath(), "RobocopyGui");
        Directory.CreateDirectory(logDirectory);
        var logPath = Path.Combine(logDirectory, $"copy-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.log");
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in new[]
                 {
                     source, destination, "/E", "/MT:8", "/R:1", "/W:1", "/XJ", "/SL",
                     "/NFL", "/NDL", "/NP", $"/UNILOG:{logPath}",
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (!overwrite)
        {
            startInfo.ArgumentList.Add("/XC");
            startInfo.ArgumentList.Add("/XN");
            startInfo.ArgumentList.Add("/XO");
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 Robocopy。");
        int? exitCode;
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            exitCode = process.ExitCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                // Robocopy finished between checking and stopping it.
            }

            await process.WaitForExitAsync();
            exitCode = null;
        }

        return File.Exists(logPath)
            ? new CopyResult(exitCode, logPath, await File.ReadAllTextAsync(logPath, Encoding.Unicode))
            : new CopyResult(exitCode, null, "Robocopy 未生成日志。");
    }
}

internal sealed record CopyResult(int? ExitCode, string? LogPath, string Log);
