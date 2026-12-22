using Nitpick.Imaging;
using Nitpick.Recording.Clips;

namespace Nitpick.Editor.Clips;

/// <summary>The part of the edit that undo covers, with the trim in whole frames.</summary>
/// <param name="Start">First exported frame.</param>
/// <param name="End">Frame the export ends at, exclusive. Always above <paramref name="Start"/>.</param>
/// <param name="Crop">Exported part of the picture in recording pixels.</param>
/// <param name="Mute">Leaves the sound out.</param>
internal readonly record struct ClipState(long Start, long End, PixelRect Crop, bool Mute)
{
    /// <summary>Makes <paramref name="frame"/> the first one. The end moves to the end of the clip if it would not stay after it.</summary>
    internal ClipState StartingAt(long frame, long count) => this with { Start = frame, End = End > frame ? End : count };

    /// <summary>Makes <paramref name="frame"/> the last one. The start moves to the start of the clip if it would not stay before it.</summary>
    internal ClipState EndingAfter(long frame) => this with { End = frame + 1, Start = Start <= frame ? Start : 0 };

    internal ClipEdit ToEdit(FrameGrid frames, ToneCurve curve) =>
        new(frames.TimeOf(Start), frames.TimeOf(End), Crop, Mute, curve);
}
