namespace Nitpick.Recording;

/// <summary>What a file written by <see cref="ClipWriter"/> is for, which decides how it is encoded and laid out.</summary>
internal enum ClipPurpose
{
    /// <summary>A recording: encoded in real time and quick to scrub through.</summary>
    Master,

    /// <summary>An export: the best quality the bit rate allows, in formats that play almost everywhere.</summary>
    Sharing,
}
