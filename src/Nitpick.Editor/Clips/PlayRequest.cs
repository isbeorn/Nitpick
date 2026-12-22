namespace Nitpick.Editor.Clips;

/// <summary>Plays a range of frames once.</summary>
/// <param name="Generation">Tells events of this playback apart from those of earlier ones.</param>
/// <param name="From">First frame.</param>
/// <param name="End">Frame to stop at, exclusive.</param>
/// <param name="Sound">Whether to play the sound, if the clip has any.</param>
internal sealed record PlayRequest(int Generation, long From, long End, bool Sound);
