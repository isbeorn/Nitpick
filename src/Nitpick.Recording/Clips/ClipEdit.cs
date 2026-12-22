using Nitpick.Imaging;

namespace Nitpick.Recording.Clips;

/// <summary>What the user changed about a recording. The recording itself is never modified.</summary>
/// <param name="Start">Time of the first exported frame.</param>
/// <param name="End">Time the export ends at, exclusive.</param>
/// <param name="Crop">Exported part of the picture in recording pixels.</param>
/// <param name="Mute">Leaves the sound out.</param>
/// <param name="Curve">How HDR is tone mapped for SDR exports.</param>
public sealed record ClipEdit(TimeSpan Start, TimeSpan End, PixelRect Crop, bool Mute, ToneCurve Curve)
{
    public TimeSpan Duration => End - Start;
}
