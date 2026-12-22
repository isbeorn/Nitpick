using Nitpick.Recording.Clips;

namespace Nitpick.Recording;

/// <summary>Chooses how recordings are stored until they are exported.</summary>
internal static class MasterFormat
{
    // What hardware encoders take: the limits of level 5.2, which 4K at 60 fps just fits.
    private const int LongestH264Side = 4096;
    private const int MostH264BlocksPerSecond = 2_073_600;
    private const int BlockSize = 16;

    /// <summary>
    /// Returns the best format this PC can also open again. Windows encodes HEVC with the driver of the graphics card, but
    /// decodes it only with an extension from the Microsoft Store that many PCs do not have.
    /// </summary>
    internal static VideoCodec Choose(int width, int height, int framesPerSecond) =>
        Choose(width, height, framesPerSecond, VideoDevice.CanEncode, VideoDevice.CanDecode);

    /// <inheritdoc cref="Choose(int, int, int)"/>
    internal static VideoCodec Choose(
        int width, int height, int framesPerSecond, Func<VideoCodec, bool> canEncode, Func<VideoCodec, bool> canDecode)
    {
        if (IsUsable(VideoCodec.Hevc))
            return VideoCodec.Hevc;
        if (IsUsable(VideoCodec.Av1))
            return VideoCodec.Av1;

        // An HEVC file that needs the extension is still better than no recording.
        return FitsH264(width, height, framesPerSecond) && IsUsable(VideoCodec.H264) ? VideoCodec.H264 : VideoCodec.Hevc;

        bool IsUsable(VideoCodec codec) => canEncode(codec) && canDecode(codec);
    }

    private static bool FitsH264(int width, int height, int framesPerSecond)
    {
        int blocks = ((width + BlockSize - 1) / BlockSize) * ((height + BlockSize - 1) / BlockSize);
        return Math.Max(width, height) <= LongestH264Side && blocks * framesPerSecond <= MostH264BlocksPerSecond;
    }
}
