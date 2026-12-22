using System.Runtime.InteropServices;
using Nitpick.Capture;

namespace Nitpick.App;

internal static class MonitorScale
{
    private const uint Nearest = 2;

    /// <summary>Returns the display scaling of a monitor, where 1 means 100%.</summary>
    internal static float Get(MonitorInfo monitor) => Get(monitor.Handle);

    /// <summary>Returns the display scaling of the monitor at or nearest to a point.</summary>
    internal static float Get(Point point) => Get(MonitorFromPoint(point, Nearest));

    private static float Get(nint monitor)
    {
        _ = GetDpiForMonitor(monitor, 0, out uint dpi, out _);
        return dpi / 96f;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}
