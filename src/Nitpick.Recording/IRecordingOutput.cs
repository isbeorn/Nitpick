using Vortice.Direct3D11;

namespace Nitpick.Recording;

/// <summary>Where a <see cref="ScreenRecorder"/> puts pictures and sound.</summary>
internal interface IRecordingOutput : IDisposable
{
    /// <summary>The encoder Windows picked.</summary>
    string EncoderName { get; }

    /// <summary>Writes one frame. Returns false if the encoder is too far behind, so the frame was dropped.</summary>
    /// <param name="draw">Fills one slice of an NV12 or P010 texture.</param>
    bool WriteFrame(long frame, Action<ID3D11Texture2D, uint> draw);

    /// <summary>Appends interleaved stereo samples at 48 kHz.</summary>
    void WriteSound(ReadOnlySpan<float> samples);

    /// <summary>Waits for the encoder and completes the output.</summary>
    void Complete();
}
