using System.Globalization;

namespace Nitpick.App;

/// <summary>Appends diagnostics to <c>nitpick.log</c>.</summary>
internal static class Log
{
    private const long MaximumSize = 1_000_000;
    private static readonly Lock Gate = new();

    internal static void Write(string message)
    {
        lock (Gate)
        {
            if (new FileInfo(AppPaths.Log) is { Exists: true, Length: > MaximumSize } log)
                log.Delete();
            File.AppendAllText(
                AppPaths.Log,
                string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}"));
        }
    }
}
