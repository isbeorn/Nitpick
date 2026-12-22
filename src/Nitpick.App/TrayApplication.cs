using Nitpick.Editor;

namespace Nitpick.App;

/// <summary>The resident app: tray icon and commands.</summary>
internal sealed class TrayApplication : ApplicationContext
{
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly HotkeyWindow _hotkeys = new();
    private readonly Notifier _notifier = new();
    private readonly CaptureService _captures;
    private readonly RecordingService _recordings;
    private readonly HindsightService _hindsight;
    private readonly ClipService _clips;
    private readonly NotifyIcon _icon;
    private readonly SettingsService _settings;
    private readonly UpdateService _updates;
    private readonly GameLibrary _games = new();
    private readonly Icon _normalIcon = AppIcon.LoadTrayIcon();
    private readonly Icon _recordingIcon = AppIcon.CreateRecordingIcon();

    /// <param name="isUpdated">Whether this is the first start of a new version.</param>
    internal TrayApplication(bool isUpdated)
    {
        _captures = new CaptureService(_hotkeys, _notifier, OpenSettings);
        var library = new ClipLibrary(AppPaths.Recordings);
        _recordings = new RecordingService(_captures, library);
        _recordings.Changed += ShowRecordingState;
        _hotkeys.Pressed += command => Capture(command);
        _hotkeys.ExitRequested += Exit;
        _icon = new NotifyIcon
        {
            Icon = _normalIcon,
            Text = "Nitpick",
            ContextMenuStrip = CreateMenu(),
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                Capture(_recordings.IsRecording ? CaptureCommand.Record : CaptureCommand.Region);
        };

        _settings = new SettingsService(_hotkeys, _notifier);
        _clips = new ClipService(library, _captures, _settings, _notifier, OpenSettings);
        _recordings.Finished += _clips.ShowNew;
        _hindsight = new HindsightService(_settings, _recordings, library, _notifier);
        _hindsight.Finished += _clips.ShowNew;
        _updates = new UpdateService(_settings, _notifier, MayNotify, MayRestartAsync, ExitAsync);
        if (HotkeyHelper.IsOutdated)
            _notifier.ShowOutdatedHelper(UpdateHelperAsync);
        else if (isUpdated)
            _notifier.ShowUpdated(UpdateService.Version);
        else
            _clips.ShowUnsaved();
        if (_settings.IsFirstStart && PrintScreenKey.OpensSnippingTool)
            _ui.Post(_ => OfferPrintScreen(), null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _updates.Dispose();
            _settings.Dispose();
            _icon.Dispose();
            _normalIcon.Dispose();
            _recordingIcon.Dispose();
            _hindsight.Dispose();
            _clips.Dispose();
            _recordings.Dispose();
            _captures.Dispose();
            _hotkeys.Dispose();
        }

        base.Dispose(disposing);
    }

    #region Commands

    /// <summary>Runs a capture and reports any failure, because nobody else observes it.</summary>
    private async void Capture(CaptureCommand command, TimeSpan delay = default)
    {
        try
        {
            switch (command)
            {
                case CaptureCommand.EditLast:
                    _captures.EditLast();
                    break;
                case CaptureCommand.Record or CaptureCommand.RecordRegion or CaptureCommand.RecordScreen:
                    await _recordings.ToggleAsync(command, _settings.Current);
                    break;
                case CaptureCommand.SaveHindsight:
                    await _hindsight.SaveAsync();
                    break;
                default:
                    await _captures.RunAsync(command, _settings.Current, delay);
                    break;
            }
        }
        catch (Exception exception)
        {
            Log.Write($"{command} failed: {exception}");
            _notifier.ShowProblem("Capture failed", exception.Message);
        }
    }

    private async void Exit() => await ExitAsync();

    /// <summary>Exits unless the user wants to keep a window with unsaved work open.</summary>
    /// <param name="last">Runs when it is certain that the app exits.</param>
    private async Task ExitAsync(Action? last = null)
    {
        // This can open the clip editor with one more recording.
        await _recordings.StopAsync();
        await _hindsight.FinishAsync();
        if (!await EditorLauncher.CloseAllAsync())
            return;

        last?.Invoke();
        ExitThread();
    }

    private bool MayNotify() => !_recordings.IsRecording && _games.FindFullscreenGame(_settings.Current.Games) is null;

    /// <summary>What Hindsight has kept would be lost, too.</summary>
    private async Task<bool> MayRestartAsync() =>
        MayNotify() && _hindsight.Available == TimeSpan.Zero && !await EditorLauncher.IsInUseAsync();

    private async void Update()
    {
        try
        {
            await _updates.InstallAsync();
        }
        catch (Exception exception)
        {
            Log.Write($"Updating failed: {exception}");
            _notifier.ShowProblem("The update failed", exception.Message);
        }
    }

    private async Task UpdateHelperAsync()
    {
        if (await HotkeyHelper.InstallAsync(install: true) is { } problem)
            _notifier.ShowProblem("The helper was not updated", problem);
    }

