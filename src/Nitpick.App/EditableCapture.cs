using System.IO.Compression;
using Nitpick.Editor;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Connects one saved capture to the editor.</summary>
/// <param name="settings">The settings the capture was saved with, so edits keep the same formats.</param>
/// <param name="openSettings">Shows the settings window. Called on the editor thread.</param>
internal sealed class EditableCapture(SavedCapture saved, AppSettings settings, EditorSource source, Action openSettings) : IEditorHost
{
    public string Title { get; } = Path.GetFileName(saved.SdrFile);

    public EditorSource Source { get; private set; } = source;

    internal void Open(Notifier notifier)
    {
        SynchronizationContext ui = SynchronizationContext.Current!;
        EditorLauncher.Open(this, AppPaths.EditorPreferences, exception =>
        {
            Log.Write($"Editor: {exception}");
            ui.Post(_ => notifier.ShowProblem("The editor had a problem", exception.Message), null);
        });
    }

    public void OpenSettings() => openSettings();

    public void ShowInFolder() => Shell.ShowInFolder(saved.SdrFile);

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
        string stem = Path.Combine(Path.GetDirectoryName(saved.SdrFile)!, Path.GetFileNameWithoutExtension(saved.SdrFile));
        var names = new CaptureFileNames(saved.SdrFile, stem + "_hdr.png");
        await Task.Run(() => CaptureFiles.WriteAsync(names, edited.Image, edited.Sdr!, settings));
        Source = edited;
        Log.Write($"Saved edits: {saved.SdrFile}");
    }
}
