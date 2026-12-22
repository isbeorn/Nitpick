using Vortice.MediaFoundation;

namespace Nitpick.Recording;

/// <summary>The AAC sound of a file that is being written.</summary>
internal sealed class SoundStream
{
    private readonly IMFSinkWriter _writer;
    private readonly int _stream;
    private long _frames;

    /// <summary>Adds the stream. Must happen before the writer begins.</summary>
    /// <param name="bitsPerSecond">96,000 to 192,000 in steps of 32,000.</param>
    internal SoundStream(IMFSinkWriter writer, int bitsPerSecond)
    {
        _writer = writer;
        using IMFMediaType output = CreateType(AudioFormatGuids.Aac);
        output.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)bitsPerSecond / 8);
        _stream = writer.AddStream(output);

        const uint block = SoundRecorder.Channels * sizeof(short);
        using IMFMediaType input = CreateType(AudioFormatGuids.Pcm);
        input.Set(MediaTypeAttributeKeys.AudioBlockAlignment, block);
        input.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, block * SoundRecorder.SampleRate);
        writer.SetInputMediaType(_stream, input, null!);
    }

    /// <summary>Converts samples to the format of <see cref="Write"/>.</summary>
    internal static void Convert(ReadOnlySpan<float> samples, Span<short> target)
    {
        for (int i = 0; i < samples.Length; i++)
            target[i] = (short)MathF.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
    }

    /// <summary>Appends interleaved stereo samples at 48 kHz.</summary>
    internal void Write(ReadOnlySpan<short> samples) => Write(samples.Length, samples, static (source, target) => source.CopyTo(target));

    /// <inheritdoc cref="Write(ReadOnlySpan{short})"/>
    internal void Write(ReadOnlySpan<float> samples) => Write(samples.Length, samples, static (source, target) => Convert(source, target));

    private unsafe void Write<T>(int count, ReadOnlySpan<T> samples, SpanAction<T> fill)
    {
        if (count == 0)
            return;

        using IMFMediaBuffer buffer = MediaFactory.MFCreateMemoryBuffer(count * sizeof(short));
        buffer.Lock(out nint data, out _, out _);
        fill(samples, new Span<short>((void*)data, count));
        buffer.Unlock();
        buffer.CurrentLength = count * sizeof(short);

        int frames = count / SoundRecorder.Channels;
        using IMFSample sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = TimeOf(_frames);
        sample.SampleDuration = TimeOf(_frames + frames) - sample.SampleTime;
        _frames += frames;
        _writer.WriteSample(_stream, sample);
    }

    private static long TimeOf(long frames) => frames * TimeSpan.TicksPerSecond / SoundRecorder.SampleRate;

    private static IMFMediaType CreateType(Guid format)
    {
        IMFMediaType type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
        type.Set(MediaTypeAttributeKeys.Subtype, format);
        type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
        type.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)SoundRecorder.SampleRate);
        type.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)SoundRecorder.Channels);
        return type;
    }

    private delegate void SpanAction<T>(ReadOnlySpan<T> source, Span<short> target);
}
