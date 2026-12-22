using System.Numerics;
using System.Runtime.InteropServices;

namespace Nitpick.Imaging;

/// <summary>
/// Reduces an image to 256 colors, which makes PNG files several times smaller. Images that use no more colors than
/// that stay identical. Otherwise large flat areas keep their exact color, and gradients are dithered.
/// </summary>
public static class PaletteQuantizer
{
    private const int MaximumColors = 256;
    private const int BinBits = 6;
    private const int BinCount = 1 << (3 * BinBits);
    private const int Refinements = 6;

    /// <summary>Rows that share one run of error diffusion. Independent bands can use all processor cores.</summary>
    private const int BandHeight = 128;

    /// <summary>Rows processed before a band starts, so its first visible row already has realistic errors.</summary>
    private const int BandWarmUp = 8;

    /// <summary>How visible an error in red, green, and blue is.</summary>
    private static readonly Vector3 Weights = new(0.55f, 1f, 0.45f);

    /// <param name="rgba">8-bit sRGB RGBA.</param>
    /// <returns>Null if the image has partly transparent pixels, which this format cannot represent well.</returns>
    public static IndexedImage? Reduce(int width, int height, byte[] rgba)
    {
        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(rgba);
        bool hasTransparency = false;
        foreach (uint pixel in pixels)
        {
            uint alpha = pixel >> 24;
            if (alpha is not (0 or 255))
                return null;
            hasTransparency |= alpha == 0;
        }

        int capacity = MaximumColors - (hasTransparency ? 1 : 0);
        if (FindExactColors(pixels, capacity) is { } exact)
            return MapExactly(width, height, pixels, exact, hasTransparency);

        Vector3[] palette = ChoosePalette(pixels, capacity);
        byte[] indices = Dither(width, height, rgba, palette);
        return Create(width, height, indices, palette, hasTransparency);
    }

    #region Exact colors

    /// <summary>Returns the index of each color, or null if there are too many.</summary>
    private static Dictionary<uint, byte>? FindExactColors(ReadOnlySpan<uint> pixels, int capacity)
    {
        var colors = new Dictionary<uint, byte>();
        uint previous = 0;
        foreach (uint pixel in pixels)
        {
            if (pixel == previous || pixel >> 24 == 0)
                continue;

            previous = pixel;
            if (colors.ContainsKey(pixel))
                continue;
            if (colors.Count == capacity)
                return null;
            colors.Add(pixel, (byte)colors.Count);
        }

        return colors;
    }

    private static IndexedImage MapExactly(
        int width, int height, ReadOnlySpan<uint> pixels, Dictionary<uint, byte> colors, bool hasTransparency)
    {
        var palette = new Vector3[colors.Count];
        foreach ((uint color, byte index) in colors)
            palette[index] = Unpack(color);

        var indices = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
            indices[i] = pixels[i] >> 24 == 0 ? (byte)colors.Count : colors[pixels[i]];
        return Create(width, height, indices, palette, hasTransparency);
    }

    private static IndexedImage Create(int width, int height, byte[] indices, Vector3[] palette, bool hasTransparency)
    {
        var bytes = new byte[(palette.Length + (hasTransparency ? 1 : 0)) * 3];
        for (int i = 0; i < palette.Length; i++)
        {
            bytes[i * 3] = (byte)palette[i].X;
            bytes[i * 3 + 1] = (byte)palette[i].Y;
            bytes[i * 3 + 2] = (byte)palette[i].Z;
        }

        return new IndexedImage(width, height, indices, bytes, hasTransparency ? palette.Length : null);
    }

    #endregion

    #region Palette

    /// <summary>Returns whole-numbered colors that represent the image best.</summary>
    private static Vector3[] ChoosePalette(ReadOnlySpan<uint> pixels, int capacity)
    {
        Bin[] bins = CollectBins(pixels);
        List<ArraySegment<Bin>> boxes = SplitIntoBoxes(bins, capacity);
        Vector3[] palette = [.. boxes.Select(box => Average(box))];
        for (int i = 0; i < Refinements; i++)
            Refine(bins, palette);
        KeepDominantColors(bins, palette);
        return palette;
    }

    /// <summary>Groups similar colors and finds the most common exact color of each group.</summary>
    private static Bin[] CollectBins(ReadOnlySpan<uint> pixels)
    {
        var exact = new Dictionary<uint, int>();
        for (int i = 0; i < pixels.Length;)
        {
            int start = i;
            uint pixel = pixels[i];
            while (i < pixels.Length && pixels[i] == pixel)
                i++;
            if (pixel >> 24 != 0)
                CollectionsMarshal.GetValueRefOrAddDefault(exact, pixel, out _) += i - start;
        }

        var bins = new Bin[BinCount];
        foreach ((uint color, int count) in exact)
        {
            ref Bin bin = ref bins[BinIndex(color)];
            bin.Sum += Unpack(color) * count;
            bin.Count += count;
            if (count > bin.DominantCount)
                (bin.Dominant, bin.DominantCount) = (Unpack(color), count);
        }

        Bin[] used = Array.FindAll(bins, bin => bin.Count > 0);
        for (int i = 0; i < used.Length; i++)
        {
            used[i].Mean = used[i].Sum / used[i].Count;

            // Without this, large areas would take almost the whole palette and small details would lose their color.
            used[i].Weight = MathF.Sqrt(used[i].Count);
        }

        return used;
    }

