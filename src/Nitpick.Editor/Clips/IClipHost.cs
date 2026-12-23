using Nitpick.Imaging;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>What the clip editor needs to know about a recording, and from the application. Called on the editor thread.</summary>
public interface IClipHost
{
    /// <summary>What was recorded, such as the game.</summary>
    string Name { get; }

    /// <summary>What tells it apart from other recordings, such as time and length.</summary>
    string Detail { get; }

    /// <summary>The original recording. The editor never changes it.</summary>
    string File { get; }

    /// <summary>Brightness of SDR white when the clip was recorded.</summary>
    float SdrWhiteNits { get; }

    /// <summary>Tone curve to start with.</summary>
    ToneCurve Curve { get; }

    IReadOnlyList<ExportPreset> Presets { get; }

    /// <summary>Name of the preset used last, or null.</summary>
    string? LastPreset { get; }

    /// <summary>Whether an earlier session already exported this recording.</summary>
    bool IsExported { get; }

    /// <summary>The resolution of the picture in the editor.</summary>
    PreviewSize PreviewSize { get; }

    void SavePreviewSize(PreviewSize size);

    void SavePresets(IReadOnlyList<ExportPreset> presets, string? lastPreset);

    /// <summary>Returns a free path in the user's folder for the next export. Creates the folder.</summary>
    string ChooseExportFile();

    /// <summary>Remembers that the recording has been exported to <paramref name="file"/>.</summary>
    void SetExported(string file);

    /// <summary>Puts a file on the clipboard, as copying it in Explorer does.</summary>
    void CopyFile(string file);

    void ShowInFolder(string file);

    /// <summary>Saves a frame like a screenshot and opens it in the screenshot editor.</summary>
    Task EditFrameAsync(LinearImage frame);

    /// <summary>Opens the settings window of the application.</summary>
    void OpenSettings();

    /// <summary>The user is done with the recording and nothing uses the file any more, so it can be deleted.</summary>
    void Discard();
}
