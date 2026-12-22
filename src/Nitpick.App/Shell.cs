using System.Diagnostics;

namespace Nitpick.App;

/// <summary>Opens files and folders with the user's default apps.</summary>
internal static class Shell
{
    internal static void Open(string path)
    {
        if (!Path.Exists(path))
            throw new FileNotFoundException($"{path} no longer exists.");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    /// <summary>Opens the captures folder. It does not exist before the first capture.</summary>
    /// <param name="folder">May contain environment variables.</param>
    internal static void OpenCaptures(string folder) =>
        Open(Directory.CreateDirectory(Environment.ExpandEnvironmentVariables(folder)).FullName);

    internal static void ShowInFolder(string file)
    {
        if (!File.Exists(file))
            throw new FileNotFoundException($"{file} no longer exists.");
        Process.Start("explorer.exe", $"/select,\"{file}\"").Dispose();
    }
}