    /// <summary>Repeatedly splits the group of colors with the largest total error.</summary>
    private static List<ArraySegment<Bin>> SplitIntoBoxes(Bin[] bins, int capacity)
    {
        var queue = new PriorityQueue<ArraySegment<Bin>, float>();
        var boxes = new List<ArraySegment<Bin>>();
        Enqueue(new ArraySegment<Bin>(bins));
        while (queue.Count > 0 && queue.Count + boxes.Count < capacity)
        {
            ArraySegment<Bin> box = queue.Dequeue();
            (Vector3 mean, Vector3 variance) = Measure(box);
            int axis = variance.X > variance.Y && variance.X > variance.Z ? 0 : variance.Y > variance.Z ? 1 : 2;
            float middle = mean[axis];
            int split = 0;
            for (int i = 0; i < box.Count; i++)
            {
                if (box[i].Mean[axis] > middle)
                    continue;
                (box[i], box[split]) = (box[split], box[i]);
                split++;
            }

            Enqueue(box[..split]);
            Enqueue(box[split..]);
        }

        while (queue.Count > 0)
            boxes.Add(queue.Dequeue());
        return boxes;

        void Enqueue(ArraySegment<Bin> box)
        {
            Vector3 variance = Measure(box).Variance;
            float error = variance.X + variance.Y + variance.Z;
            if (box.Count == 1 || error <= 0.01f)
                boxes.Add(box);
            else
                queue.Enqueue(box, -error);
        }
    }

    private static (Vector3 Mean, Vector3 Variance) Measure(ArraySegment<Bin> box)
    {
        Vector3 mean = Average(box);
        Vector3 variance = Vector3.Zero;
        foreach (Bin bin in box)
        {
            Vector3 difference = (bin.Mean - mean) * Weights;
            variance += difference * difference * bin.Weight;
        }

        return (mean, variance);
    }

    private static Vector3 Average(ArraySegment<Bin> box)
    {
        Vector3 sum = Vector3.Zero;
        float weight = 0;
        foreach (Bin bin in box)
        {
            sum += bin.Mean * bin.Weight;
            weight += bin.Weight;
        }

        return sum / weight;
    }

    /// <summary>Moves each palette color to the center of the colors that use it.</summary>
    private static void Refine(Bin[] bins, Vector3[] palette)
    {
        var search = new PaletteSearch(palette);
        var sums = new Vector3[palette.Length];
        var weights = new float[palette.Length];
        byte[] nearest = FindNearest(bins, search);
        for (int i = 0; i < bins.Length; i++)
        {
            sums[nearest[i]] += bins[i].Mean * bins[i].Weight;
            weights[nearest[i]] += bins[i].Weight;
        }

        for (int i = 0; i < palette.Length; i++)
        {
            if (weights[i] > 0)
                palette[i] = sums[i] / weights[i];
        }
    }

