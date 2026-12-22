using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Nitpick.Capture;

namespace Nitpick.App;

/// <summary>Decides whether an executable is a game and what the game is called.</summary>
internal sealed partial class GameLibrary
{
    private static readonly string EpicManifests = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");

    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns the process of the fullscreen game that has the focus, or null.</summary>
    internal int? FindFullscreenGame(IReadOnlyList<GameOverride> overrides) =>
        ForegroundApp.Inspect(MonitorEnumerator.GetMonitors()) is { IsFullscreen: true } app && Identify(app, overrides) is not null
            ? app.ProcessId
            : null;

    /// <summary>Returns the game an app is, or null. A broken launcher file must not prevent a capture.</summary>
    internal GameIdentity? Identify(ForegroundApp? app, IReadOnlyList<GameOverride> overrides)
    {
        if (app?.Executable is not { } executable)
            return null;

        try
        {
            return Identify(executable, overrides);
        }
        catch (Exception exception)
        {
            Log.Write($"Game detection failed for {executable}: {exception}");
            return null;
        }
    }

    /// <summary>Returns the game an executable belongs to, or null for other apps.</summary>
    internal GameIdentity? Identify(string executable, IReadOnlyList<GameOverride> overrides)
    {
        GameOverride? custom = overrides.FirstOrDefault(o => o.Matches(executable));
        if (custom is { IsGame: false })
            return null;

        string? name = custom is null ? FindName(executable) : custom.Name ?? DetectName(executable);
        return name is null ? null : new GameIdentity(name, custom?.Curve, custom?.Hindsight ?? true);
    }

    /// <summary>The name used for an executable that is known to be a game.</summary>
    internal string DetectName(string executable) => FindName(executable) ?? DescribeExecutable(executable);

    /// <summary>Looks up launchers first and falls back to Windows' own list and engine files.</summary>
    private string? FindName(string executable)
    {
        if (_names.TryGetValue(executable, out string? known))
            return known;

        string? name = FindSteam(executable)
            ?? FindEpic(executable)
            ?? FindGog(executable)
            ?? FindXbox(executable)
            ?? (IsKnownToWindows(executable) || LooksLikeGameEngine(executable) ? DescribeExecutable(executable) : null);

        // Only hits are remembered: Windows can add a new game to its list while Nitpick runs.
        if (name is not null)
            _names[executable] = name;
        return name;
    }

    #region Sources

    private static string? FindSteam(string executable)
    {
        Match match = SteamPath().Match(executable);
        if (!match.Success)
            return null;

        string folder = match.Groups["folder"].Value;
        foreach (string manifest in Directory.EnumerateFiles(match.Groups["library"].Value, "appmanifest_*.acf"))
        {
            string text = File.ReadAllText(manifest);
            if (string.Equals(ReadAcf(text, "installdir"), folder, StringComparison.OrdinalIgnoreCase))
                return ReadAcf(text, "name") ?? folder;
        }

        return folder;
    }

    private static string? FindEpic(string executable)
    {
        if (!Directory.Exists(EpicManifests))
            return null;

        foreach (string manifest in Directory.EnumerateFiles(EpicManifests, "*.item"))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.TryGetProperty("InstallLocation", out JsonElement location)
                && document.RootElement.TryGetProperty("DisplayName", out JsonElement name)
                && IsInside(executable, location.GetString()))
            {
                return name.GetString();
            }
        }

        return null;
    }

    private static string? FindGog(string executable)
    {
        using RegistryKey? games = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        foreach (string id in games?.GetSubKeyNames() ?? [])
        {
            using RegistryKey? game = games!.OpenSubKey(id);
            if (IsInside(executable, game?.GetValue("path") as string))
                return game!.GetValue("gameName") as string;
        }

        return null;
    }

    private static string? FindXbox(string executable) =>
        XboxPath().Match(executable) is { Success: true } match ? match.Groups["folder"].Value : null;

    /// <summary>Windows records every executable that Game Bar recognized as a game.</summary>
    private static bool IsKnownToWindows(string executable)
    {
        using RegistryKey? entries = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        foreach (string id in entries?.GetSubKeyNames() ?? [])
        {
            using RegistryKey? entry = entries!.OpenSubKey(id);
            if (executable.Equals(entry?.GetValue("MatchedExeFullPath") as string, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool LooksLikeGameEngine(string executable) =>
        executable.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase)
        || File.Exists(Path.Combine(Path.GetDirectoryName(executable)!, "UnityPlayer.dll"));

    #endregion

    #region Helpers

    /// <summary>Uses the product name from the file, unless it only names the engine.</summary>
    private static string DescribeExecutable(string executable)
    {
        string? product = File.Exists(executable) ? FileVersionInfo.GetVersionInfo(executable).ProductName?.Trim() : null;
        bool useful = !string.IsNullOrEmpty(product)
            && !product.StartsWith("Unreal", StringComparison.OrdinalIgnoreCase)
            && !product.StartsWith("Unity", StringComparison.OrdinalIgnoreCase)
            && !product.Equals("BootstrapPackagedGame", StringComparison.OrdinalIgnoreCase);
        return useful ? product! : ShippingSuffix().Replace(Path.GetFileNameWithoutExtension(executable), "");
    }

    private static bool IsInside(string executable, string? folder) =>
        !string.IsNullOrEmpty(folder)
        && executable.StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    private static string? ReadAcf(string text, string key)
    {
        Match match = Regex.Match(text, $"\"{key}\"\\s+\"(?<value>[^\"]*)\"");
        return match.Success ? match.Groups["value"].Value : null;
    }

    [GeneratedRegex(@"^(?<library>.+\\steamapps)\\common\\(?<folder>[^\\]+)\\", RegexOptions.IgnoreCase)]
    private static partial Regex SteamPath();

    [GeneratedRegex(@"\\XboxGames\\(?<folder>[^\\]+)\\Content\\", RegexOptions.IgnoreCase)]
    private static partial Regex XboxPath();

    [GeneratedRegex(@"-Win64-Shipping$", RegexOptions.IgnoreCase)]
    private static partial Regex ShippingSuffix();

    #endregion
}
