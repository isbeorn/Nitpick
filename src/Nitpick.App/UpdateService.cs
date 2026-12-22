using System.Runtime.InteropServices;
using Velopack;
using Velopack.Sources;

namespace Nitpick.App;

/// <summary>
/// Looks for new versions among the GitHub releases, and offers or installs them. Belongs to the UI thread.
/// </summary>
internal sealed class UpdateService : IDisposable
{
    private const string Repository = "https://github.com/rootdarkarchon/Nitpick";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

    /// <summary>How long the user has to be away before Nitpick restarts by itself.</summary>
    private static readonly TimeSpan AwayTime = TimeSpan.FromMinutes(5);

    /// <summary>Reads the files of the latest release. GitHub's API allows only a few requests per network and hour.</summary>
    private readonly UpdateManager _manager = new(new SimpleWebSource($"{Repository}/releases/latest/download"));
    private readonly SettingsService _settings;
    private readonly Notifier _notifier;
    private readonly Func<bool> _mayNotify;
    private readonly Func<Task<bool>> _mayRestart;
    private readonly Func<Action, Task> _exit;
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60_000 };

    private UpdateInfo? _found;
    private string? _announced;
    private DateTime _nextCheck = DateTime.MinValue;

    /// <summary>After a failure, nothing is tried until then.</summary>
    private DateTime _pausedUntil = DateTime.MinValue;
    private bool _busy;

    /// <param name="mayNotify">Whether a notification does not disturb a game or a recording.</param>
    /// <param name="mayRestart">Whether nothing is open or running that a restart would interrupt.</param>
    /// <param name="exit">Exits the app and runs an action just before. The user can still cancel that.</param>
    internal UpdateService(
        SettingsService settings, Notifier notifier, Func<bool> mayNotify, Func<Task<bool>> mayRestart, Func<Action, Task> exit)
    {
        _settings = settings;
        _notifier = notifier;
        _mayNotify = mayNotify;
        _mayRestart = mayRestart;
        _exit = exit;
        _timer.Tick += (_, _) => Work();
        _timer.Enabled = IsAvailable;
    }

    /// <summary>The version of this app, without the commit it was built from.</summary>
    internal static string Version { get; } = Application.ProductVersion.Split('+')[0];

    /// <summary>Whether this copy can be updated. Development builds cannot.</summary>
    internal bool IsAvailable => _manager.IsInstalled;

    /// <summary>The version that can be installed, or null.</summary>
    internal string? NewVersion => _found?.TargetFullRelease.Version.ToString();

    public void Dispose() => _timer.Dispose();

    /// <summary>Opens the release notes of a version.</summary>
    internal static void ShowNotes(string version) => Shell.OpenWebsite($"{Repository}/releases/tag/v{version}");

    /// <summary>Checks at once. Can be called from any thread.</summary>
    /// <returns>The result as a sentence for the user.</returns>
    internal Task<string> CheckNowAsync()
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(async _ =>
        {
            try
            {
                await CheckAsync();
                result.SetResult(NewVersion is { } version
                    ? $"Nitpick {version} is available. The menu of the tray icon installs it."
                    : $"Nitpick {Version} is the newest version.");
            }
            catch (Exception exception)
            {
                Log.Write($"Checking for updates failed: {exception}");
                result.SetResult($"Nitpick could not check for updates. {exception.Message}");
            }
        }, null);
        return result.Task;
    }

    /// <summary>Downloads the new version, exits, and starts it. The user can cancel that if there is unsaved work.</summary>
    internal async Task InstallAsync()
    {
        if (_busy || _found is not { } update)
            return;

        _busy = true;
        try
        {
            await _manager.DownloadUpdatesAsync(update);
            await _exit(() =>
            {
                Log.Write($"Updating from {Version} to {NewVersion}");
                _manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: false, restart: true);
            });
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Runs every minute.</summary>
    private async void Work()
    {
        UpdateMode mode = _settings.Current.Updates;
        if (mode == UpdateMode.Off || _busy || DateTime.UtcNow < _pausedUntil)
            return;

        try
        {
            if (DateTime.UtcNow >= _nextCheck)
                await CheckAsync();
            if (NewVersion is not { } version || !_mayNotify())
                return;

            if (mode == UpdateMode.Notify && version != _announced)
            {
                _announced = version;
                _notifier.ShowUpdate(version, InstallAsync);
            }
            else if (mode == UpdateMode.Automatic && GetAwayTime() >= AwayTime && await _mayRestart())
            {
                await InstallAsync();
            }
        }
        catch (Exception exception)
        {
            // Being offline is normal. The settings page shows the reason when the user checks there.
            _pausedUntil = DateTime.UtcNow + RetryInterval;
            Log.Write($"Updating failed: {exception.Message}");
        }
    }

    private async Task CheckAsync()
    {
        _found = await _manager.CheckForUpdatesAsync();
        _nextCheck = DateTime.UtcNow + CheckInterval;

        // The user may have checked before the pause was over.
        _pausedUntil = DateTime.MinValue;
        Log.Write(NewVersion is { } version ? $"Version {version} is available" : $"Version {Version} is the newest");
    }

    /// <summary>Returns how long the keyboard and the mouse have not been used.</summary>
    private static TimeSpan GetAwayTime()
    {
        var input = new LastInput { Size = Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref input) ? TimeSpan.FromMilliseconds((uint)Environment.TickCount - input.Time) : TimeSpan.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public int Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput input);
}
