namespace Nitpick.Imaging;

/// <summary>Combines monitor captures with different white levels into one master image.</summary>
public static class RegionCompositor
{
    /// <summary>
    /// Copies <paramref name="region"/> out of <paramref name="frames"/>, scaling each so SDR white becomes 1.0.
    /// Pixels no monitor covers stay transparent black.
    /// </summary>
    public static LinearImage Compose(IReadOnlyList<MonitorFrame> frames, PixelRect region, float sdrWhiteNits)
    {
        var image = new LinearImage(region.Width, region.Height, sdrWhiteNits);
        foreach (MonitorFrame frame in frames)
        {
            PixelRect overlap = frame.Bounds.Intersect(region);
            if (overlap.IsEmpty)
                continue;

            float scale = 1f / frame.SdrWhite;
            Parallel.For(overlap.Y, overlap.Bottom, y =>
            {
                int sourceStart = ((y - frame.Bounds.Y) * frame.Bounds.Width + overlap.X - frame.Bounds.X) * LinearImage.Channels;
                ReadOnlySpan<Half> source = frame.Pixels.AsSpan(sourceStart, overlap.Width * LinearImage.Channels);
                Span<Half> target = image.Row(y - region.Y).Slice((overlap.X - region.X) * LinearImage.Channels, source.Length);
                for (int i = 0; i < source.Length; i += LinearImage.Channels)
                {
                    target[i] = (Half)((float)source[i] * scale);
                    target[i + 1] = (Half)((float)source[i + 1] * scale);
                    target[i + 2] = (Half)((float)source[i + 2] * scale);
                    target[i + 3] = Half.One;
                }
            });
        }

        return image;
    }
}
