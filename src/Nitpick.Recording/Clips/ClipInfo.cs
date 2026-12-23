namespace Nitpick.Recording.Clips;

/// <summary>What a recording contains.</summary>
/// <param name="Duration">End of the last frame.</param>
/// <param name="IsHdr">Whether the video is 10-bit PQ. Otherwise it is 8-bit SDR.</param>
public sealed record ClipInfo(int Width, int Height, int FramesPerSecond, TimeSpan Duration, bool IsHdr, bool HasSound)
{
    /// <summary>The size of a picture that shows each block of <paramref name="reduction"/> by <paramref name="reduction"/> pixels as one.</summary>
    public (int Width, int Height) SizeAt(int reduction) => ((Width + reduction - 1) / reduction, (Height + reduction - 1) / reduction);
}
