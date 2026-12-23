using System.Collections.Specialized;
using Nitpick.Editor.Clips;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;

namespace Nitpick.App;

/// <summary>Connects one recording to the clip editor. The editor calls it on the editor thread.</summary>
/// <param name="clips">Its methods are called on the UI thread.</param>
/// <param name="settings">Its current settings may be read from any thread.</param>
internal sealed class EditableRecording(RecordedClip clip, ClipService clips, SettingsService settings, SynchronizationContext ui) : IClipHost
{
    public string Name => clip.Name;

    public string Detail => clip.Detail;

    public string File => clip.File;

    public float SdrWhiteNits => clip.SdrWhiteNits;

    public ToneCurve Curve => clip.Curve;

    public IReadOnlyList<ExportPreset> Presets => settings.Current.Recording.OfferedPresets;

    public string? LastPreset => settings.Current.Recording.LastPreset;

    public bool IsExported => clip.IsExported;

    public PreviewSize PreviewSize => settings.Current.Recording.PreviewSize;

    public async void SavePreviewSize(PreviewSize size)
    {
        string? problem = await settings.ChangeAsync(s => s with { Recording = s.Recording with { PreviewSize = size } });
        if (problem is not null)
            ui.Post(_ => clips.ShowProblem(Strings.PreviewSizeNotSaved, problem), null);
    }

    public async void SavePresets(IReadOnlyList<ExportPreset> presets, string? lastPreset)
    {
        string? problem = await settings.ChangeAsync(s => s with { Recording = s.Recording.WithPresets(presets, lastPreset) });
        if (problem is not null)
            ui.Post(_ => clips.ShowProblem(Strings.PresetsNotSaved, problem), null);
    }

    public string ChooseExportFile()
    {
        string file = CaptureFileNames.ChooseRecording(settings.Current, clip.Game, clip.Time);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }

    public void SetExported(string file) => ui.Post(_ => clips.SetExported(clip, file), null);

    public void CopyFile(string file)
    {
        var data = new DataObject();
        data.SetFileDropList(new StringCollection { file });

        // Another app can hold the clipboard for a moment, for example a clipboard manager reading the last copy.
        Clipboard.SetDataObject(data, copy: true, retryTimes: 10, retryDelay: 30);
    }

    public void ShowInFolder(string file) => Shell.ShowInFolder(file);

    public Task EditFrameAsync(LinearImage frame)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.Post(async _ =>
        {
            try
            {
                await clips.EditFrameAsync(clip, frame);
                done.SetResult();
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        }, null);
        return done.Task;
    }

    public void OpenSettings() => clips.OpenSettings();

    public void Discard() => ui.Post(_ => clips.Discard(clip), null);
}
