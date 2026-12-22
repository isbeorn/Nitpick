using System.Diagnostics;
using System.Runtime.InteropServices;
using Nitpick.Capture;
using Nitpick.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nitpick.Recording;

/// <summary>Records a monitor or a part of it in high quality, on a thread of its own.</summary>
public sealed class ScreenRecorder : IDisposable
{
    /// <summary>Bit rate of 4K at 60 fps. Other sizes get the same number of bits per pixel.</summary>
    private const double BitsPerPixel = 80_000_000.0 / (3840 * 2160 * 60.0);

    private const int LowestBitRate = 8_000_000;
    private const int SoundBitsPerSecond = 192_000;

    /// <summary>Sound arrives late, so it is written this long after the pictures of the same moment.</summary>
    private static readonly TimeSpan SoundDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>Longest time Windows is given to deliver a frame after showing it.</summary>
    private static readonly TimeSpan FrameDelay = TimeSpan.FromMilliseconds(40);

    private readonly RecordingOptions _options;
    private readonly Func<ID3D11Device, VideoSettings, bool, IRecordingOutput> _open;
    private readonly PixelRect _area;
    private readonly VideoSettings _video;
    private readonly GraphicsCaptureDevice _device = new(forVideo: true);
    private readonly Thread _thread;
    private readonly TaskCompletionSource<RecordingStatistics> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeSpan _requested = Now();
    private volatile bool _stopping;
    private long _framesWritten;

    /// <summary>Starts recording into an MP4 file.</summary>
    public ScreenRecorder(RecordingOptions options, string path)
        : this(options, (device, video, hasSound) => new ClipWriter(path, device, video, hasSound ? SoundBitsPerSecond : 0, ClipPurpose.Master))
    {
    }

    /// <summary>Starts recording into memory. Only one recorder may fill the buffer at a time.</summary>
    public ScreenRecorder(RecordingOptions options, ReplayBuffer buffer)
        : this(options, (device, video, hasSound) => new ReplayWriter(buffer, device, video, hasSound))
    {
    }

    /// <param name="open">Creates the output for a device, a format, and whether there is sound.</param>
    private ScreenRecorder(RecordingOptions options, Func<ID3D11Device, VideoSettings, bool, IRecordingOutput> open)
    {
        _options = options;
        _open = open;
        _area = RecordingArea.Fit(options.Area, options.Monitor.Bounds);
        double bits = BitsPerPixel * _area.Width * _area.Height * options.FramesPerSecond;
        _video = new VideoSettings(
            VideoCodec.Hevc,
            _area.Width,
            _area.Height,
            options.FramesPerSecond,
            options.Monitor.ColorMode == MonitorColorMode.Hdr,
            (int)Math.Max(bits, LowestBitRate));
        _thread = new Thread(Run) { Name = "Nitpick recorder", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Completes when the output is finished, or fails if recording stopped with an error.</summary>
    public Task<RecordingStatistics> Completion => _result.Task;

    /// <summary>Length of the clip so far. Zero until the first frame is recorded.</summary>
    public TimeSpan Elapsed => _video.TimeOf(Interlocked.Read(ref _framesWritten));

    /// <summary>Asks the recorder to stop. <see cref="Completion"/> tells when the file is ready.</summary>
    public void Stop() => _stopping = true;

    public void Dispose()
    {
        Stop();
        _thread.Join();
        _device.Dispose();
    }

    private void Run()
    {
        try
        {
            _result.SetResult(Record());
        }
        catch (Exception exception)
        {
            _result.SetException(exception);
        }
    }

    private RecordingStatistics Record()
    {
        ID3D11Device device = _device.Device;
        bool hasSound = _options.Sound != SoundSource.None || _options.Microphone;
        using SoundRecorder? sound = hasSound ? new SoundRecorder(_options.Sound, _options.ProcessId, _options.Microphone) : null;
        using IRecordingOutput writer = _open(device, _video, hasSound);
        using var converter = new FrameConverter(device, _video.Width, _video.Height, _video.IsHdr);
        using ID3D11Texture2D newest = device.CreateTexture2D(new Texture2DDescription(
            Format.R16G16B16A16_Float, (uint)_video.Width, (uint)_video.Height, mipLevels: 1, bindFlags: BindFlags.ShaderResource));
        using ID3D11ShaderResourceView view = device.CreateShaderResourceView(newest);
        using GraphicsCaptureMonitorSession session = _device.Open(_options.Monitor, includeCursor: _options.IncludeCursor, everyFrame: true);
        using var timer = new PreciseTimer();

        var source = new PixelRect(_area.X - _options.Monitor.Bounds.X, _area.Y - _options.Monitor.Bounds.Y, _area.Width, _area.Height);
        long repeated = 0;
        long dropped = 0;
        WaitHandle[] signals = [session.FrameArrived, timer];
        CapturedTexture? pending = null;
        TimeSpan start = TakeFirstFrame();
        var pacer = new FramePacer(_video.FramesPerSecond, start);

        // At least one frame, because an empty file cannot be completed.
        do
        {
            TimeSpan? used = TakeNextFrame(pacer);
            if (used is null)
                repeated++;
            if (!writer.WriteFrame(pacer.Next, (texture, slice) => converter.Convert(view, texture, slice)))
                dropped++;
            pacer.Advance(used);
            Interlocked.Exchange(ref _framesWritten, pacer.Next);

            TimeSpan written = _video.TimeOf(pacer.Next);
            if (sound is not null && written > SoundDelay)
                writer.WriteSound(sound.Read(start, start + written - SoundDelay));
        }
        while (!_stopping);

        pending?.Dispose();
        if (sound is not null)
        {
            Thread.Sleep(SoundDelay);
            writer.WriteSound(sound.Read(start, start + _video.TimeOf(pacer.Next)));
        }

        string encoder = writer.EncoderName;
        writer.Complete();
        return new RecordingStatistics(encoder, start - _requested, pacer.Next, repeated, dropped);

        TimeSpan TakeFirstFrame()
        {
            if (!session.FrameArrived.WaitOne(TimeSpan.FromSeconds(2)) || session.TryTakeFrame() is not { } frame)
                throw new TimeoutException(Strings.FormatNoFrameFrom(_options.Monitor.DeviceName));
            using (frame)
            {
                frame.CopyTo(newest, source);
                return frame.Time;
            }
        }

        // Copies the screen frame that belongs to the next video frame. Returns null if none came in time.
        TimeSpan? TakeNextFrame(FramePacer pacer)
        {
            TimeSpan? spare = null;
            while (true)
            {
                while ((pending ?? session.TryTakeFrame()) is { } frame)
                {
                    // A game or the user changed the resolution, but a video cannot change its size.
                    if (!frame.HasSizeOf(_options.Monitor))
                    {
                        pending = frame;
                        _stopping = true;
                        return spare;
                    }

                    FrameUse use = pacer.Judge(frame.Time);
                    pending = use == FrameUse.Later ? frame : null;
                    if (use == FrameUse.Later)
                        return spare;

                    using (frame)
                    {
                        if (use == FrameUse.Skip)
                            continue;
                        frame.CopyTo(newest, source);
                        if (use == FrameUse.Now)
                            return frame.Time;
                        spare = frame.Time;
                    }
                }

                timer.Set(pacer.Deadline + FrameDelay - Now());
                if (WaitHandle.WaitAny(signals) == 1)
                    return spare;
            }
        }
    }

    /// <summary>The clock that also stamps captured frames and sound.</summary>
    private static TimeSpan Now() => Stopwatch.GetElapsedTime(0);
}
