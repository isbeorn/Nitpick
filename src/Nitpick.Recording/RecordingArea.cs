using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.Recording;

/// <summary>Turns a wanted region into one that can be recorded.</summary>
public static class RecordingArea
{
    /// <summary>Smallest size that all hardware encoders accept.</summary>
    internal const int SmallestWidth = 192;
    internal const int SmallestHeight = 128;

    /// <summary>Returns the monitor that shows most of a region, because a recording covers only one.</summary>
    public static MonitorInfo ChooseMonitor(IReadOnlyList<MonitorInfo> monitors, PixelRect area) =>
        monitors.MaxBy(m => m.Bounds.Intersect(area) is var part ? (long)part.Width * part.Height : 0)!;

    /// <summary>Cuts a region to a monitor, grows it if it is too small, and makes its size even.</summary>
    public static PixelRect Fit(PixelRect area, PixelRect monitor)
    {
        PixelRect part = area.Intersect(monitor);
        (int x, int width) = FitLength(part.X, part.Width, monitor.X, monitor.Width, SmallestWidth);
        (int y, int height) = FitLength(part.Y, part.Height, monitor.Y, monitor.Height, SmallestHeight);
        return new PixelRect(x, y, width, height);
    }

    private static (int Start, int Length) FitLength(int start, int length, int monitorStart, int monitorLength, int smallest)
    {
        int fitted = Math.Max(length, smallest) & ~1;
        int moved = length < smallest ? start - (fitted - length) / 2 : start;
        return (Math.Clamp(moved, monitorStart, monitorStart + monitorLength - fitted), fitted);
    }
}
