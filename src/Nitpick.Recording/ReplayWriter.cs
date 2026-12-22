using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace Nitpick.Recording;

/// <summary>Encodes a recording into a <see cref="ReplayBuffer"/> instead of a file.</summary>
internal sealed class ReplayWriter : IRecordingOutput
{
    private readonly ReplayBuffer _buffer;
    private readonly VideoEncoder _video;
    private IMFActivate _activate = null!;
    private short[] _samples = [];

    /// <param name="settings">The codec must be HEVC.</param>
    /// <inheritdoc cref="ClipWriter(string, ID3D11Device, VideoSettings, int, ClipPurpose)"/>
    internal ReplayWriter(ReplayBuffer buffer, ID3D11Device device, VideoSettings settings, bool hasSound)
    {
        _buffer = buffer;
        _video = new VideoEncoder(device, settings, ClipPurpose.Master, OpenGrabber);
        buffer.Begin(settings, hasSound);
        _video.Writer.BeginWriting();
    }

    public string EncoderName => _video.EncoderName;

    public bool WriteFrame(long frame, Action<ID3D11Texture2D, uint> draw) => _video.WriteFrame(frame, draw);

    public void WriteSound(ReadOnlySpan<float> samples)
    {
        if (_samples.Length < samples.Length)
            _samples = new short[samples.Length];
        SoundStream.Convert(samples, _samples);
        _buffer.AddSound(_samples.AsSpan(0, samples.Length));
    }

    public void Complete() => _video.Writer.Finalize();

    public void Dispose()
    {
        _buffer.End();
        _video.Dispose();
        _activate.ShutdownObject();
        _activate.Dispose();
    }

    /// <summary>Creates a writer whose encoded frames arrive in the buffer.</summary>
    private unsafe (IMFSinkWriter Writer, int Stream) OpenGrabber(IMFMediaType encoded, IMFAttributes options)
    {
        void* callback = ComInterfaceMarshaller<ISampleGrabberCallback>.ConvertToUnmanaged(new SampleGrabber(_buffer.AddFrame));
        try
        {
            Marshal.ThrowExceptionForHR(MFCreateSampleGrabberSinkActivate(encoded.NativePointer, (nint)callback, out nint activate));
            _activate = new IMFActivate(activate);
        }
        finally
        {
            ComInterfaceMarshaller<ISampleGrabberCallback>.Free(callback);
        }

        // Frames are wanted as soon as they are encoded, not when a player would show them.
        _activate.Set(SampleGrabberSinkAttributeKeys.IgnoreClock, 1u);
        using IMFMediaSink sink = _activate.ActivateObject<IMFMediaSink>();
        return (MediaFactory.MFCreateSinkWriterFromMediaSink(sink, options), 0);
    }

    [DllImport("mf.dll")]
    private static extern int MFCreateSampleGrabberSinkActivate(nint type, nint callback, out nint activate);
}
