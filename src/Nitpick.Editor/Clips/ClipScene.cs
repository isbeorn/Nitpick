using System.Numerics;
using Nitpick.Imaging;
using Box = Nitpick.Editor.Model.Box;

namespace Nitpick.Editor.Clips;

/// <summary>Everything besides the video frame that the canvas picture depends on.</summary>
/// <param name="Width">Canvas size in screen pixels.</param>
/// <param name="View">Recording pixels to screen pixels.</param>
/// <param name="Zoom">Screen pixels per recording pixel.</param>
/// <param name="Area">The visible part of the picture.</param>
/// <param name="Crop">The crop to draw with its handles while cropping, or null.</param>
/// <param name="Scale">Display scaling, for handles.</param>
/// <param name="White">The value SDR white has on this monitor.</param>
/// <param name="Tone">How to tone map the frame, or null to show it as it is.</param>
internal sealed record ClipScene(
    int Width, int Height, Matrix3x2 View, float Zoom, Box Area, Box? Crop, float Scale, float White, ToneMapSettings? Tone);
