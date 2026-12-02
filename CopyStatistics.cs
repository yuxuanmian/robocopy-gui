using System.Globalization;
using System.Text.RegularExpressions;

namespace RobocopyGui;

internal sealed partial record CopyStatistics(long CopiedFiles, long SkippedFiles, long FailedFiles, long CopiedBytes)
{
    internal static CopyStatistics? FromLog(string log)
    {
        CopyStatistics? total = null;
        foreach (Match summary in SummaryRows().Matches(log))
        {
            var copied = Number(summary, "copied");
            var skipped = Number(summary, "skipped");
            var failed = Number(summary, "failed");
            var bytes = Number(summary, "bytes");
            total = total is null ? new(copied, skipped, failed, bytes) : new(
                total.CopiedFiles + copied, total.SkippedFiles + skipped, total.FailedFiles + failed,
                total.CopiedBytes + bytes);
        }

        return total;
    }

    private static long Number(Match summary, string name) =>
        long.Parse(summary.Groups[name].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    // Each summary has adjacent directory, file and byte rows. Labels vary with the Windows language.
    [GeneratedRegex("""
        ^[ \t]*[^:\r\n]{1,32}:[ \t]+[0-9]+(?:[ \t]+[0-9]+){5}[ \t]*\r?\n
        [ \t]*[^:\r\n]{1,32}:[ \t]+[0-9]+[ \t]+(?<copied>[0-9]+)[ \t]+(?<skipped>[0-9]+)[ \t]+[0-9]+[ \t]+(?<failed>[0-9]+)[ \t]+[0-9]+[ \t]*\r?\n
        [ \t]*[^:\r\n]{1,32}:[ \t]+[0-9]+[ \t]+(?<bytes>[0-9]+)(?:[ \t]+[0-9]+){4}[ \t]*\r?$
        """, RegexOptions.Multiline | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex SummaryRows();
}
