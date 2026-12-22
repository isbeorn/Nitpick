using System.Runtime.InteropServices.Marshalling;

namespace Nitpick.Recording;

/// <summary>Receives encoded frames from Media Foundation, on one of its threads.</summary>
/// <param name="receive">Gets the time and duration in units of 100 ns, and the data, which is only valid during the call.</param>
[GeneratedComClass]
internal sealed unsafe partial class SampleGrabber(SampleGrabber.Receiver receive) : ISampleGrabberCallback
{
    internal delegate void Receiver(long time, long duration, ReadOnlySpan<byte> data);

    public void OnProcessSample(Guid* majorType, uint flags, long time, long duration, byte* data, uint size) =>
        receive(time, duration, new ReadOnlySpan<byte>(data, (int)size));

    #region Not needed

    public void OnClockStart(long systemTime, long startOffset)
    {
    }

    public void OnClockStop(long systemTime)
    {
    }

    public void OnClockPause(long systemTime)
    {
    }

    public void OnClockRestart(long systemTime)
    {
    }

    public void OnClockSetRate(long systemTime, float rate)
    {
    }

    public void OnSetPresentationClock(nint clock)
    {
    }

    public void OnShutdown()
    {
    }

    #endregion
}
