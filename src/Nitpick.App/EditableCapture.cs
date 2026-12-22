using System.IO.Compression;
using Nitpick.Editor;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>One capture with its files, if it has any. Connects it to the editor.</summary>
/// <param name="game">Name of the captured game, or null.</param>
/// <param name="settings">The settings the capture was taken with, so edits keep the same formats.</param>
/// <param name="service">Holds the settings that apply at once, also to older captures.</param>
/// <param name="openSettings">Shows the settings window. Called on the editor thread.</param>
internal sealed class EditableCapture(
    string? game, DateTime time, AppSettings settings, EditorSource source, SettingsService service, Action openSettings) : IEditorHost
{
    /// <summary>Null while the capture is not saved. Used by the UI thread and the editor thread.</summary>
    private volatile CaptureFileNames? _files;

    public string Title => _files is { } files ? Path.GetFileName(files.Sdr) : Strings.UnsavedCapture;

    public EditorSource Source { get; private set; } = source;

    public bool IsSaved => _files is not null;

    public bool AsksBeforeDeleting => service.Current.AskBeforeDeleting;

    /// <summary>The main file, or null while the capture is not saved.</summary>
    internal string? File => _files?.Sdr;

    internal void Open(Notifier notifier)
    {
        SynchronizationContext ui = SynchronizationContext.Current!;
        EditorLauncher.Open(this, AppPaths.EditorPreferences, exception =>
        {
            Log.Write($"Editor: {exception}");
            ui.Post(_ => notifier.ShowProblem(Strings.EditorProblem, exception.Message), null);
        });
    }

    public void OpenSettings() => openSettings();

    public async Task StopAskingBeforeDeletingAsync()
    {
        // Deleting goes on. At worst, the question comes back next time.
        if (await service.ChangeAsync(s => s with { AskBeforeDeleting = false }) is { } problem)
            Log.Write($"Turning off the question before deleting: {problem}");
    }

    public void ShowInFolder()
    {
        if (_files is { } files)
            Shell.ShowInFolder(files.Sdr);
    }

    public void Delete()
    {
        if (_files is not { } files)
            return;

        Shell.Recycle(files.Sdr, files.Pq);
        _files = null;
        Log.Write($"Deleted {files.Sdr}");
    }

    public async Task CopyAsync(nint owner, int width, int height, byte[] sdr, bool keepInHistory)
    {
        byte[] png = await Task.Run(() => CaptureFiles.EncodeForClipboard(width, height, sdr));
        await ClipboardImage.SetAsync(owner, width, height, sdr, png, keepInHistory);
    }

    public async Task CopyHdrAsync(nint owner, LinearImage image)
    {
        byte[] png = await Task.Run(() =>
        {
            using var stream = new MemoryStream();
            PngWriter.WritePq(stream, image.Width, image.Height, PqRenderer.Render(image), CompressionLevel.Fastest);
            return stream.ToArray();
        });
        await ClipboardImage.SetPngAsync(owner, png);
    }

    public async Task SaveAsync(EditorSource edited)
    {
        await Task.Run(() => WriteAsync(edited.Image, edited.Sdr!));
        Source = edited;
        Log.Write($"Saved from the editor: {File}");
    }

    /// <summary>Writes the files. The first time, this picks their names.</summary>
    /// <param name="sdr">8-bit sRGB RGBA.</param>
    /// <returns>Whether there is an HDR file, too.</returns>
    internal async Task<bool> WriteAsync(LinearImage image, byte[] sdr)
    {
        CaptureFileNames files = _files ?? CaptureFileNames.Choose(settings, game, time);
        Directory.CreateDirectory(Path.GetDirectoryName(files.Sdr)!);
        bool hasPq = await CaptureFiles.WriteAsync(files, image, sdr, settings);
        _files = files;
        return hasPq;
    }
}
