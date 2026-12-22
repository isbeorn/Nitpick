using Nitpick.Editor;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Opens recordings in the clip window and removes the originals afterwards. Belongs to the UI thread.</summary>
/// <param name="openSettings">Shows the settings window. Can be called from any thread.</param>
internal sealed class ClipService(
    ClipLibrary library, CaptureService captures, SettingsService settings, Notifier notifier, Action openSettings)
{
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;

    /// <summary>Recordings with an open window, by file.</summary>
    private readonly Dictionary<string, EditableRecording> _open = [];

    internal IReadOnlyList<RecordedClip> Unsaved => library.Unsaved;

    /// <summary>Opens a new recording, or only tells about it while a fullscreen game has the focus.</summary>
    internal void ShowNew(RecordedClip clip, bool inFullscreenGame)
    {
        if (!inFullscreenGame)
            Open(clip);
        else if (settings.Current.ShowNotification)
            notifier.ShowRecording(clip, () => Open(clip), () => DeleteUnopened(clip));
    }

    /// <summary>Reminds of recordings from earlier sessions, because they take a lot of space.</summary>
    internal void ShowUnsaved()
    {
        if (library.Unsaved.Count > 0 && settings.Current.ShowNotification)
            notifier.ShowUnsavedRecordings(library.Unsaved, () => Open(library.Unsaved[^1]));
    }

    /// <summary>Opens a recording, or brings its window to the front.</summary>
    internal void Open(RecordedClip clip)
    {
        // The notification can outlive the recording.
        if (library.Find(clip.File) is not { } current)
            throw new FileNotFoundException("The recording was already deleted.");

        if (!_open.TryGetValue(clip.File, out EditableRecording? host))
            _open.Add(clip.File, host = new EditableRecording(current, this, settings, _ui));
        EditorLauncher.OpenClip(host, exception =>
        {
            Log.Write($"Clip window: {exception}");
            _ui.Post(_ => ShowProblem("The clip window had a problem", exception.Message), null);
        });
    }

    #region Called for the clip window

    internal void SetExported(RecordedClip clip, string file)
    {
        library.SetExported(clip.File);
        Log.Write($"Exported {clip.File} to {file}, {new FileInfo(file).Length / 1_000_000.0:0.0} MB");
    }

    internal void Close(RecordedClip clip, bool keep)
    {
        _open.Remove(clip.File);
        if (!keep && library.Find(clip.File) is { } current)
            library.Delete(current);
    }

    internal Task EditFrameAsync(RecordedClip clip, LinearImage frame) =>
        captures.EditFrameAsync(frame, clip.Game is null ? null : new GameIdentity(clip.Game, clip.Curve), settings.Current);

    internal void ShowProblem(string title, string message) => notifier.ShowProblem(title, message);

    internal void OpenSettings() => openSettings();

    #endregion

    private void DeleteUnopened(RecordedClip clip)
    {
        if (_open.ContainsKey(clip.File))
            throw new InvalidOperationException("The recording is open in the clip window.");
        if (library.Find(clip.File) is { } current)
            library.Delete(current);
    }
}
