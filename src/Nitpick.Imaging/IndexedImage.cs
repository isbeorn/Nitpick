using System.Runtime.InteropServices;

namespace Nitpick.Imaging;

/// <summary>An image with at most 256 colors.</summary>
/// <param name="Indices">One palette index per pixel.</param>
/// <param name="Palette">Interleaved 8-bit sRGB RGB.</param>
/// <param name="TransparentIndex">The entry that is fully transparent, or null.</param>
public sealed record IndexedImage(int Width, int Height, byte[] Indices, byte[] Palette, int? TransparentIndex)
{
    private const int MaximumColors = 256;

    /// <summary>Converts an image without changing any color.</summary>
    /// <param name="rgba">8-bit sRGB RGBA.</param>
    /// <returns>Null if the image has too many colors or partly transparent pixels.</returns>
    public static IndexedImage? TryCreate(int width, int height, byte[] rgba)
    {
        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(rgba);
        var entries = new Dictionary<uint, byte>();
        var indices = new byte[pixels.Length];
        var palette = new List<byte>();
        int? transparent = null;
        uint previous = 0;
        byte index = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            uint pixel = pixels[i];
            uint alpha = pixel >> 24;
            if (alpha is not (0 or byte.MaxValue))
                return null;

            // Fully transparent pixels look the same whatever color they have.
            if (alpha == 0)
                pixel = 0;
            if ((i == 0 || pixel != previous) && !entries.TryGetValue(pixel, out index))
            {
                if (entries.Count == MaximumColors)
                    return null;

                index = (byte)entries.Count;
                entries.Add(pixel, index);
                palette.AddRange((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
                if (alpha == 0)
                    transparent = index;
            }

            previous = pixel;
            indices[i] = index;
        }

        return new IndexedImage(width, height, indices, [.. palette], transparent);
    }
}
