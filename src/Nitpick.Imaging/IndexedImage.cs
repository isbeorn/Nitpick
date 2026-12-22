namespace Nitpick.Imaging;

/// <summary>An image with at most 256 colors.</summary>
/// <param name="Indices">One palette index per pixel.</param>
/// <param name="Palette">Interleaved 8-bit sRGB RGB.</param>
/// <param name="TransparentIndex">The entry that is fully transparent, or null.</param>
public sealed record IndexedImage(int Width, int Height, byte[] Indices, byte[] Palette, int? TransparentIndex);
