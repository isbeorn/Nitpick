namespace Nitpick.Imaging;

/// <summary>One captured monitor in upright orientation, as linear scRGB half floats.</summary>
/// <param name="Bounds">Position of the monitor in physical desktop pixels.</param>
/// <param name="SdrWhite">The scRGB value of SDR white: nits / 80 on an HDR monitor, 1.0 on an SDR monitor.</param>
/// <param name="Pixels">Interleaved RGBA rows without padding.</param>
public sealed record MonitorFrame(PixelRect Bounds, float SdrWhite, Half[] Pixels);
