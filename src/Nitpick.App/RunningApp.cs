using System.Diagnostics;

namespace Nitpick.App;

/// <summary>An open app the user can pick from a list.</summary>
/// <param name="Title">Title of its main window.</param>
/// <param name="Executable">Full path.</param>
internal sealed record RunningApp(string Title, string Executable)
{
    /// <summary>Host processes of Windows. Their path does not say which app is shown.</summary>
    private static readonly string[] Hosts = ["explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe"];

    /// <summary>Lists apps with a visible window, sorted by title.</summary>
    internal static List<RunningApp> List()
    {
        var apps = new List<RunningApp>();
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id != Environment.ProcessId
                    && process.MainWindowTitle is { Length: > 0 } title
                    && ForegroundApp.GetExecutable(process.MainWindowHandle) is { } executable
                    && !Hosts.Contains(Path.GetFileName(executable), StringComparer.OrdinalIgnoreCase))
                {
                    apps.Add(new RunningApp(title, executable));
                }
            }
        }

        return [.. apps.DistinctBy(a => a.Executable, StringComparer.OrdinalIgnoreCase).OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase)];
    }
}
