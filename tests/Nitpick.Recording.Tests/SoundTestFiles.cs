using System.Buffers.Binary;
using Nitpick.Capture;

namespace Nitpick.Recording.Tests;

/// <summary>Writes files with generated sound.</summary>
internal static class SoundTestFiles
{
    /// <summary>Writes a recording as the app does, with a small empty picture of the same length as the sound.</summary>
    /// <remarks>Ignores the calling test on a PC without a hardware video encoder.</remarks>
    /// <param name="sound">Interleaved 48 kHz stereo samples, or null for a recording without sound.</param>
    internal static void WriteRecording(string path, float[]? sound, double seconds)
    {
        _ = Gpu.Device;
        using var device = new GraphicsCaptureDevice(forVideo: true);
        var video = new VideoSettings(VideoCodec.Hevc, 192, 128, 30, IsHdr: false, BitsPerSecond: 2_000_000);
        using var writer = new ClipWriter(path, device.Device, video, sound is null ? 0 : 192_000, ClipPurpose.Master);
        int perFrame = SoundRecorder.SampleRate / video.FramesPerSecond * SoundRecorder.Channels;
        for (int frame = 0; frame < seconds * video.FramesPerSecond; frame++)
        {
            writer.WriteFrame(frame, (_, _) => { });
            if (sound is not null)
                writer.WriteSound(sound.AsSpan(frame * perFrame, perFrame));
        }

        writer.Complete();
    }

    /// <summary>Writes a WAV file with 32-bit float samples.</summary>
    internal static void WriteWave(string path, int rate, int channels, float[] samples)
    {
        const int HeaderSize = 44;
        var file = new byte[HeaderSize + samples.Length * sizeof(float)];
        Span<byte> header = file;
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], file.Length - 8);
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], 3); // IEEE float
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], rate * channels * sizeof(float));
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], (short)(channels * sizeof(float)));
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], 32);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], samples.Length * sizeof(float));
        Buffer.BlockCopy(samples, 0, file, HeaderSize, samples.Length * sizeof(float));
        File.WriteAllBytes(path, file);
    }
}
