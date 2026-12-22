using Nitpick.Capture;
using Nitpick.Editor;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>
/// Shows recordings in the clip editor, at the latest when the game closes, and removes the originals the user is done
/// with. Belongs to the UI thread.
/// </summary>
internal sealed class ClipService : IDisposable
{
    private readonly ClipLibrary _library;
    private readonly CaptureService _captures;
    private readonly SettingsService _settings;
    private readonly Notifier _notifier;
    private readonly Action _openSettings;
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly GameLibrary _games = new();

    /// <summary>What connects each recording to its tab, by file.</summary>
    private readonly Dictionary<string, EditableRecording> _hosts = [];

    /// <summary>Waits for the end of <see cref="_game"/>. Asking is the only way for games that refuse access.</summary>
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private int _game;

    /// <param name="openSettings">Shows the settings window. Can be called from any thread.</param>
    internal ClipService(ClipLibrary library, CaptureService captures, SettingsService settings, Notifier notifier, Action openSettings)
    {
        _library = library;
        _captures = captures;
        _settings = settings;
        _notifier = notifier;
        _openSettings = openSettings;
        _timer.Tick += (_, _) => OpenAfterGame();
    }

    /// <summary>How many recordings the clip editor would show.</summary>
    internal int Count => _library.Unsaved.Count;

    public void Dispose() => _timer.Dispose();

    /// <summary>
    /// Opens a new recording. While a fullscreen game has the focus, it only becomes a tab of a clip editor that is
    /// already open, and the editor opens after the game.
    /// </summary>
    internal void ShowNew(RecordedClip clip)
    {
        if (FindFullscreenGame() is not { } game)
        {
            Open(clip);
            return;
        }

        _game = game;
        _timer.Start();
        EditorLauncher.AddClip(GetHost(clip), OnError);
        if (_settings.Current.ShowNotification)
            _notifier.ShowRecording(clip, () => Open(clip), () => EditorLauncher.DiscardClip(GetHost(clip), OnError));
    }

    /// <summary>Reminds of recordings from earlier sessions, because they take a lot of space.</summary>
    internal void ShowUnsaved()
    {
        if (Count > 0 && _settings.Current.ShowNotification)
            _notifier.ShowUnsavedRecordings(_library.Unsaved, () => Open());
    }

    /// <summary>Opens the clip editor with a tab for each recording, or brings it to the front.</summary>
    /// <param name="selected">The recording to show, or null to leave that to the editor.</param>
    internal void Open(RecordedClip? selected = null)
    {
        // The notification can outlive the recording.
        if (selected is not null && _library.Find(selected.File) is null)
            throw new FileNotFoundException("The recording was already deleted.");

        if (Count > 0)
            EditorLauncher.OpenClips([.. _library.Unsaved.Select(GetHost)], selected is null ? null : GetHost(selected), OnError);
    }

    #region Called for the clip editor

    internal void SetExported(RecordedClip clip, string file)
    {
        _library.SetExported(clip.File);
        Log.Write($"Exported {clip.File} to {file}, {new FileInfo(file).Length / 1_000_000.0:0.0} MB");
    }

    /// <summary>Deletes the original of a recording that nothing uses any more.</summary>
    internal void Discard(RecordedClip clip)
    {
        _hosts.Remove(clip.File);
        if (_library.Find(clip.File) is { } current)
            _library.Delete(current);
    }

    internal Task EditFrameAsync(RecordedClip clip, LinearImage frame) =>
        _captures.EditFrameAsync(frame, clip.Game is null ? null : new GameIdentity(clip.Game, clip.Curve), _settings.Current);

    internal void ShowProblem(string title, string message) => _notifier.ShowProblem(title, message);

    internal void OpenSettings() => _openSettings();

    #endregion

    private void OpenAfterGame()
    {
        if (GameProcess.IsRunning(_game))
            return;

        // Another game must not lose the focus to the editor either.
        if (FindFullscreenGame() is { } other)
        {
            _game = other;
            return;
        }

        _timer.Stop();
        Open();
    }

    private int? FindFullscreenGame() =>
        ForegroundApp.Inspect(MonitorEnumerator.GetMonitors()) is { IsFullscreen: true } app && _games.Identify(app, _settings.Current.Games) is not null
            ? app.ProcessId
            : null;

    private EditableRecording GetHost(RecordedClip clip)
    {
        if (!_hosts.TryGetValue(clip.File, out EditableRecording? host))
            _hosts.Add(clip.File, host = new EditableRecording(clip, this, _settings, _ui));
        return host;
    }

    private void OnError(Exception exception)
    {
        Log.Write($"Clip editor: {exception}");
        _ui.Post(_ => ShowProblem("The clip editor had a problem", exception.Message), null);
    }
}
