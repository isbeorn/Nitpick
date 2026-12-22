using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nitpick.Recording.Clips;

/// <summary>Plays 48 kHz stereo floats on the default output device and tells how much has been heard.</summary>
/// <remarks>The device is the default one when playback begins; a later change of the default is not followed.</remarks>
public sealed class SoundPlayer : IDisposable
{
    /// <summary>Longest wait for a device that does not ask for data, which is how a removed device is noticed.</summary>
    private const int FallbackPollMilliseconds = 20;

    /// <summary>How much is queued on the device, so that a stalled thread is not heard.</summary>
    private static readonly TimeSpan BufferDuration = TimeSpan.FromMilliseconds(100);

    private readonly Func<SoundNative.IAudioClient> _activate;
    private readonly Func<Span<float>, int> _read;
    private readonly PlaybackClock _clock = new();
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _opened = new();
    private readonly ManualResetEvent _stop = new(false);
    private readonly AutoResetEvent _space = new(false);

    private Exception? _openError;
    private bool _ended;
    private bool _disposed;

    /// <param name="read">
    /// Fills a buffer with interleaved samples and returns the number of floats written, 0 at the end. Called on the
    /// player's own thread until the player is disposed.
    /// </param>
    /// <exception cref="InvalidOperationException">No output device could be opened.</exception>
    public SoundPlayer(Func<Span<float>, int> read)
        : this(() => SoundNative.ActivateDefaultDevice(output: true), read)
    {
    }

    /// <param name="activate">Creates the audio client. Runs on the player's thread.</param>
    internal SoundPlayer(Func<SoundNative.IAudioClient> activate, Func<Span<float>, int> read)
    {
        _activate = activate;
        _read = read;

        // A new thread joins the multithreaded apartment, whatever the caller's apartment is.
        _thread = new Thread(Run) { IsBackground = true, Name = "Nitpick: playback", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _opened.Wait();
        if (_openError is not null)
        {
            Dispose();
            throw new InvalidOperationException(Strings.FormatCannotPlaySound(_openError.Message), _openError);
        }
    }

    /// <summary>
    /// Length of the sound that has left the speakers since playback began. Never goes back, advances smoothly between
    /// device periods, and serves as the clock for video. Keeps running in real time after the sound ended or if the
    /// device disappears.
    /// </summary>
    public TimeSpan Position => _clock.Read(Now());

    /// <summary>Stops at once. <c>read</c> is not running or called again afterwards.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _stop.Set();
        _thread.Join();
        _stop.Dispose();
        _space.Dispose();
        _opened.Dispose();
    }

    /// <summary>The clock that also stamps the device's readings.</summary>
    private static TimeSpan Now() => Stopwatch.GetElapsedTime(0);

    private void Run()
    {
        SoundNative.IAudioClient? client = null;
        SoundNative.IAudioRenderClient? render = null;
        SoundNative.IAudioClock? clock = null;
        try
        {
            ulong frequency;
            uint size;
            long written;
            try
            {
                client = _activate();
                SoundNative.Initialize(
                    client,
                    SoundNative.StreamFlagsAutoConvertPcm | SoundNative.StreamFlagsSrcDefaultQuality | SoundNative.StreamFlagsEventCallback,
                    BufferDuration);
                client.SetEventHandle(_space.SafeWaitHandle.DangerousGetHandle());
                render = SoundNative.GetRenderClient(client);
                clock = SoundNative.GetClock(client);
                clock.GetFrequency(out frequency);
                size = client.GetBufferSize();
                Fill(render, size);
                written = size;
                client.Start();
            }
            catch (Exception exception)
            {
                // Handed to the constructor, which throws it on the caller's thread.
                _openError = exception;
                return;
            }
            finally
            {
                _opened.Set();
            }

            WaitHandle[] signals = [_stop, _space];
            while (WaitHandle.WaitAny(signals, FallbackPollMilliseconds) != 0)
            {
                uint free = size - client.GetCurrentPadding();
                if (free > 0)
                {
                    Fill(render, free);
                    written += free;
                }

                clock.GetPosition(out ulong position, out ulong qpcPosition);
                _clock.Update(
                    TimeSpan.FromSeconds((double)position / frequency),
                    new TimeSpan((long)qpcPosition),
                    TimeSpan.FromSeconds((double)written / SoundRecorder.SampleRate));
            }

            client.Stop();
        }
        catch (COMException exception)
        {
            // Typically AUDCLNT_E_DEVICE_INVALIDATED: the device is gone, but the video still needs its clock.
            Trace.TraceWarning($"Sound playback stopped: {exception.Message}");
            _clock.RunFreely(Now());
        }
        finally
        {
            Release(clock);
            Release(render);
            Release(client);
        }

        // Tests stand in a device that fails, which is not a COM object.
        static void Release(object? service)
        {
            if (service is not null && Marshal.IsComObject(service))
                Marshal.ReleaseComObject(service);
        }
    }

    /// <summary>
    /// Hands the device its next frames. After the end of the sound they are silent, so that its clock keeps running.
    /// </summary>
    private unsafe void Fill(SoundNative.IAudioRenderClient render, uint frames)
    {
        var target = new Span<float>((void*)render.GetBuffer(frames), (int)frames * SoundRecorder.Channels);
        int filled = 0;
        try
        {
            while (!_ended && filled < target.Length)
            {
                int count = _read(target[filled..]);
                filled += count;
                _ended = count == 0;
            }
        }
        catch (Exception exception)
        {
            // Foreign code on this thread must not take the process down.
            _ended = true;
            Trace.TraceWarning($"Sound playback stopped reading: {exception}");
        }

        target[filled..].Clear();
        render.ReleaseBuffer(frames, 0);
    }
}
