namespace Nitpick.App;

/// <summary>File format of the tone-mapped capture.</summary>
internal enum SdrFormat
{
    /// <summary>PNG whose colors can be off by an invisible amount, which makes it smaller.</summary>
    NearLosslessPng,

    /// <summary>Lossless PNG.</summary>
    Png,
    Jpg,
}
