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
    private readonly ClipService _clips;
    private readonly NotifyIcon _icon;
    private readonly SettingsService _settings;
    private readonly Icon _normalIcon = AppIcon.LoadTrayIcon();
    private readonly Icon _recordingIcon = AppIcon.CreateRecordingIcon();

    internal TrayApplication()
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
        _clips.ShowUnsaved();
        if (_settings.IsFirstStart && PrintScreenKey.OpensSnippingTool)
            _ui.Post(_ => OfferPrintScreen(), null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _settings.Dispose();
            _icon.Dispose();
            _normalIcon.Dispose();
            _recordingIcon.Dispose();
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

    /// <summary>Exits unless the user wants to keep a window with unsaved work open.</summary>
    private async void Exit()
    {
        // This can open one more window, which then asks what to do with the recording.
        await _recordings.StopAsync();
        if (await EditorLauncher.CloseAllAsync())
            ExitThread();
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

    private ContextMenuStrip CreateMenu()
    {
        var delayed = new ToolStripMenuItem("Capture region after delay", null, (_, _) =>
            Capture(CaptureCommand.Region, TimeSpan.FromSeconds(_settings.Current.DelaySeconds)));
        var editLast = new ToolStripMenuItem("Edit last capture", null, (_, _) => Capture(CaptureCommand.EditLast));
        var recordRegion = new ToolStripMenuItem("Record region", null, (_, _) => Capture(CaptureCommand.RecordRegion));
        var recordScreen = new ToolStripMenuItem("Record screen", null, (_, _) => Capture(CaptureCommand.RecordScreen));
        var stopRecording = new ToolStripMenuItem("Stop recording", null, (_, _) => Capture(CaptureCommand.Record));
        var unsaved = new ToolStripMenuItem("Unsaved recordings");
        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            new ToolStripMenuItem("Capture region", null, (_, _) => Capture(CaptureCommand.Region)),
            new ToolStripMenuItem("Capture screen", null, (_, _) => Capture(CaptureCommand.Screen)),
            delayed,
            new ToolStripSeparator(),
            recordRegion,
            recordScreen,
            stopRecording,
            unsaved,
            new ToolStripSeparator(),
            editLast,
            new ToolStripMenuItem("Open screenshots folder", null, (_, _) => Try(() => Shell.OpenFolder(_settings.Current.Folder))),
            new ToolStripMenuItem("Open videos folder", null, (_, _) => Try(() => Shell.OpenFolder(_settings.Current.Recording.Folder))),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Settings", null, (_, _) => OpenSettings()),
            new ToolStripMenuItem("Exit", null, (_, _) => Exit()),
        ]);
        menu.Opening += (_, _) =>
        {
            delayed.Text = $"Capture region in {_settings.Current.DelaySeconds} seconds";
            editLast.Enabled = _captures.Last is not null;
            recordRegion.Visible = recordScreen.Visible = !_recordings.IsRecording;
            stopRecording.Visible = _recordings.IsRecording;
            unsaved.Visible = _clips.Unsaved.Count > 0;
            while (unsaved.DropDownItems.Count > 0)
                unsaved.DropDownItems[0].Dispose();
            foreach (RecordedClip clip in _clips.Unsaved)
                unsaved.DropDownItems.Add(clip.Title.Replace("&", "&&"), null, (_, _) => Try(() => _clips.Open(clip)));
        };
        return menu;
    }

    /// <summary>Can be called from any thread, because the editor has a settings button.</summary>
    private void OpenSettings() => EditorLauncher.Post(() => SettingsWindow.Open(_settings), exception =>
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
