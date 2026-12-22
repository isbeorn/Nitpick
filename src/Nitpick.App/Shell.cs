using System.Diagnostics;

namespace Nitpick.App;

/// <summary>Opens files and folders with the user's default apps.</summary>
internal static class Shell
{
    internal static void Open(string path)
    {
        if (!Path.Exists(path))
            throw new FileNotFoundException(Strings.FormatNoLongerExists(path));
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    internal static void OpenWebsite(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    /// <summary>Opens a folder for captures. It does not exist before the first capture.</summary>
    /// <param name="folder">May contain environment variables.</param>
    internal static void OpenFolder(string folder) =>
        Open(Directory.CreateDirectory(Environment.ExpandEnvironmentVariables(folder)).FullName);

    internal static void ShowInFolder(string file)
    {
        if (!File.Exists(file))
            throw new FileNotFoundException(Strings.FormatNoLongerExists(file));
        Process.Start("explorer.exe", $"/select,\"{file}\"").Dispose();
    }
}
