using System.Windows.Threading;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>
/// Shows and plays a clip on a thread of its own, which owns the GPU device and everything on it. The window only
/// leaves requests here, so it never waits for decoding or the monitor.
/// </summary>
internal sealed class ClipVideo
{
    private readonly Lock _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly TaskCompletionSource<ClipInfo> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dispatcher _dispatcher;
    private ClipCommands _commands;
    private int _generation;

    /// <summary>Starts to open the clip.</summary>
    /// <param name="dispatcher">Where events are raised.</param>
    internal ClipVideo(string file, float sdrWhiteNits, PreviewSize size, Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        var thread = new Thread(() => Run(file, sdrWhiteNits, size)) { Name = "Nitpick clip video", IsBackground = true };
        thread.Start();
    }

    /// <summary>A frame of the playback with this generation is on screen.</summary>
    internal event Action<int, long>? Shown;

    /// <summary>The playback with this generation reached its end or failed.</summary>
    internal event Action<int>? Ended;

    internal event Action<Exception>? Failed;

    /// <summary>Fails if the clip cannot be opened.</summary>
    internal Task<ClipInfo> Opened => _opened.Task;

    internal void Attach(nint window) => Post((ref ClipCommands c) => c.Window = window);

    internal void Draw(ClipScene scene) => Post((ref ClipCommands c) => c.Scene = scene);

    /// <summary>Changes the resolution of the picture. The playback must be paused.</summary>
    internal void Resize(PreviewSize size) => Post((ref ClipCommands c) => c.Size = size);

    /// <summary>Pauses at a frame.</summary>
    internal void Show(long frame) => Post((ref ClipCommands c) =>
    {
        c.Show = frame;
        c.Play = null;
    });

    /// <returns>The generation that events of this playback carry.</returns>
    internal int Play(long from, long end, bool sound)
    {
        var request = new PlayRequest(++_generation, from, end, sound);
        Post((ref ClipCommands c) =>
        {
            c.Play = request;
            c.Show = null;
        });
        return request.Generation;
    }

    /// <summary>Returns a part of a frame with its full HDR data.</summary>
    internal Task<LinearImage> CopyFrameAsync(long frame, PixelRect region)
    {
        var copy = new FrameCopy(frame, region);
        Post((ref ClipCommands c) =>
        {
            c.Copy?.Result.TrySetCanceled();
            c.Copy = copy;
        });
        return copy.Result.Task;
    }

    /// <summary>Completes once the file, the sound device, and the GPU memory are released.</summary>
    internal Task StopAsync()
    {
        Post((ref ClipCommands c) => c.Stop = true);
        return _stopped.Task;
    }

    #region Video thread

    /// <summary>Takes the requests that came in since the last call.</summary>
    internal ClipCommands Take()
    {
        lock (_gate)
        {
            ClipCommands commands = _commands;
            _commands = default;
            return commands;
        }
    }

    /// <summary>Signaled when there are new requests.</summary>
    internal WaitHandle Wake => _wake;

    internal void ReportShown(int generation, long frame) => _dispatcher.BeginInvoke(() => Shown?.Invoke(generation, frame));

    internal void ReportEnded(int generation) => _dispatcher.BeginInvoke(() => Ended?.Invoke(generation));

    internal void ReportFailure(Exception exception) => _dispatcher.BeginInvoke(() => Failed?.Invoke(exception));

    private void Run(string file, float sdrWhiteNits, PreviewSize size)
    {
        try
        {
            using var session = new ClipSession(this, file, sdrWhiteNits, size);
            _opened.SetResult(session.Info);
            session.Run();
        }
        catch (Exception exception)
        {
            // The thread's boundary. Before the clip is open, the window shows this as the reason.
            if (!_opened.TrySetException(exception))
                ReportFailure(exception);
        }
        finally
        {
            Take().Copy?.Result.TrySetCanceled();
            _stopped.SetResult();
        }
    }

    #endregion

    private delegate void Change(ref ClipCommands commands);

    private void Post(Change change)
    {
        lock (_gate)
            change(ref _commands);
        _wake.Set();
    }
}
