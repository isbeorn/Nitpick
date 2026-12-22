namespace Nitpick.App;

/// <summary>File format of the tone-mapped capture.</summary>
internal enum SdrFormat
{
    /// <summary>PNG with a palette of up to 256 colors, several times smaller.</summary>
    CompressedPng,

    /// <summary>Lossless PNG.</summary>
    Png,
    Jpg,
}
