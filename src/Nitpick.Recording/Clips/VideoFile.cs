using Nitpick.Imaging;
using SharpGen.Runtime;
using Vortice.MediaFoundation;

namespace Nitpick.Recording.Clips;

/// <summary>What a video file says about its picture, and where its frames lie.</summary>
/// <param name="Picture">
/// The shown part of the decoded surfaces. Codecs round their coded size up, such as 1080 rows to 1088.
/// </param>
/// <param name="Origin">Time stamp of the first frame.</param>
/// <param name="Duration">End of the last frame, counted from the first.</param>
internal sealed record VideoFile(PixelRect Picture, int FramesPerSecond, bool IsHdr, bool HasSound, long Origin, TimeSpan Duration)
{
    private const uint Pq = 15;

    /// <summary>The upper half of all Media Foundation error codes.</summary>
    private const uint MediaFoundationError = 0xC00D;

    static VideoFile() => MediaFactory.MFStartup(useLightVersion: true).CheckError();

    /// <summary>
    /// Reads the file without decoding. The duration it states covers the sound too, which usually ends a little later
    /// than the pictures, so the last frames are looked up.
    /// </summary>
    /// <exception cref="InvalidDataException">The file was not completed or is damaged.</exception>
    internal static VideoFile Open(string file)
    {
        using IMFSourceReader reader = CreateReader(file);
        reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
        reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);

        using IMFMediaType native = reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream, 0);
        PixelRect picture = FindPicture(native);
        ulong rate = native.GetUInt64(MediaTypeAttributeKeys.FrameRate);
        bool isHdr = native.GetUInt32(MediaTypeAttributeKeys.TransferFunction, out uint transfer).Success && transfer == Pq;

        using IMFSample first = Read(reader, out long origin) ?? throw new InvalidDataException("The video has no frames.");
        long end = origin + first.SampleDuration;
        long stated = Convert.ToInt64(
            reader.GetPresentationAttribute(SourceReaderIndex.MediaSource, PresentationDescriptionAttributeKeys.Duration).Value);
        reader.SetCurrentPosition(Math.Max(0, stated - 2 * TimeSpan.TicksPerSecond));
        while (Read(reader, out long time) is { } sample)
        {
            using (sample)
                end = Math.Max(end, time + sample.SampleDuration);
        }

        return new VideoFile(
            picture,
            RoundRate((double)(rate >> 32) / Math.Max(1, rate & uint.MaxValue)),
            isHdr,
            FindSound(reader),
            origin,
            TimeSpan.FromTicks(end - origin));
    }

    private static PixelRect FindPicture(IMFMediaType type)
    {
        // An MFVideoArea: two 16.16 fixed-point offsets and the size. Without one the whole frame is shown.
        if (type.GetBlobSize(MediaTypeAttributeKeys.MinimumDisplayAperture, out _).Success)
        {
            byte[] area = type.GetBlob(MediaTypeAttributeKeys.MinimumDisplayAperture);
            return new PixelRect(
                BitConverter.ToInt16(area, 2), BitConverter.ToInt16(area, 6), BitConverter.ToInt32(area, 8), BitConverter.ToInt32(area, 12));
        }

        ulong size = type.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        return new PixelRect(0, 0, (int)(size >> 32), (int)(size & uint.MaxValue));
    }

    /// <summary>Returns null at the end.</summary>
    private static IMFSample? Read(IMFSourceReader reader, out long time)
    {
        while (true)
        {
            IMFSample? sample = reader.ReadSample(
                SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out SourceReaderFlag flags, out time);
            if (flags.HasFlag(SourceReaderFlag.Error))
                throw new InvalidDataException("The video cannot be read.");
            if (sample is not null || flags.HasFlag(SourceReaderFlag.EndOfStream))
                return sample;
        }
    }

    private static bool FindSound(IMFSourceReader reader)
    {
        try
        {
            using IMFMediaType type = reader.GetNativeMediaType(SourceReaderIndex.FirstAudioStream, 0);
            return true;
        }
        catch (SharpGenException)
        {
            return false;
        }
    }

    /// <summary>Recordings are 30 or 60 frames per second, but dropped frames lower the average a file states.</summary>
    private static int RoundRate(double rate) => rate switch
    {
        > 27 and < 33 => 30,
        > 54 and < 66 => 60,
        _ => Math.Max(1, (int)Math.Round(rate)),
    };

    private static IMFSourceReader CreateReader(string file)
    {
        try
        {
            return MediaFactory.MFCreateSourceReaderFromURL(file, null!);
        }
        catch (SharpGenException exception) when ((uint)exception.HResult >> 16 == MediaFoundationError)
        {
            // The index of an MP4 file is written last. Without it, Windows fails in different ways.
            throw new InvalidDataException("The file is incomplete. This happens if Nitpick or Windows stops while recording.", exception);
        }
    }
}
