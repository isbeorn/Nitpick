using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Shows on the desktop what is being recorded and for how long.</summary>
internal sealed class RecordingIndicator : IDisposable
{
    private readonly RecordingFrame _frame;
    private readonly RecordingBar _bar;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };

    /// <param name="elapsed">Returns the length of the recording so far.</param>
    internal RecordingIndicator(PixelRect area, MonitorInfo monitor, Func<TimeSpan> elapsed, Action stop)
    {
        float scale = MonitorScale.Get(monitor);
        _frame = new RecordingFrame(area, monitor.Bounds, scale);
        _bar = new RecordingBar(area, monitor.Bounds, scale);
        _bar.StopClicked += stop;
        _timer.Tick += (_, _) => _bar.ShowTime(elapsed());
        _frame.Show();
        _bar.Show();
        _timer.Start();
    }

    public void Dispose()
    {
        _timer.Dispose();
        _bar.Dispose();
        _frame.Dispose();
    }
}
