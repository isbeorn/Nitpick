namespace Nitpick.App;

/// <summary>The part of the desktop a command captures.</summary>
internal enum CaptureTarget
{
    /// <summary>A region the user draws.</summary>
    DrawnRegion,
    GameMonitor,
    CursorMonitor,
    ActiveWindow,
    LastRegion,
}
