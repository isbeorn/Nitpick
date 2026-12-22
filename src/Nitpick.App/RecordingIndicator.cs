using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Shows that a recording is running and for how long.</summary>
internal sealed class RecordingIndicator : IDisposable
{
    private readonly List<Form> _windows = [];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };

    private RecordingIndicator(Func<TimeSpan> elapsed, TimeSpan? limit, Action<string> showTime, params ReadOnlySpan<Form> windows)
    {
        showTime(FormatTime(TimeSpan.Zero, limit));
        foreach (Form window in windows)
        {
            _windows.Add(window);
            window.Show();
        }

        _timer.Tick += (_, _) => showTime(FormatTime(elapsed(), limit));
        _timer.Start();
    }

    /// <summary>Shows a frame around the area and a bar with a stop button.</summary>
    /// <param name="elapsed">Returns the length of the recording so far.</param>
    /// <param name="limit">Length at which the recording stops by itself, or null.</param>
    internal static RecordingIndicator OnDesktop(PixelRect area, MonitorInfo monitor, Func<TimeSpan> elapsed, TimeSpan? limit, Action stop)
    {
        float scale = MonitorScale.Get(monitor);
        var bar = new RecordingBar(area, monitor.Bounds, scale);
        bar.StopClicked += stop;
        return new RecordingIndicator(elapsed, limit, bar.ShowTime, new RecordingFrame(area, monitor.Bounds, scale), bar);
    }

    /// <summary>Shows only the time in a corner. The mouse belongs to the game.</summary>
    /// <inheritdoc cref="OnDesktop"/>
    internal static RecordingIndicator OverGame(MonitorInfo monitor, Func<TimeSpan> elapsed, TimeSpan? limit)
    {
        var timer = new RecordingTimer(monitor.Bounds, MonitorScale.Get(monitor), FormatTime(limit ?? TimeSpan.FromHours(1), limit));
        return new RecordingIndicator(elapsed, limit, timer.ShowTime, timer);
    }

    public void Dispose()
    {
        _timer.Dispose();
        foreach (Form window in _windows)
            window.Dispose();
    }

    private static string FormatTime(TimeSpan elapsed, TimeSpan? limit) => limit is { } end
        ? $"{RecordingBar.Format(elapsed)} / {RecordingBar.Format(end)}"
        : RecordingBar.Format(elapsed);
}
