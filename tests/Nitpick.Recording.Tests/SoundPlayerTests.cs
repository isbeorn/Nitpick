using System.Diagnostics;
using System.Runtime.InteropServices;
using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

/// <summary>Plays only silence.</summary>
public sealed class SoundPlayerTests
{
    private const int DeviceInvalidated = unchecked((int)0x88890004);

    [Test]
    public void Position_PlayingSilence_NeverGoesBackAndKeepsRealTime()
    {
        using SoundPlayer player = Play(Silence);
        WaitForStart(player);
        var watch = Stopwatch.StartNew();
        TimeSpan start = player.Position;
        TimeSpan previous = start;
        double earliest = 0;
        double latest = 0;

        while (watch.ElapsedMilliseconds < 800)
        {
            TimeSpan position = player.Position;
            double error = (position - start - watch.Elapsed).TotalMilliseconds;
            Assert.That(position, Is.GreaterThanOrEqualTo(previous));
            previous = position;
            earliest = Math.Max(earliest, error);
            latest = Math.Min(latest, error);
            Thread.Sleep(1);
        }

        TestContext.Out.WriteLine($"Position against QPC: {latest:0.00} to {earliest:+0.00} ms.");
        Assert.That(earliest - latest, Is.LessThan(30));
    }

    [Test]
    public void Position_SoundEnded_KeepsRunning()
    {
        using SoundPlayer player = Play(_ => 0);

        Thread.Sleep(400);

        Assert.That(player.Position, Is.GreaterThan(TimeSpan.FromMilliseconds(250)));
    }

    [Test]
    public void Position_ReadThrows_KeepsRunningWithoutReadingAgain()
    {
        int calls = 0;
        using SoundPlayer player = Play(_ =>
        {
            Interlocked.Increment(ref calls);
            throw new InvalidDataException("Broken file.");
        });

        Thread.Sleep(400);

        Assert.That(player.Position, Is.GreaterThan(TimeSpan.FromMilliseconds(250)));
        Assert.That(Volatile.Read(ref calls), Is.EqualTo(1));
    }

    [Test]
    public void Position_DeviceDisappears_KeepsRunning()
    {
        using SoundPlayer player = Play(Silence, () => new DisappearingDevice(SoundNative.ActivateDefaultDevice(output: true)));

        Thread.Sleep(500);

        Assert.That(player.Position, Is.GreaterThan(TimeSpan.FromMilliseconds(350)));
    }

    [Test]
    public void Dispose_DuringPlayback_StopsQuicklyAndNeverReadsAgain()
    {
        int calls = 0;
        bool reading = false;
        SoundPlayer player = Play(buffer =>
        {
            Volatile.Write(ref reading, true);
            Interlocked.Increment(ref calls);
            Thread.Sleep(5);
            buffer.Clear();
            Volatile.Write(ref reading, false);
            return buffer.Length;
        });
        WaitForStart(player);

        var watch = Stopwatch.StartNew();
        player.Dispose();
        watch.Stop();
        bool stillReading = Volatile.Read(ref reading);
        int callsAtDispose = Volatile.Read(ref calls);
        Thread.Sleep(100);

        TestContext.Out.WriteLine($"Dispose took {watch.Elapsed.TotalMilliseconds:0.0} ms.");
        Assert.That(stillReading, Is.False);
        Assert.That(Volatile.Read(ref calls), Is.EqualTo(callsAtDispose));
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromMilliseconds(50)));
    }

    [Test]
    public void Constructor_DeviceCannotBeOpened_ThrowsInvalidOperationException()
    {
        Assert.That(
            () => new SoundPlayer(() => throw new COMException("Element not found."), Silence),
            Throws.InvalidOperationException.With.Message.Contains("Element not found."));
    }

    private static int Silence(Span<float> buffer)
    {
        buffer.Clear();
        return buffer.Length;
    }

    private static SoundPlayer Play(Func<Span<float>, int> read, Func<SoundNative.IAudioClient>? activate = null)
    {
        try
        {
            return activate is null ? new SoundPlayer(read) : new SoundPlayer(activate, read);
        }
        catch (InvalidOperationException exception)
        {
            Assert.Ignore(exception.Message);
            throw;
        }
    }

    private static void WaitForStart(SoundPlayer player)
    {
        Assert.That(SpinWait.SpinUntil(() => player.Position > TimeSpan.Zero, 1000), Is.True, "Playback did not start.");
    }

    /// <summary>The default device until it is removed after a few periods.</summary>
    private sealed class DisappearingDevice(SoundNative.IAudioClient device) : SoundNative.IAudioClient
    {
        private int _periods = 10;

        public uint GetCurrentPadding()
        {
            if (--_periods >= 0)
                return device.GetCurrentPadding();

            device.Stop();
            Marshal.ReleaseComObject(device);
            throw new COMException("The device is gone.", DeviceInvalidated);
        }

        public void Initialize(
            int shareMode, int streamFlags, long bufferDuration, long periodicity, in SoundNative.WaveFormat format, nint sessionId) =>
            device.Initialize(shareMode, streamFlags, bufferDuration, periodicity, in format, sessionId);

        public uint GetBufferSize() => device.GetBufferSize();

        public long GetStreamLatency() => device.GetStreamLatency();

        public nint IsFormatSupported(int shareMode, in SoundNative.WaveFormat format) => device.IsFormatSupported(shareMode, in format);

        public nint GetMixFormat() => device.GetMixFormat();

        public void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod) =>
            device.GetDevicePeriod(out defaultPeriod, out minimumPeriod);

        public void Start() => device.Start();

        public void Stop() => device.Stop();

        public void Reset() => device.Reset();

        public void SetEventHandle(nint handle) => device.SetEventHandle(handle);

        public object GetService(in Guid iid) => device.GetService(in iid);
    }
}
