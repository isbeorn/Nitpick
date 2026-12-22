namespace Nitpick.App;

/// <summary>What the user asked for with a hotkey or the tray menu.</summary>
internal enum CaptureCommand
{
    /// <summary>A region on the desktop, or the whole monitor in a fullscreen game.</summary>
    Automatic,

    /// <summary>The opposite of <see cref="Automatic"/>.</summary>
    Alternate,
    ActiveWindow,
    RepeatRegion,
    Region,
    Screen,

    /// <summary>Opens the most recent capture in the editor. Captures nothing.</summary>
    EditLast,
}
