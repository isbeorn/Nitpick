namespace Nitpick.App;

/// <summary>Key combinations such as <c>Ctrl+Shift+PrintScreen</c>. An empty string leaves a command unassigned.</summary>
internal sealed record HotkeySettings
{
    public string Capture { get; init; } = "PrintScreen";

    /// <summary>The full screen on the desktop, or a region in a fullscreen game.</summary>
    public string AlternateCapture { get; init; } = "Ctrl+Shift+PrintScreen";

    public string ActiveWindow { get; init; } = "Alt+PrintScreen";

    public string RepeatRegion { get; init; } = "";

    public string EditLast { get; init; } = "";

    /// <summary>Starts and stops a recording.</summary>
    public string Record { get; init; } = "Ctrl+Alt+PrintScreen";

    /// <summary>Saves the last moments of a game. Only in use while Hindsight is on.</summary>
    public string SaveHindsight { get; init; } = "Alt+F10";
}
