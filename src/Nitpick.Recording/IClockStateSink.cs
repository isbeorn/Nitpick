using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Nitpick.Recording;

/// <summary><c>IMFClockStateSink</c>, which <see cref="ISampleGrabberCallback"/> extends.</summary>
[GeneratedComInterface]
[Guid("F6696E82-74F7-4F3D-A178-8A5E09C3659F")]
internal partial interface IClockStateSink
{
    void OnClockStart(long systemTime, long startOffset);

    void OnClockStop(long systemTime);

    void OnClockPause(long systemTime);

    void OnClockRestart(long systemTime);

    void OnClockSetRate(long systemTime, float rate);
}
