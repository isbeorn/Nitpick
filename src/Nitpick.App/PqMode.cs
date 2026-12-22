namespace Nitpick.App;

/// <summary>When an additional PQ file is saved.</summary>
internal enum PqMode
{
    /// <summary>Only if the capture exceeds SDR white or the sRGB gamut.</summary>
    Auto,
    Always,
    Never,
}
