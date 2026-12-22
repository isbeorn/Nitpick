using Nitpick.Imaging;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace Nitpick.Recording.Clips;

/// <summary>
/// The decoded frames of a video file, in presentation order and positioned to the exact frame. Frames stay in the
/// decoder's GPU memory until <see cref="CopyCurrent"/> takes one. Times count from the first frame.
/// </summary>
internal sealed class VideoSource : IDisposable
{
    /// <summary>Allowance for the rounding of time stamps, far below the time between two frames.</summary>
    internal static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// How far ahead a wanted frame is decoded toward instead of seeking. Seeking starts at a key frame, so it costs as
    /// much as decoding this far.
    /// </summary>
    private static readonly TimeSpan ForwardRange = TimeSpan.FromMilliseconds(500);

    private const int NoDecoder = unchecked((int)0xC00D5212);

    private readonly IMFDXGIDeviceManager _manager;
    private readonly IMFSourceReader _reader;

    /// <summary>The frame returned by the last <see cref="Advance"/>.</summary>
    private Frame? _current;

    /// <summary>Frames read but not yet returned, in order. After an <see cref="Advance"/> there is at most one.</summary>
    private Frame? _next;
    private Frame? _later;
    private bool _ended;

    internal VideoSource(ID3D11Device device, string file)
    {
        File = VideoFile.Open(file);
        _manager = MediaFactory.MFCreateDXGIDeviceManager();
        _manager.ResetDevice(device).CheckError();
        try
        {
            using IMFAttributes options = MediaFactory.MFCreateAttributes(2);
            options.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u);
            options.Set(SourceReaderAttributeKeys.D3DManager, _manager);
            _reader = MediaFactory.MFCreateSourceReaderFromURL(file, options);
            _reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            _reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);

            using IMFMediaType output = MediaFactory.MFCreateMediaType();
            output.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            output.Set(MediaTypeAttributeKeys.Subtype, File.IsHdr ? VideoFormatGuids.P010 : VideoFormatGuids.NV12);
            _reader.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, output);
        }
        catch (SharpGenException exception) when (exception.HResult == NoDecoder)
        {
            string message = DescribeMissingDecoder();
            Dispose();
            throw new NotSupportedException(message, exception);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal VideoFile File { get; }

    /// <summary>Makes <see cref="Advance"/> return the frame that is visible at <paramref name="time"/>.</summary>
    internal void Seek(TimeSpan time)
    {
        time = TimeSpan.FromTicks(Math.Clamp(time.Ticks, 0, Math.Max(0, (File.Duration - Tolerance).Ticks - 1)));
        TimeSpan wanted = time + Tolerance;
        if (_current is { } shown && wanted >= shown.Time && wanted < shown.End)
        {
            _later = _next;
            _next = shown;
            _current = null;
            return;
        }

        Frame? near = _next ?? _current;
        if (near is { } from && wanted >= from.Time && wanted - from.Time < ForwardRange)
        {
            if (_next is null)
            {
                _next = _current;
                _current = null;
            }
        }
        else
        {
            Reposition(wanted);
        }

        Release(ref _current);
        if (_next is not { } frame)
            return;

        while (wanted >= frame.End)
        {
            Frame? following = _later ?? Read();
            _later = null;
            if (following is not { } next)
                break;
            if (next.Time > wanted)
            {
                _later = next;
                break;
            }

            frame.Sample.Dispose();
            frame = next;
        }

        _next = frame;
    }

    /// <summary>Makes <see cref="Advance"/> return a key frame near <paramref name="time"/>, usually the one before it.</summary>
    internal void SeekKeyFrame(TimeSpan time)
    {
        Release(ref _current);
        Release(ref _next);
        Release(ref _later);
        _reader.SetCurrentPosition(File.Origin + time.Ticks);
        _ended = false;
    }

    /// <summary>Moves to the next frame. Returns false at the end.</summary>
    internal bool Advance(out TimeSpan time)
    {
        Frame? frame = _next ?? Read();
        if (frame is not { } next)
        {
            time = default;
            return false;
        }

        _next = _later;
        _later = null;
        Release(ref _current);
        _current = next;
        time = next.Time;
        return true;
    }

    /// <summary>The time of the frame <see cref="Advance"/> would move to. Returns false at the end.</summary>
    internal bool Peek(out TimeSpan time)
    {
        _next ??= Read();
        time = _next?.Time ?? default;
        return _next is not null;
    }

    /// <summary>Copies the picture of the current frame into an NV12 or P010 texture of the video's size.</summary>
    internal void CopyCurrent(ID3D11DeviceContext context, ID3D11Texture2D target)
    {
        Frame current = _current ?? throw new InvalidOperationException("No frame has been read.");
        using IMFMediaBuffer buffer = current.Sample.GetBufferByIndex(0);
        using IMFDXGIBuffer surface = buffer.QueryInterfaceOrNull<IMFDXGIBuffer>()
            ?? throw new NotSupportedException(Strings.CannotDecodeOnGpu);
        using var texture = new ID3D11Texture2D(surface.GetResource(typeof(ID3D11Texture2D).GUID));

        PixelRect picture = File.Picture;
        context.CopySubresourceRegion(
            target, 0, 0, 0, 0, texture, surface.SubresourceIndex, new(picture.X, picture.Y, 0, picture.Right, picture.Bottom, 1));
    }

    public void Dispose()
    {
        Release(ref _current);
        Release(ref _next);
        Release(ref _later);
        _reader?.Dispose();
        _manager.Dispose();
    }

    /// <summary>Names the free or paid extension that Windows needs for the video.</summary>
    private string DescribeMissingDecoder()
    {
        using IMFMediaType type = _reader!.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        Guid format = type.GetGUID(MediaTypeAttributeKeys.Subtype);
        if (format == VideoEncoder.FormatOf(VideoCodec.Hevc))
            return Strings.FormatDecoderMissing("HEVC", "HEVC Video Extensions");
        return format == VideoEncoder.FormatOf(VideoCodec.Av1) ? Strings.FormatDecoderMissing("AV1", "AV1 Video Extension") : Strings.CannotDecode;
    }

    private static void Release(ref Frame? frame)
    {
        frame?.Sample.Dispose();
        frame = null;
    }

    private Frame? Read()
    {
        while (!_ended)
        {
            IMFSample? sample = _reader.ReadSample(
                SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out SourceReaderFlag flags, out long stamp);
            if (flags.HasFlag(SourceReaderFlag.Error))
                throw new InvalidDataException(Strings.CannotDecode);
            _ended = flags.HasFlag(SourceReaderFlag.EndOfStream);
            if (sample is null)
                continue;

            TimeSpan time = TimeSpan.FromTicks(stamp - File.Origin);
            return new Frame(sample, time, time + TimeSpan.FromTicks(sample.SampleDuration));
        }

        return null;
    }

    /// <summary>Jumps to a key frame at or before <paramref name="wanted"/> and reads it.</summary>
    private void Reposition(TimeSpan wanted)
    {
        TimeSpan position = wanted;
        TimeSpan step = TimeSpan.FromSeconds(1);
        while (true)
        {
            Release(ref _current);
            Release(ref _next);
            Release(ref _later);
            _reader.SetCurrentPosition(File.Origin + position.Ticks);
            _ended = false;
            _next = Read();

            // Some files seek to the key frame after the position, so go further back until one is early enough.
            if (position <= TimeSpan.Zero || (_next is { } frame && frame.Time <= wanted))
                return;
            position = position > step ? position - step : TimeSpan.Zero;
            step *= 4;
        }
    }

    private readonly record struct Frame(IMFSample Sample, TimeSpan Time, TimeSpan End);
}
