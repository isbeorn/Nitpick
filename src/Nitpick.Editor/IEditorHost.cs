using Nitpick.Imaging;

namespace Nitpick.Editor;

/// <summary>What the app does with edited captures. All members are called on the editor thread.</summary>
public interface IEditorHost
{
    /// <summary>Shown in the window title.</summary>
    string Title { get; }

    EditorSource Source { get; }

    /// <summary>Shows the app's settings window.</summary>
    void OpenSettings();

    /// <summary>Opens the folder with the capture in it.</summary>
    void ShowInFolder();

    /// <summary>Replaces the clipboard with the edited image.</summary>
    /// <param name="owner">The editor's window handle.</param>
    /// <param name="sdr">8-bit sRGB RGBA.</param>
    /// <param name="keepInHistory">False for automatic copies of unfinished work, which clipboard history must not keep.</param>
    Task CopyAsync(nint owner, int width, int height, byte[] sdr, bool keepInHistory);

    /// <summary>Copies the HDR version.</summary>
    Task CopyHdrAsync(nint owner, LinearImage image);

    /// <summary>Overwrites the capture's files. The result becomes the new <see cref="Source"/>.</summary>
    Task SaveAsync(EditorSource edited);
}
