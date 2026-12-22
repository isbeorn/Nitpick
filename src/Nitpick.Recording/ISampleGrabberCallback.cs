using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Nitpick.Recording;

/// <summary><c>IMFSampleGrabberSinkCallback</c>. The bindings do not let managed code implement it.</summary>
[GeneratedComInterface]
[Guid("8C7B80BF-EE42-4B59-B1DF-55668E1BDCA8")]
internal unsafe partial interface ISampleGrabberCallback : IClockStateSink
{
    void OnSetPresentationClock(nint clock);

    void OnProcessSample(Guid* majorType, uint flags, long time, long duration, byte* data, uint size);

    void OnShutdown();
}
