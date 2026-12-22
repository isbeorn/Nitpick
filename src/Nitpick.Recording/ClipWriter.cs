using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace Nitpick.Recording;

/// <summary>Writes an MP4 file with the hardware encoders Windows offers for a GPU device.</summary>
internal sealed class ClipWriter : IRecordingOutput
{
    private readonly VideoEncoder _video;
    private readonly SoundStream? _sound;

    /// <param name="path">Ends in <c>.mp4</c>.</param>
    /// <param name="device">Must allow video and use from several threads.</param>
    /// <param name="soundBitsPerSecond">AAC bit rate, 96,000 to 192,000 in steps of 32,000, or 0 for no sound.</param>
    internal ClipWriter(string path, ID3D11Device device, VideoSettings settings, int soundBitsPerSecond, ClipPurpose purpose)
    {
        _video = new VideoEncoder(device, settings, purpose, (encoded, options) =>
        {
            IMFSinkWriter writer = MediaFactory.MFCreateSinkWriterFromURL(path, null!, options);
            return (writer, writer.AddStream(encoded));
        });
        if (soundBitsPerSecond > 0)
            _sound = new SoundStream(_video.Writer, soundBitsPerSecond);
        _video.Writer.BeginWriting();
    }

    public string EncoderName => _video.EncoderName;

    public bool WriteFrame(long frame, Action<ID3D11Texture2D, uint> draw) => _video.WriteFrame(frame, draw);

    /// <inheritdoc cref="VideoEncoder.WriteFrameWhenReady"/>
    internal void WriteFrameWhenReady(long frame, Action<ID3D11Texture2D, uint> draw, CancellationToken cancellation) =>
        _video.WriteFrameWhenReady(frame, draw, cancellation);

    public void WriteSound(ReadOnlySpan<float> samples) => _sound!.Write(samples);

    /// <summary>Waits for the encoder and completes the file. Without this call the file cannot be played.</summary>
    public void Complete() => _video.Writer.Finalize();

    public void Dispose() => _video.Dispose();
}
