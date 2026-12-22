namespace Nitpick.Editor.Clips;

/// <summary>What playback does next.</summary>
internal enum PlaybackAction
{
    /// <summary>Decode the next frame.</summary>
    Decode,

    /// <summary>Pass over the next frame, because its time is gone.</summary>
    Skip,

    /// <summary>Show the decoded frame.</summary>
    Present,

    /// <summary>Sleep until the next thing is due.</summary>
    Wait,

    /// <summary>The range has been played.</summary>
    Stop,
}
