using System.Runtime.InteropServices;
using Vortice.MediaFoundation;

namespace Nitpick.Recording;

/// <summary>Writes packets of a <see cref="ReplayBuffer"/> into an MP4 file.</summary>
internal static class ReplayFile
{
    private const int SoundBitsPerSecond = 192_000;

    private static readonly short[] Silence = new short[SoundRecorder.SampleRate / 10 * SoundRecorder.Channels];

    /// <param name="video">Starts with a key frame.</param>
    /// <param name="sound">Null for a file without sound. Parts without packets become silence.</param>
    internal static void Write(
        string path, VideoSettings settings, byte[] parameterSets, List<ReplayPacket> video, List<ReplayPacket>? sound)
    {
        using IMFMediaType type = VideoEncoder.CreateEncodedType(settings, ClipPurpose.Master);
        type.SetBlob(EncoderKeys.SequenceHeader, parameterSets);
        using IMFSinkWriter writer = MediaFactory.MFCreateSinkWriterFromURL(path, null!, null!);
        int stream = writer.AddStream(type);

        // The same type for input and output makes the writer store the frames as they are.
        writer.SetInputMediaType(stream, type, null!);
        SoundStream? soundStream = sound is null ? null : new SoundStream(writer, SoundBitsPerSecond);
        writer.BeginWriting();

        long start = video[0].Start;
        long heard = ReplayBuffer.ToSamples(start);
        int next = 0;
        foreach (ReplayPacket packet in video)
        {
            WriteFrame(writer, stream, packet, start);

            // Both streams advance together, because the writer waits when one of them is far ahead.
            if (soundStream is not null)
                WriteSound(ReplayBuffer.ToSamples(packet.End));
        }

        writer.Finalize();

        void WriteSound(long until)
        {
            while (heard < until)
            {
                while (next < sound!.Count && sound[next].End <= heard)
                    next++;
                if (next < sound.Count && sound[next].Start <= heard)
                {
                    ReplayPacket packet = sound[next];
                    long end = Math.Min(packet.End, until);
                    soundStream.Write(MemoryMarshal.Cast<byte, short>(packet.Data)[Samples(heard - packet.Start)..Samples(end - packet.Start)]);
                    heard = end;
                }
                else
                {
                    long end = next < sound.Count ? Math.Min(sound[next].Start, until) : until;
                    end = Math.Min(end, heard + Silence.Length / SoundRecorder.Channels);
                    soundStream.Write(Silence.AsSpan(0, Samples(end - heard)));
                    heard = end;
                }
            }
        }

        static int Samples(long frames) => (int)frames * SoundRecorder.Channels;
    }

    private static unsafe void WriteFrame(IMFSinkWriter writer, int stream, ReplayPacket packet, long start)
    {
        using IMFMediaBuffer buffer = MediaFactory.MFCreateMemoryBuffer(packet.Length);
        buffer.Lock(out nint data, out _, out _);
        packet.Data.CopyTo(new Span<byte>((void*)data, packet.Length));
        buffer.Unlock();
        buffer.CurrentLength = packet.Length;

        using IMFSample sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = packet.Start - start;
        sample.SampleDuration = packet.End - packet.Start;
        if (packet.IsKey)
            sample.Set(EncoderKeys.CleanPoint, 1u);
        writer.WriteSample(stream, sample);
    }
}
