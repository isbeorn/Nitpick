namespace Nitpick.Recording;

/// <summary>How well a recording kept up.</summary>
/// <param name="StartDelay">Time from the request to the first frame.</param>
/// <param name="Frames">Frames in the file.</param>
/// <param name="Repeated">Frames that show the same picture as the one before, because nothing new was on screen.</param>
/// <param name="Dropped">Frames left out because the encoder was too slow.</param>
public sealed record RecordingStatistics(string Encoder, TimeSpan StartDelay, long Frames, long Repeated, long Dropped);