    private void ShowRecordingState()
    {
        _icon.Icon = _recordings.IsRecording ? _recordingIcon : _normalIcon;
        _icon.Text = _recordings.IsRecording ? "Nitpick is recording. Click to stop." : "Nitpick";
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log.Write($"Menu command failed: {exception}");
            _notifier.ShowProblem("That did not work", exception.Message);
        }
    }

    private TrayMenu CreateMenu()
    {
        var delayed = new TrayMenuItem("Capture region after delay", "\uE916", () =>
            Capture(CaptureCommand.Region, TimeSpan.FromSeconds(_settings.Current.DelaySeconds)));
        var editLast = new TrayMenuItem("Edit last capture", "\uE70F", () => Capture(CaptureCommand.EditLast));
        var recordRegion = new TrayMenuItem("Record region", "\uE714", () => Capture(CaptureCommand.RecordRegion));
        var recordScreen = new TrayMenuItem("Record screen", "\uE7F4", () => Capture(CaptureCommand.RecordScreen));
        var stopRecording = new TrayMenuItem("Stop recording", "\uE71A", () => Capture(CaptureCommand.Record), ThemeColors.Red);
        var openClips = new TrayMenuItem("Open clip editor", "\uE8B2", () => Try(() => _clips.Open()));
        var saveHindsight = new TrayMenuItem("Save the last moments", "\uE74E", () => Capture(CaptureCommand.SaveHindsight));
        var toggleHindsight = new TrayMenuItem("Turn on Hindsight", "\uE81C", () => Try(_hindsight.Toggle));
        var update = new TrayMenuItem("Update", "\uE896", Update);
        var menu = new TrayMenu();
        menu.Items.AddRange(
        [
            new TrayMenuItem("Capture region", "\uF407", () => Capture(CaptureCommand.Region)),
            new TrayMenuItem("Capture screen", "\uE740", () => Capture(CaptureCommand.Screen)),
            delayed,
            new ToolStripSeparator(),
            recordRegion,
            recordScreen,
            stopRecording,
            openClips,
            new ToolStripSeparator(),
            saveHindsight,
            toggleHindsight,
            new ToolStripSeparator(),
            editLast,
            new TrayMenuItem("Open screenshots folder", "\uE8B9", () => Try(() => Shell.OpenFolder(_settings.Current.Folder))),
            new TrayMenuItem("Open videos folder", "\uE8B7", () => Try(() => Shell.OpenFolder(_settings.Current.Recording.Folder))),
            new ToolStripSeparator(),
            update,
            new TrayMenuItem("Settings", "\uE713", OpenSettings),
            new TrayMenuItem("Exit", "\uE7E8", Exit),
        ]);
        menu.Opening += (_, _) =>
        {
            update.Visible = _updates.NewVersion is not null;
            update.Text = $"Update to {_updates.NewVersion}";
            delayed.Text = $"Capture region in {_settings.Current.DelaySeconds} seconds";
            editLast.Enabled = _captures.Last is not null;
            recordRegion.Visible = recordScreen.Visible = !_recordings.IsRecording;
            stopRecording.Visible = _recordings.IsRecording;
            TimeSpan available = _hindsight.Available;
            saveHindsight.Visible = _hindsight.IsOn;
            saveHindsight.Enabled = available > TimeSpan.Zero;
            saveHindsight.Text = _hindsight.Blocker is { } blocker
                ? $"Paused while {blocker} is on"
                : $"Save the last {HindsightSettings.Describe(saveHindsight.Enabled ? available : _settings.Current.Hindsight.Length)}";
            toggleHindsight.Text = (_hindsight.IsOn, _settings.Current.Hindsight.Automatic) switch
            {
                (true, true) => "Turn off Hindsight for one game",
                (false, false) => "Turn on Hindsight for one game",
                (true, false) => "Turn off Hindsight",
                (false, true) => "Turn on Hindsight",
            };
            openClips.Enabled = _clips.Count > 0;
            openClips.Text = _clips.Count > 0 ? $"Open clip editor ({_clips.Count})" : "Open clip editor";
        };
        return menu;
    }

    /// <summary>Can be called from any thread, because the editor has a settings button.</summary>
    private void OpenSettings() => EditorLauncher.Post(() => SettingsWindow.Open(_settings, _updates), exception =>
    {
        Log.Write($"Settings window: {exception}");
        _ui.Post(_ => _notifier.ShowProblem("The settings window had a problem", exception.Message), null);
    });

    private async void OfferPrintScreen()
    {
        var useKey = new TaskDialogButton("Use PrtScn for Nitpick");
        var page = new TaskDialogPage
        {
            Caption = "Nitpick",
            Heading = "Use the PrtScn key for Nitpick?",
            Text = "Windows currently opens Snipping Tool with this key. Win+Shift+S will still open Snipping Tool. "
                + "You can change this at any time in Nitpick's settings.",
            Buttons = { useKey, new TaskDialogButton("Not now") },
        };
        if (TaskDialog.ShowDialog(page) == useKey && await _settings.UsePrintScreenAsync(forNitpick: true) is { } problem)
            _notifier.ShowProblem("Some hotkeys are taken", problem);
    }

    #endregion
}
