namespace Nitpick.Imaging;

/// <summary>How brightness above SDR white is fitted into SDR.</summary>
public enum ToneCurve
{
    /// <summary>Leaves everything up to SDR white unchanged and rolls brighter pixels off to white.</summary>
    Exact,

    /// <summary>The ITU-R BT.2390 roll-off. Adapts to the peak, so mild HDR images change little.</summary>
    Balanced,

    /// <summary>A shoulder that starts at half of SDR white. Compresses the most and dims whites the most.</summary>
    Soft,
}
