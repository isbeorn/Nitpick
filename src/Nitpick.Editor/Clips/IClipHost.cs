using Nitpick.Imaging;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>What the clip window needs from the application around it. Called on the window's thread.</summary>
public interface IClipHost
{
    /// <summary>Name for the title bar, such as the game and the time of the recording.</summary>
    string Title { get; }

    /// <summary>The original recording. The window never changes it.</summary>
    string File { get; }

    /// <summary>Brightness of SDR white when the clip was recorded.</summary>
    float SdrWhiteNits { get; }

    /// <summary>Tone curve to start with.</summary>
    ToneCurve Curve { get; }

    IReadOnlyList<ExportPreset> Presets { get; }

    /// <summary>Name of the preset used last, or null.</summary>
    string? LastPreset { get; }

    /// <summary>Whether an earlier window already exported this recording.</summary>
    bool IsExported { get; }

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

    /// <summary>
    /// The window has closed and no longer uses the file.
    /// </summary>
    /// <param name="keep">Whether the original must stay available, because it was not exported and the user kept it.</param>
    void Closed(bool keep);
}
