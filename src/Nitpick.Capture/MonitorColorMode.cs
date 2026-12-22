namespace Nitpick.Capture;

/// <summary>How Windows composes a monitor. The values match <c>DISPLAYCONFIG_ADVANCED_COLOR_MODE</c>.</summary>
public enum MonitorColorMode
{
    /// <summary>8-bit sRGB composition.</summary>
    Sdr = 0,

    /// <summary>SDR with automatic color management: half-float composition where 1.0 is SDR white.</summary>
    WideGamut = 1,

    /// <summary>HDR: half-float composition where 1.0 is 80 nits.</summary>
    Hdr = 2,
}
