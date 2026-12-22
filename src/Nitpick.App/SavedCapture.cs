namespace Nitpick.App;

/// <summary>Files written for one capture.</summary>
/// <param name="PqFile">The HDR file, or null if none was written.</param>
/// <param name="Thumbnail">A small preview for the notification.</param>
internal sealed record SavedCapture(string SdrFile, string? PqFile, string Thumbnail, int Width, int Height);
