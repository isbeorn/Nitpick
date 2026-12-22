using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nitpick.Recording;

/// <summary>Records one WASAPI stream into a timeline track on its own thread.</summary>
internal sealed class SoundCapture : IDisposable
{
    /// <summary>Longest wait for a device that does not signal its data.</summary>
    private const int FallbackPollMilliseconds = 100;

    /// <summary>
    /// How much a device is asked to buffer, so that a stalled thread loses nothing. Process loopback ignores it and
    /// holds only 30 ms, which is why its data has to be fetched as soon as it is signalled.
    /// </summary>
    private static readonly TimeSpan BufferDuration = TimeSpan.FromMilliseconds(500);

    private readonly Func<SoundNative.IAudioClient> _activate;
    private readonly int _streamFlags;
    private readonly string _description;
    private readonly SoundTimeline _timeline;
    private readonly int _track;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _opened = new();
    private readonly ManualResetEvent _stop = new(false);
    private readonly AutoResetEvent _data = new(false);

    private Exception? _openError;

    /// <summary>Opens the stream and starts recording.</summary>
    /// <param name="activate">Creates the audio client. Runs on the capture thread.</param>
    /// <param name="description">Names the source in the log.</param>
    /// <param name="describeFailure">Turns the reason into the message of the exception.</param>
    /// <exception cref="InvalidOperationException">The stream could not be opened.</exception>
    public SoundCapture(Func<SoundNative.IAudioClient> activate, bool loopback, string description, Func<object?, string> describeFailure, SoundTimeline timeline, int track)
    {
        _activate = activate;
        _streamFlags = SoundNative.StreamFlagsAutoConvertPcm | SoundNative.StreamFlagsSrcDefaultQuality
            | SoundNative.StreamFlagsEventCallback | (loopback ? SoundNative.StreamFlagsLoopback : 0);
        _description = description;
        _timeline = timeline;
        _track = track;

        // A new thread joins the multithreaded apartment, whatever the caller's apartment is.
        _thread = new Thread(Run) { IsBackground = true, Name = $"Nitpick: {description}", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _opened.Wait();
        if (_openError is not null)
        {
            Dispose();
            throw new InvalidOperationException(describeFailure(_openError.Message), _openError);
        }
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join();
        _stop.Dispose();
        _data.Dispose();
        _opened.Dispose();
    }

    private void Run()
    {
        SoundNative.IAudioClient? client = null;
        SoundNative.IAudioCaptureClient? capture = null;
        nint task = 0;
        try
        {
            try
            {
                client = _activate();
                SoundNative.Initialize(client, _streamFlags, BufferDuration);
                client.SetEventHandle(_data.SafeWaitHandle.DangerousGetHandle());
                capture = SoundNative.GetCaptureClient(client);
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

            uint taskIndex = 0;
            task = AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);

            WaitHandle[] signals = [_stop, _data];
            while (WaitHandle.WaitAny(signals, FallbackPollMilliseconds) != 0)
                Drain(capture);

            client.Stop();
        }
        catch (COMException exception)
        {
            // Typically AUDCLNT_E_DEVICE_INVALIDATED: the device is gone and the rest of this source stays silent.
            Trace.TraceWarning($"Recording of {_description} stopped: {exception.Message}");
        }
        finally
        {
            if (task != 0)
                AvRevertMmThreadCharacteristics(task);
            if (capture is not null)
                Marshal.ReleaseComObject(capture);
            if (client is not null)
                Marshal.ReleaseComObject(client);
        }
    }

    private unsafe void Drain(SoundNative.IAudioCaptureClient capture)
    {
        while (capture.GetNextPacketSize() > 0)
        {
            capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out ulong qpcPosition);
            try
            {
                bool estimated = (flags & SoundNative.BufferFlagsTimestampError) != 0;
                TimeSpan time = estimated
                    ? Stopwatch.GetElapsedTime(0) - TimeSpan.FromSeconds((double)frames / SoundRecorder.SampleRate)
                    : new TimeSpan((long)qpcPosition);

                if ((flags & SoundNative.BufferFlagsSilent) != 0)
                    _timeline.AddSilence(_track, time, (int)frames, estimated);
                else
                    _timeline.Add(_track, time, new ReadOnlySpan<float>((void*)data, (int)frames * SoundRecorder.Channels), estimated);
            }
            finally
            {
                capture.ReleaseBuffer(frames);
            }
        }
    }

    #region Native declarations

    [DllImport("avrt.dll", EntryPoint = "AvSetMmThreadCharacteristicsW", CharSet = CharSet.Unicode)]
    private static extern nint AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

    [DllImport("avrt.dll")]
    private static extern bool AvRevertMmThreadCharacteristics(nint task);

    #endregion
}
