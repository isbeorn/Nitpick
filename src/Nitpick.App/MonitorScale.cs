using System.Runtime.InteropServices;
using Nitpick.Capture;

namespace Nitpick.App;

internal static class MonitorScale
{
    /// <summary>Returns the display scaling of a monitor, where 1 means 100%.</summary>
    internal static float Get(MonitorInfo monitor)
    {
        _ = GetDpiForMonitor(monitor.Handle, 0, out uint dpi, out _);
        return dpi / 96f;
    }

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}
