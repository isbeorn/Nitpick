namespace Nitpick.App;

/// <summary>Decides what a command captures in the current situation.</summary>
internal static class CapturePlan
{
    /// <param name="fullscreenGame">Whether a fullscreen game has the focus.</param>
    /// <param name="fullScreenInGames">See <see cref="AppSettings.FullScreenInGames"/>.</param>
    internal static CaptureTarget Choose(CaptureCommand command, bool fullscreenGame, bool fullScreenInGames, bool hasLastRegion) => command switch
    {
        CaptureCommand.Automatic => fullscreenGame && fullScreenInGames ? CaptureTarget.GameMonitor : CaptureTarget.DrawnRegion,
        CaptureCommand.Alternate when !fullscreenGame => CaptureTarget.CursorMonitor,
        CaptureCommand.Alternate => fullScreenInGames ? CaptureTarget.DrawnRegion : CaptureTarget.GameMonitor,
        CaptureCommand.ActiveWindow => CaptureTarget.ActiveWindow,
        CaptureCommand.RepeatRegion => hasLastRegion ? CaptureTarget.LastRegion : CaptureTarget.DrawnRegion,
        CaptureCommand.Region or CaptureCommand.RecordRegion => CaptureTarget.DrawnRegion,
        CaptureCommand.Screen or CaptureCommand.RecordScreen => CaptureTarget.CursorMonitor,
        CaptureCommand.Record => fullscreenGame ? CaptureTarget.GameMonitor : CaptureTarget.DrawnRegion,
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, null),
    };
}
