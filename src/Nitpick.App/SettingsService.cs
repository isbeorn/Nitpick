using System.Text.Json;
using Nitpick.Recording.Clips;

namespace Nitpick.App;

/// <summary>
/// Owns the settings file and applies it. The file can be changed by the settings window or a text editor.
/// Methods that return a task can be called from any thread, everything else belongs to the UI thread.
/// </summary>
internal sealed class SettingsService : IDisposable
{
    private readonly HotkeyWindow _hotkeys;
    private readonly Notifier _notifier;
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly FileSystemWatcher _watcher;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 300 };
    private string? _appliedText;
    private bool _hotkeysPaused;
    private bool _useHindsightKey;
    private bool _isApplying;

    internal SettingsService(HotkeyWindow hotkeys, Notifier notifier)
    {
        _hotkeys = hotkeys;
        _notifier = notifier;
        IsFirstStart = !File.Exists(AppPaths.Settings);
        if (IsFirstStart)
            SettingsFile.Save(AppPaths.Settings, Current);
        Reload();

        // Text editors write files in several steps, so changes are read once things settle.
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Reload();
        };
        _watcher = new FileSystemWatcher(AppPaths.Data, Path.GetFileName(AppPaths.Settings));
        _watcher.Changed += (_, _) => _ui.Post(_ => RestartTimer(), null);
        _watcher.Created += (_, _) => _ui.Post(_ => RestartTimer(), null);
        _watcher.Renamed += (_, _) => _ui.Post(_ => RestartTimer(), null);
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Other settings are in effect. Raised on the UI thread.</summary>
    internal event Action? Changed;

    /// <summary>The settings in effect. Immutable, so any thread may read them.</summary>
    internal AppSettings Current { get; private set; } = new();

    internal bool IsFirstStart { get; }

    public void Dispose()
    {
        _watcher.Dispose();
        _timer.Dispose();
    }

    /// <summary>Changes, saves, and applies the settings. Nothing is saved if the result is not valid.</summary>
    /// <returns>A problem to show to the user, or null.</returns>
    internal Task<string?> ChangeAsync(Func<AppSettings, AppSettings> change) => RunAsync(() =>
    {
        // Read again, so changes made in a text editor meanwhile are kept.
        AppSettings changed = change(SettingsFile.Load(AppPaths.Settings));
        Validate(changed);
        SettingsFile.Save(AppPaths.Settings, changed);
        return Apply(File.ReadAllText(AppPaths.Settings));
    });

    /// <summary>Releases all hotkeys, so the settings window can receive the keys itself.</summary>
    internal Task<string?> PauseHotkeysAsync(bool paused) => RunAsync(() =>
    {
        _hotkeysPaused = paused;
        return RegisterHotkeys();
    });

    /// <summary>Takes the key of Hindsight, or leaves it to other programs.</summary>
    internal void UseHindsightKey(bool use)
    {
        if (use == _useHindsightKey)
            return;

        // Applying settings registers all keys at its end and reports problems itself.
        _useHindsightKey = use;
        if (!_isApplying && RegisterHotkeys() is { } problem)
            _notifier.ShowProblem("Some hotkeys are taken", problem);
    }

    /// <inheritdoc cref="PrintScreenKey.OpensSnippingTool"/>
    /// <returns>A problem to show to the user, or null.</returns>
    internal Task<string?> UsePrintScreenAsync(bool forNitpick) => RunAsync(() =>
    {
        PrintScreenKey.OpensSnippingTool = !forNitpick;

        // Windows applies the change to hotkeys registered afterwards.
        return RegisterHotkeys();
    });

    private static void Validate(AppSettings settings)
    {
        HotkeyMap.Build(settings);
        if (string.IsNullOrWhiteSpace(settings.Folder))
            throw new FormatException("The screenshots folder is missing.");
        if (string.IsNullOrWhiteSpace(settings.Recording.Folder))
            throw new FormatException("The videos folder is missing.");
        if (string.IsNullOrWhiteSpace(settings.FileNamePattern))
            throw new FormatException("The file name is missing.");
        CaptureFileNames.CreateName(settings.FileNamePattern, DateTime.Now);
        if (settings.Recording.FramesPerSecond is not (30 or 60))
            throw new FormatException("Recordings need 30 or 60 frames per second.");
        if (settings.Recording.MaxMinutes < 0)
            throw new FormatException("The time limit for recordings cannot be negative.");
        if (settings.Hindsight.Seconds is < 5 or > 600)
            throw new FormatException("Hindsight can keep 5 to 600 seconds.");
        IReadOnlyList<ExportPreset> presets = settings.Recording.OfferedPresets;
        foreach (ExportPreset preset in presets)
            Validate(preset);
        if (presets.Count == 0)
            throw new FormatException("At least one export preset is needed.");
        if (presets.CountBy(preset => preset.Name).FirstOrDefault(name => name.Value > 1).Key is { } twice)
            throw new FormatException($"There are two export presets named \"{twice}\".");
    }

    private static void Validate(ExportPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name))
            throw new FormatException("An export preset has no name.");
        if (preset.MaxFramesPerSecond is not (30 or 60))
            throw new FormatException($"The export preset \"{preset.Name}\" needs 30 or 60 frames per second.");
        if (preset.MaxMegabytes is < 1 or double.NaN)
            throw new FormatException($"The export preset \"{preset.Name}\" needs a size of at least 1 MB.");
        if (preset.MaxShortSide is < 128)
            throw new FormatException($"The export preset \"{preset.Name}\" needs a resolution of at least 128 pixels.");
    }

    private Task<string?> RunAsync(Func<string?> action)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(_ =>
        {
            try
            {
                result.SetResult(action());
            }
            catch (FormatException exception)
            {
                result.SetResult(exception.Message);
            }
            catch (Exception exception)
            {
                Log.Write($"Changing settings failed: {exception}");
                result.SetResult(exception.Message);
            }
        }, null);
        return result.Task;
    }

    private void RestartTimer()
    {
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Reads the file if it changed. Keeps the current settings if it has a mistake.</summary>
    private void Reload()
    {
        try
        {
            string text = File.ReadAllText(AppPaths.Settings);
            if (text != _appliedText && Apply(text) is { } problem)
                _notifier.ShowProblem("Some hotkeys are taken", problem);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or IOException)
        {
            Log.Write($"Settings not applied: {exception}");
            _notifier.ShowProblem("Settings were not applied", exception.Message);

            // A mistake at startup must not leave the app without any hotkeys.
            if (_appliedText is null)
                RegisterHotkeys();
        }
    }

    private string? Apply(string text)
    {
        AppSettings settings = SettingsFile.Parse(text);
        Validate(settings);
        Current = settings;
        _appliedText = text;
        _isApplying = true;
        try
        {
            Changed?.Invoke();
        }
        finally
        {
            _isApplying = false;
        }

        return RegisterHotkeys();
    }

    private string? RegisterHotkeys()
    {
        List<Hotkey> taken = _hotkeys.Register(_hotkeysPaused ? [] : HotkeyMap.Build(Current, withHindsight: _useHindsightKey));
        if (taken.Count == 0)
            return null;

        string names = string.Join(", ", taken);
        Log.Write($"Hotkeys in use by another app: {names}");
        return $"Another app already uses {names}.";
    }
}
