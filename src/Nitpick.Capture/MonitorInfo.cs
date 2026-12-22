using Nitpick.Imaging;

namespace Nitpick.Capture;

/// <summary>A connected monitor and the state needed to interpret its pixels.</summary>
/// <param name="Handle">The <c>HMONITOR</c>.</param>
/// <param name="DeviceName">GDI name such as <c>\\.\DISPLAY1</c>.</param>
/// <param name="Bounds">Position in physical desktop pixels, after rotation.</param>
/// <param name="SdrWhiteNits">Brightness of SDR white. Only meaningful in HDR mode.</param>
/// <param name="MaxNits">Peak brightness the monitor reports.</param>
public sealed record MonitorInfo(
    nint Handle,
    string DeviceName,
    string FriendlyName,
    PixelRect Bounds,
    int RotationDegrees,
    MonitorColorMode ColorMode,
    float SdrWhiteNits,
    float MaxNits)
{
    /// <summary>The value SDR white has in this monitor's half-float composition.</summary>
    public float SdrWhite => ColorMode == MonitorColorMode.Hdr ? SdrWhiteNits / ColorMath.ScRgbWhiteNits : 1f;
}
