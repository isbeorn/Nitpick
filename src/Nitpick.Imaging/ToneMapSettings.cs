namespace Nitpick.Imaging;

/// <summary>
/// Everything tone mapping depends on. Nothing is derived from the image inside the renderer, so video can
/// later use fixed settings instead of flickering with each frame.
/// </summary>
/// <param name="Peak">Brightness that maps to SDR white, relative to SDR white. Unused by <see cref="ToneCurve.Exact"/>.</param>
/// <param name="Exposure">Linear multiplier applied before the curve.</param>
public sealed record ToneMapSettings(ToneCurve Curve, float Peak = 1f, float Exposure = 1f);