    /// <summary>Rounds the palette, and uses the exact color wherever one color makes up most of an entry.</summary>
    private static void KeepDominantColors(Bin[] bins, Vector3[] palette)
    {
        byte[] nearest = FindNearest(bins, new PaletteSearch(palette));
        var totals = new long[palette.Length];
        var dominant = new (Vector3 Color, int Count)[palette.Length];
        for (int i = 0; i < bins.Length; i++)
        {
            int entry = nearest[i];
            totals[entry] += bins[i].Count;
            if (bins[i].DominantCount > dominant[entry].Count)
                dominant[entry] = (bins[i].Dominant, bins[i].DominantCount);
        }

        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = dominant[i].Count * 3L > totals[i] && dominant[i].Count > 0
                ? dominant[i].Color
                : Vector3.Clamp(palette[i] + new Vector3(0.5f), Vector3.Zero, new Vector3(255));
            palette[i] = new Vector3(MathF.Floor(palette[i].X), MathF.Floor(palette[i].Y), MathF.Floor(palette[i].Z));
        }
    }

    private static byte[] FindNearest(Bin[] bins, PaletteSearch search)
    {
        var nearest = new byte[bins.Length];
        Parallel.For(0, bins.Length, i => nearest[i] = search.Find(bins[i].Mean));
        return nearest;
    }

    #endregion

    #region Dithering

    /// <summary>Floyd-Steinberg error diffusion. Transparent pixels get the index after the palette.</summary>
    private static byte[] Dither(int width, int height, byte[] rgba, Vector3[] palette)
    {
        var search = new PaletteSearch(palette);
        var indices = new byte[width * height];
        Parallel.For(0, (height + BandHeight - 1) / BandHeight, band =>
        {
            // One extra element on each side saves bounds checks at the image edges.
            var current = new Vector3[width + 2];
            var next = new Vector3[width + 2];
            int first = band * BandHeight;
            int last = Math.Min(first + BandHeight, height);
            for (int y = Math.Max(0, first - BandWarmUp); y < last; y++)
            {
                ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(rgba).Slice(y * width, width);
                Span<byte> target = y < first ? default : indices.AsSpan(y * width, width);
                Vector3 carried = Vector3.Zero;
                uint previousPixel = 0;
                byte previousIndex = 0;
                bool previousExact = false;
                for (int x = 0; x < width; x++)
                {
                    uint pixel = row[x];
                    if (pixel >> 24 == 0)
                    {
                        carried = Vector3.Zero;
                        if (!target.IsEmpty)
                            target[x] = (byte)palette.Length;
                        continue;
                    }

                    // A color in the palette is used as is, so text and flat areas never pick up noise from their surroundings.
                    Vector3 color = Unpack(pixel);
                    if (pixel != previousPixel)
                    {
                        previousPixel = pixel;
                        previousIndex = search.Find(color);
                        previousExact = palette[previousIndex] == color;
                    }

                    byte index = previousIndex;
                    if (previousExact)
                    {
                        carried = Vector3.Zero;
                    }
                    else
                    {
                        Vector3 wanted = Vector3.Clamp(color + current[x + 1] + carried, Vector3.Zero, new Vector3(255));
                        index = search.Find(wanted);
                        Vector3 error = wanted - palette[index];
                        carried = error * (7f / 16);
                        next[x] += error * (3f / 16);
                        next[x + 1] += error * (5f / 16);
                        next[x + 2] += error * (1f / 16);
                    }

                    if (!target.IsEmpty)
                        target[x] = index;
                }

                (current, next) = (next, current);
                Array.Clear(next);
            }
        });
        return indices;
    }

    #endregion

    private static Vector3 Unpack(uint pixel) => new(pixel & 0xFF, (pixel >> 8) & 0xFF, (pixel >> 16) & 0xFF);

    private static int BinIndex(uint pixel)
    {
        const int drop = 8 - BinBits;
        const uint mask = (1 << BinBits) - 1;
        return (int)((((pixel >> drop) & mask) << (2 * BinBits)) | (((pixel >> (8 + drop)) & mask) << BinBits) | ((pixel >> (16 + drop)) & mask));
    }

    /// <summary>Similar colors, counted together.</summary>
    private struct Bin
    {
        public Vector3 Sum;
        public Vector3 Mean;
        public Vector3 Dominant;
        public float Weight;
        public int Count;
        public int DominantCount;
    }

    /// <summary>Finds the closest palette color by comparing several entries at once.</summary>
    private sealed class PaletteSearch
    {
        private readonly float[] _red;
        private readonly float[] _green;
        private readonly float[] _blue;

        internal PaletteSearch(Vector3[] palette)
        {
            int length = (palette.Length + Vector<float>.Count - 1) / Vector<float>.Count * Vector<float>.Count;
            _red = new float[length];
            _green = new float[length];
            _blue = new float[length];

            // Unused entries are too far away to ever be chosen.
            Array.Fill(_red, 1e6f);
            for (int i = 0; i < palette.Length; i++)
            {
                Vector3 color = palette[i] * Weights;
                (_red[i], _green[i], _blue[i]) = (color.X, color.Y, color.Z);
            }
        }

        internal byte Find(Vector3 color)
        {
            color *= Weights;
            var red = new Vector<float>(color.X);
            var green = new Vector<float>(color.Y);
            var blue = new Vector<float>(color.Z);
            var best = new Vector<float>(float.MaxValue);
            Vector<int> bestIndex = Vector<int>.Zero;
            Vector<int> index = Vector<int>.Indices;
            for (int i = 0; i < _red.Length; i += Vector<float>.Count)
            {
                Vector<float> r = new Vector<float>(_red, i) - red;
                Vector<float> g = new Vector<float>(_green, i) - green;
                Vector<float> b = new Vector<float>(_blue, i) - blue;
                Vector<float> distance = r * r + g * g + b * b;
                Vector<int> closer = Vector.LessThan(distance, best);
                best = Vector.ConditionalSelect(closer, distance, best);
                bestIndex = Vector.ConditionalSelect(closer, index, bestIndex);
                index += new Vector<int>(Vector<int>.Count);
            }

            int winner = 0;
            for (int lane = 1; lane < Vector<float>.Count; lane++)
            {
                if (best[lane] < best[winner])
                    winner = lane;
            }

            return (byte)bestIndex[winner];
        }
    }
}
