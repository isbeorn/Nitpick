using SharpGen.Runtime;
using Vortice.MediaFoundation;

namespace Nitpick.Recording.Clips;

/// <summary>
/// Decodes the first audio track of a file as one continuous stereo float stream at the file's own sample rate. Frame 0
/// is time 0 of the file; parts without sound before and between the packets are silence.
/// </summary>
internal sealed class SoundDecoder : IDisposable
{
    private const int InvalidStreamNumber = unchecked((int)0xC00D36B3);
    private const int InvalidPosition = unchecked((int)0xC00D36E5);

    /// <summary>Timestamps are rounded to 100 ns, so a packet this close to the previous one continues it.</summary>
    private const int TimestampTolerance = 2;

    private readonly IMFSourceReader _reader;
    private readonly int _channels;

    /// <summary>What has to be added to the time Media Foundation reports, in frames.</summary>
    private readonly long _offset;

    private float[] _packet = [];
    private long _packetStart;
    private int _packetFrames;
    private long _next;
    private long? _expected;
    private bool _ended;

    static SoundDecoder() => MediaFactory.MFStartup(useLightVersion: true).CheckError();

    /// <exception cref="InvalidOperationException">The file has no sound.</exception>
    internal SoundDecoder(string file)
    {
        _reader = MediaFactory.MFCreateSourceReaderFromURL(file, null!);
        try
        {
            _reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            try
            {
                _reader.SetStreamSelection(SourceReaderIndex.FirstAudioStream, true);
            }
            catch (SharpGenException exception) when (exception.HResult == InvalidStreamNumber)
            {
                throw new InvalidOperationException(Strings.FormatFileHasNoSound(Path.GetFileName(file)), exception);
            }

            (SampleRate, _channels) = SetFloatOutput();
            _offset = Mp4EditList.SoundOffset(file, SampleRate);
        }
        catch
        {
            _reader.Dispose();
            throw;
        }
    }

    /// <summary>Rate of the decoded samples.</summary>
    internal int SampleRate { get; }

    /// <summary>Makes <see cref="Read"/> continue with exactly this frame.</summary>
    internal void Seek(long frame)
    {
        _next = frame;
        _packetStart = 0;
        _packetFrames = 0;
        _expected = null;
        _ended = false;

        // The decoder needs the packets before the target to reproduce it exactly, so start earlier and drop them.
        long from = Math.Max(frame - _offset - SampleRate / 10, 0);
        try
        {
            _reader.SetCurrentPosition(from * TimeSpan.TicksPerSecond / SampleRate);
        }
        catch (SharpGenException exception) when (exception.HResult == InvalidPosition)
        {
            // Past the end, or a file without an index. Reading forward from the start handles both.
            _reader.SetCurrentPosition(0);
        }
    }

    /// <summary>Fills the buffer with interleaved stereo samples as far as possible.</summary>
    /// <returns>Number of floats written, 0 at the end.</returns>
    internal int Read(Span<float> buffer)
    {
        int frames = buffer.Length / SoundRecorder.Channels;
        int written = 0;
        while (written < frames)
        {
            if (_next >= _packetStart + _packetFrames)
            {
                if (_ended || !Decode())
                    break;
                continue;
            }

            Span<float> target = buffer[(written * SoundRecorder.Channels)..];
            int count;
            if (_next < _packetStart)
            {
                count = (int)Math.Min(_packetStart - _next, frames - written);
                target[..(count * SoundRecorder.Channels)].Clear();
            }
            else
            {
                int first = (int)(_next - _packetStart);
                count = Math.Min(_packetFrames - first, frames - written);
                _packet.AsSpan(first * SoundRecorder.Channels, count * SoundRecorder.Channels).CopyTo(target);
            }

            written += count;
            _next += count;
        }

        return written * SoundRecorder.Channels;
    }

    public void Dispose() => _reader.Dispose();

    /// <summary>Asks for float samples at the file's own rate. Windows mixes more than two channels down.</summary>
    private (int Rate, int Channels) SetFloatOutput()
    {
        using IMFMediaType wanted = MediaFactory.MFCreateMediaType();
        wanted.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
        wanted.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Float);
        _reader.SetCurrentMediaType(SourceReaderIndex.FirstAudioStream, wanted);

        (int rate, int channels) = CurrentFormat();
        if (channels <= SoundRecorder.Channels)
            return (rate, channels);

        wanted.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)SoundRecorder.Channels);
        _reader.SetCurrentMediaType(SourceReaderIndex.FirstAudioStream, wanted);
        return CurrentFormat();

        (int Rate, int Channels) CurrentFormat()
        {
            using IMFMediaType current = _reader.GetCurrentMediaType(SourceReaderIndex.FirstAudioStream);
            return ((int)current.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond),
                (int)current.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels));
        }
    }

    /// <summary>Replaces the packet with the next one of the file. False at the end.</summary>
    private unsafe bool Decode()
    {
        while (!_ended)
        {
            using IMFSample? sample = _reader.ReadSample(
                SourceReaderIndex.FirstAudioStream, SourceReaderControlFlag.None, out _, out SourceReaderFlag flags, out long time);
            _ended = (flags & (SourceReaderFlag.EndOfStream | SourceReaderFlag.Error)) != 0;
            if (sample is null)
                continue;

            using IMFMediaBuffer buffer = sample.ConvertToContiguousBuffer();
            buffer.Lock(out nint data, out _, out int length);
            try
            {
                int frames = length / (_channels * sizeof(float));
                if (_packet.Length < frames * SoundRecorder.Channels)
                    _packet = GC.AllocateUninitializedArray<float>(frames * SoundRecorder.Channels);

                var source = new ReadOnlySpan<float>((void*)data, frames * _channels);
                if (_channels == SoundRecorder.Channels)
                {
                    source.CopyTo(_packet);
                }
                else
                {
                    for (int i = 0; i < frames; i++)
                        _packet[2 * i] = _packet[2 * i + 1] = source[i];
                }

                long position = (long)Math.Round((double)time * SampleRate / TimeSpan.TicksPerSecond) + _offset;
                if (_expected is long expected && Math.Abs(position - expected) <= TimestampTolerance)
                    position = expected;
                _packetStart = position;
                _packetFrames = frames;
                _expected = position + frames;
            }
            finally
            {
                buffer.Unlock();
            }

            return true;
        }

        return false;
    }
}
