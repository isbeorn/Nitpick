using Nitpick.Imaging;
using Vortice.Direct2D1;

namespace Nitpick.Editor.Rendering;

/// <summary>An unedited version of the capture that annotations are drawn over: tone mapped, or the HDR original.</summary>
internal sealed class BaseImage(EditorGraphics graphics, LinearImage image) : IDisposable
{
    /// <summary>Resizing a censor area creates many short-lived bitmaps, so only a few are kept.</summary>
    private const int MaximumCachedBlocks = 32;

    private readonly Dictionary<(PixelRect Area, int Block), ID2D1Bitmap1> _blocks = [];

    internal LinearImage Image { get; } = image;

    internal ID2D1Bitmap1 Bitmap { get; } = graphics.Upload(image);

    /// <summary>
    /// Returns one pixel per block of <paramref name="area"/>, each the average of the block. Nothing finer than
    /// a block remains in the result.
    /// </summary>
    internal ID2D1Bitmap1 GetBlocks(PixelRect area, int block)
    {
        if (_blocks.TryGetValue((area, block), out ID2D1Bitmap1? cached))
            return cached;

        if (_blocks.Count >= MaximumCachedBlocks)
            ClearBlocks();
        ID2D1Bitmap1 bitmap = graphics.Upload(Average(area, block));
        _blocks.Add((area, block), bitmap);
        return bitmap;
    }

    public void Dispose()
    {
        ClearBlocks();
        Bitmap.Dispose();
    }

    private void ClearBlocks()
    {
        foreach (ID2D1Bitmap1 bitmap in _blocks.Values)
            bitmap.Dispose();
        _blocks.Clear();
    }

    private LinearImage Average(PixelRect area, int block)
    {
        var result = new LinearImage((area.Width + block - 1) / block, (area.Height + block - 1) / block, Image.SdrWhiteNits);
        var bounds = new PixelRect(0, 0, Image.Width, Image.Height);
        Parallel.For(0, result.Height, row =>
        {
            Span<Half> target = result.Row(row);
            for (int column = 0; column < result.Width; column++)
            {
                PixelRect cell = new PixelRect(area.X + column * block, area.Y + row * block, block, block).Intersect(area).Intersect(bounds);
                float r = 0, g = 0, b = 0;
                for (int y = cell.Y; y < cell.Bottom; y++)
                {
                    ReadOnlySpan<Half> source = Image.Row(y);
                    for (int x = cell.X; x < cell.Right; x++)
                    {
                        r += (float)source[x * 4];
                        g += (float)source[x * 4 + 1];
                        b += (float)source[x * 4 + 2];
                    }
                }

                float scale = cell.IsEmpty ? 0 : 1f / (cell.Width * cell.Height);
                target[column * 4] = (Half)(r * scale);
                target[column * 4 + 1] = (Half)(g * scale);
                target[column * 4 + 2] = (Half)(b * scale);
                target[column * 4 + 3] = Half.One;
            }
        });
        return result;
    }
}
