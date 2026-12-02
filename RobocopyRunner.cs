using System.Diagnostics;
using System.IO;
using System.Text;

namespace RobocopyGui;

internal static class RobocopyRunner
{
    private sealed record CopyOperation(string Source, string Destination, IReadOnlyList<string>? Files = null);

    internal static Task<CopyResult> CopyAsync(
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

        if (source.Equals(destination, StringComparison.OrdinalIgnoreCase) || IsChildPath(source, destination))
        {
            throw new ArgumentException("目标目录不能是源目录或其子目录。");
        }

        return RunOperationsAsync([new CopyOperation(source, destination)], overwrite, cancellationToken);
    }

    internal static Task<CopyResult> PasteAsync(
        string[] paths,
        string destination,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (!Directory.Exists(destination))
        {
            throw new DirectoryNotFoundException("目标目录不存在或无法访问。");
        }

        var operations = new List<CopyOperation>();
        var filesByDirectory = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Path.IsPathFullyQualified(path))
            {
                throw new ArgumentException($"剪贴板中的项目不是有效的文件路径：{path}");
            }

            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var name = Path.GetFileName(source);
            if (name.Length == 0)
            {
                throw new ArgumentException($"无法将驱动器或共享根目录作为项目粘贴：{source}");
            }

            var target = Path.Combine(destination, name);
            if (source.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"无法将「{name}」粘贴回原位置。");
            }

            if ((File.GetAttributes(source) & FileAttributes.Directory) != 0)
            {
                if (IsChildPath(source, target))
                {
                    throw new ArgumentException($"无法将文件夹「{name}」粘贴进自身或其子目录。");
                }

                operations.Add(new CopyOperation(source, target));
                continue;
            }

            var parent = Path.GetDirectoryName(source)!;
            if (!filesByDirectory.TryGetValue(parent, out var files))
            {
                files = [];
                filesByDirectory.Add(parent, files);
            }

            files.Add(name);
        }

        foreach (var (source, files) in filesByDirectory)
        {
            // Leave room for the executable, switches and escaped paths in the Windows command line.
            var fileArgumentBudget = 24000 - source.Length - destination.Length;
            var batch = new List<string>();
            var batchLength = 0;
            foreach (var name in files)
            {
                var argumentLength = name.Length + 3;
                if (batch.Count > 0 && batchLength + argumentLength > fileArgumentBudget)
                {
                    operations.Add(new CopyOperation(source, destination, batch));
                    batch = [];
                    batchLength = 0;
                }

                batch.Add(name);
                batchLength += argumentLength;
            }

            operations.Add(new CopyOperation(source, destination, batch));
        }

        return RunOperationsAsync(operations, overwrite, cancellationToken);
    }

    private static bool IsChildPath(string parent, string path)
    {
        var prefix = Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<CopyResult> RunOperationsAsync(
        IReadOnlyList<CopyOperation> operations,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var logDirectory = Path.Combine(Path.GetTempPath(), "RobocopyGui");
        Directory.CreateDirectory(logDirectory);
        var logPath = Path.Combine(logDirectory, $"copy-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.log");

        int? exitCode = 0;
        foreach (var operation in operations)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                exitCode = null;
                break;
            }

            // Robocopy return codes combine flags such as copied, mismatched and failed.
            exitCode |= await RunRobocopyAsync(operation, logPath, overwrite, cancellationToken);
            if (exitCode is null)
            {
                break;
            }
        }

        if (!File.Exists(logPath))
        {
            return new CopyResult(exitCode, null, "Robocopy 未生成日志。", null);
        }

        var log = await File.ReadAllTextAsync(logPath, Encoding.Unicode);
        return new CopyResult(exitCode, logPath, log, CopyStatistics.FromLog(log));
    }

    private static async Task<int?> RunRobocopyAsync(
        CopyOperation operation,
        string logPath,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        startInfo.ArgumentList.Add(operation.Source);
        startInfo.ArgumentList.Add(operation.Destination);
        if (operation.Files is null)
        {
            startInfo.ArgumentList.Add("/E");
        }
        else
        {
            foreach (var name in operation.Files)
            {
                startInfo.ArgumentList.Add(name);
            }

            startInfo.ArgumentList.Add("/NODCOPY");
        }

        // Start with /UNILOG so the new file gets a UTF-16 BOM before later runs append to it.
        var logSwitch = File.Exists(logPath) ? "/UNILOG+" : "/UNILOG";
        foreach (var argument in new[]
                 {
                     "/MT:8", "/R:1", "/W:1", "/XJ", "/SL",
                     "/NFL", "/NDL", "/NP", "/BYTES", $"{logSwitch}:{logPath}",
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
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode;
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
            return null;
        }
    }
}

internal sealed record CopyResult(int? ExitCode, string? LogPath, string Log, CopyStatistics? Statistics);
