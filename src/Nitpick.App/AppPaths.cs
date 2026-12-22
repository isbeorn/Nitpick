namespace Nitpick.App;

/// <summary>Where Nitpick keeps its own files.</summary>
internal static class AppPaths
{
    private const string SettingsName = "settings.json";

    /// <summary>
    /// The folder of the executable if it contains <c>settings.json</c>, which makes the app portable.
    /// Otherwise <c>%LOCALAPPDATA%\Nitpick</c>.
    /// </summary>
    internal static string Data { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, SettingsName))
        ? AppContext.BaseDirectory
        : Directory.CreateDirectory(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nitpick")).FullName;

    internal static string Settings { get; } = Path.Combine(Data, SettingsName);

    internal static string EditorPreferences { get; } = Path.Combine(Data, "editor.json");

    internal static string Log { get; } = Path.Combine(Data, "nitpick.log");

    /// <summary>Information about original recordings that were not exported yet.</summary>
    internal static string Recordings { get; } = Path.Combine(Data, "Recordings");

    internal static string Thumbnail { get; } = Path.Combine(Data, "thumbnail.jpg");

    /// <summary>Expands environment variables. Relative paths start at the app's own folder.</summary>
    internal static string Resolve(string path) =>
        Path.GetFullPath(Environment.ExpandEnvironmentVariables(path), AppContext.BaseDirectory);
}
