using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Nitpick.Editor.Rendering;
using Nitpick.Recording.Clips;
using Vortice.Direct3D11;

namespace Nitpick.Editor.Clips;

/// <summary>
/// Looks through a clip in the background: the peak brightness of the trimmed range, and the preview pictures of the
/// timeline. It has a GPU device and a reader of its own, so it never holds up playback, and only while there
/// is work, because they need hundreds of megabytes of graphics memory.
/// </summary>
internal sealed class ClipAnalyzer
{
    /// <summary>How long the reader stays open for more work, for example while the user trims.</summary>
    private static readonly TimeSpan IdleTime = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dispatcher _dispatcher;

    private (TimeSpan Start, TimeSpan End)? _peakRange;
    private CancellationTokenSource _peakCancel = new();
    private (int Request, IReadOnlyList<TimeSpan> Times, int Height)? _thumbnails;
    private bool _stop;

    /// <param name="dispatcher">Where events are raised.</param>
    internal ClipAnalyzer(string file, float sdrWhiteNits, Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        var thread = new Thread(() => Run(file, sdrWhiteNits))
        {
            Name = "Nitpick clip preview",
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
        };
        thread.Start();
    }

    /// <summary>The peak of the range asked for last, for tone mapping.</summary>
    internal event Action<float>? PeakFound;

    /// <summary>A preview picture: the request it belongs to, its position, and the picture.</summary>
    internal event Action<int, int, BitmapSource>? ThumbnailReady;

    internal event Action<Exception>? Failed;

    /// <summary>Replaces an earlier search that is still running.</summary>
    internal void FindPeak(TimeSpan start, TimeSpan end)
    {
        lock (_gate)
        {
            _peakCancel.Cancel();
            _peakCancel = new CancellationTokenSource();
            _peakRange = (start, end);
        }

        _wake.Set();
    }

    /// <summary>Replaces earlier pictures that are still loading.</summary>
    internal void LoadThumbnails(int request, IReadOnlyList<TimeSpan> times, int height)
    {
        lock (_gate)
            _thumbnails = (request, times, height);
        _wake.Set();
    }

    /// <summary>Completes once the file and the GPU memory are released.</summary>
    internal Task StopAsync()
    {
        lock (_gate)
        {
            _stop = true;
            _peakCancel.Cancel();
        }

        _wake.Set();
        return _stopped.Task;
    }

    private void Run(string file, float sdrWhiteNits)
    {
        try
        {
            while (WaitForWork())
                Open(file, sdrWhiteNits);
        }
        catch (Exception exception)
        {
            // The thread's boundary. The window works without previews.
            Report(exception);
        }
        finally
        {
            _stopped.SetResult();
        }
    }

    /// <returns>False if the window closes.</returns>
    private bool WaitForWork()
    {
        while (true)
        {
            lock (_gate)
            {
                if (_stop)
                    return false;
                if (_peakRange is not null || _thumbnails is not null)
                    return true;
            }

            _wake.WaitOne();
        }
    }

    private void Open(string file, float sdrWhiteNits)
    {
        using var graphics = new EditorGraphics(VideoDevice.Create());
        try
        {
            using var reader = new ClipReader(graphics.Device, file, sdrWhiteNits);
            using var renderer = new ThumbnailRenderer(graphics, reader, sdrWhiteNits);
            Work(reader, renderer);
        }
        finally
        {
            ID3D11DeviceContext context = graphics.Device.ImmediateContext;
            context.ClearState();
            context.Flush();
        }
    }

    /// <summary>Works until there was nothing to do for <see cref="IdleTime"/>, or until the window closes.</summary>
    private void Work(ClipReader reader, ThumbnailRenderer renderer)
    {
        (int Request, IReadOnlyList<TimeSpan> Times, int Height) job = (0, [], 0);
        int next = 0;
        while (true)
        {
            (TimeSpan Start, TimeSpan End)? range;
            CancellationToken cancellation;
            lock (_gate)
            {
                if (_stop)
                    return;

                range = _peakRange;
                _peakRange = null;
                cancellation = _peakCancel.Token;
                if (_thumbnails is { } requested)
                {
                    job = requested;
                    next = 0;
                    _thumbnails = null;
                }
            }

            // The peak first: the main picture depends on it.
            if (range is { } wanted)
            {
                try
                {
                    float peak = reader.FindPeak(wanted.Start, wanted.End, cancellation);
                    _dispatcher.BeginInvoke(() => PeakFound?.Invoke(peak));
                }
                catch (OperationCanceledException)
                {
                    // Another range was asked for, or the window closes.
                }
                catch (Exception exception)
                {
                    Report(exception);
                }
            }
            else if (next < job.Times.Count)
            {
                try
                {
                    if (renderer.Render(job.Times[next], job.Height) is { } picture)
                    {
                        (int request, int index) = (job.Request, next);
                        _dispatcher.BeginInvoke(DispatcherPriority.Background, () => ThumbnailReady?.Invoke(request, index, picture));
                    }

                    next++;
                }
                catch (Exception exception)
                {
                    next = job.Times.Count;
                    Report(exception);
                }
            }
            else if (!_wake.WaitOne(IdleTime))
            {
                return;
            }
        }
    }

    private void Report(Exception exception) => _dispatcher.BeginInvoke(() => Failed?.Invoke(exception));
}
