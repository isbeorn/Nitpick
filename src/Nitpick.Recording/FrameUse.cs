namespace Nitpick.Recording;

/// <summary>What to do with a screen frame.</summary>
internal enum FrameUse
{
    /// <summary>Not needed, the screen is faster than the video.</summary>
    Skip,

    /// <summary>Follows the last used frame too closely. Better than repeating that one if no other frame comes.</summary>
    Spare,

    /// <summary>Belongs to the next video frame.</summary>
    Now,

    /// <summary>Belongs to a later video frame, so the last picture is repeated until then.</summary>
    Later,
}
