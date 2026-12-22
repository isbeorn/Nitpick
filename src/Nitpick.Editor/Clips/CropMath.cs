using System.Numerics;
using Nitpick.Editor.Model;
using Nitpick.Imaging;

namespace Nitpick.Editor.Clips;

/// <summary>
/// Rules of the video crop: whole pixels, inside the picture, at least <see cref="MinimumSize"/> wide and high, and
/// optionally a fixed shape. Handles are numbered as in <see cref="Box.Handles"/>.
/// </summary>
internal static class CropMath
{
    internal const int MinimumSize = 64;

    /// <summary>Returns width divided by height, or null for any shape.</summary>
    internal static float? Ratio(CropAspect aspect, int width, int height) => aspect switch
    {
        CropAspect.Wide => 16f / 9,
        CropAspect.Tall => 9f / 16,
        CropAspect.Square => 1,
        CropAspect.Original => (float)width / height,
        _ => null,
    };

    /// <summary>Gives a crop a shape: the largest one that fits inside it, around the same center.</summary>
    internal static PixelRect Reshape(PixelRect crop, float? ratio, int width, int height)
    {
        if (ratio is not { } r)
            return crop;

        Vector2 minimum = Minimum(ratio, width, height);
        float w = Math.Clamp(MathF.Min(crop.Width, crop.Height * r), minimum.X, MathF.Min(width, height * r));
        var center = new Vector2(crop.X + crop.Width / 2f, crop.Y + crop.Height / 2f);
        return Place(center - new Vector2(w, w / r) / 2, w, w / r, width, height);
    }

    internal static PixelRect Move(PixelRect crop, Vector2 delta, int width, int height) =>
        Place(new Vector2(crop.X, crop.Y) + delta, crop.Width, crop.Height, width, height);

    /// <summary>Creates a crop from the point where a drag started to the pointer.</summary>
    internal static PixelRect Draw(Vector2 start, Vector2 to, float? ratio, int width, int height) =>
        FromCorner(Vector2.Clamp(start, Vector2.Zero, new Vector2(width, height)), to, ratio, width, height);

    /// <summary>
    /// Moves one handle of a crop. The opposite corner or edge stays, and dragging past it flips the crop. With a
    /// fixed shape, an edge handle also changes the other side, around the middle.
    /// </summary>
    internal static PixelRect Resize(PixelRect crop, int handle, Vector2 to, float? ratio, int width, int height)
    {
        if (handle % 2 == 0)
        {
            var anchor = new Vector2(handle is 0 or 6 ? crop.Right : crop.X, handle is 0 or 2 ? crop.Bottom : crop.Y);
            return FromCorner(anchor, to, ratio, width, height);
        }

        bool horizontal = handle is 3 or 7;
        Vector2 minimum = Minimum(ratio, width, height);
        float fixedEdge = handle switch
        {
            1 => crop.Bottom,
            3 => crop.X,
            5 => crop.Y,
            _ => crop.Right,
        };
        float distance = (horizontal ? to.X : to.Y) - fixedEdge;
        float limit = horizontal ? width : height;
        bool forward = distance > 0 || (distance == 0 && handle is 3 or 5);
        float room = forward ? limit - fixedEdge : fixedEdge;
        float smallest = horizontal ? minimum.X : minimum.Y;
        float largest = MathF.Max(room, smallest);
        if (ratio is { } r)
            largest = MathF.Min(largest, horizontal ? height * r : width / r);

        float length = Math.Clamp(MathF.Abs(distance), smallest, largest);
        float low = forward ? fixedEdge : fixedEdge - length;
        float w = horizontal ? length : ratio * length ?? crop.Width;
        float h = horizontal ? length / ratio ?? crop.Height : length;
        var corner = horizontal
            ? new Vector2(low, crop.Y + (crop.Height - h) / 2)
            : new Vector2(crop.X + (crop.Width - w) / 2, low);
        return Place(corner, w, h, width, height);
    }

    /// <param name="anchor">The corner that stays, inside the picture.</param>
    private static PixelRect FromCorner(Vector2 anchor, Vector2 to, float? ratio, int width, int height)
    {
        Vector2 delta = to - anchor;
        bool right = delta.X >= 0;
        bool down = delta.Y >= 0;
        Vector2 minimum = Minimum(ratio, width, height);

        // Too close to the edge for the smallest size, the anchor gives way.
        float roomX = MathF.Max(right ? width - anchor.X : anchor.X, minimum.X);
        float roomY = MathF.Max(down ? height - anchor.Y : anchor.Y, minimum.Y);
        float w, h;
        if (ratio is { } r)
        {
            w = Math.Clamp(MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Y) * r), minimum.X, MathF.Min(roomX, roomY * r));
            h = w / r;
        }
        else
        {
            w = Math.Clamp(MathF.Abs(delta.X), minimum.X, roomX);
            h = Math.Clamp(MathF.Abs(delta.Y), minimum.Y, roomY);
        }

        return Place(new Vector2(right ? anchor.X : anchor.X - w, down ? anchor.Y : anchor.Y - h), w, h, width, height);
    }

    private static Vector2 Minimum(float? ratio, int width, int height)
    {
        var minimum = new Vector2(Math.Min(MinimumSize, width), Math.Min(MinimumSize, height));
        if (ratio is not { } r)
            return minimum;

        float w = MathF.Max(minimum.X, minimum.Y * r);
        return new Vector2(w, w / r);
    }

    /// <summary>Rounds to whole pixels and moves the rectangle back into the picture.</summary>
    private static PixelRect Place(Vector2 corner, float w, float h, int width, int height)
    {
        int roundedWidth = Math.Clamp((int)MathF.Round(w), 1, width);
        int roundedHeight = Math.Clamp((int)MathF.Round(h), 1, height);
        int x = Math.Clamp((int)MathF.Round(corner.X), 0, width - roundedWidth);
        int y = Math.Clamp((int)MathF.Round(corner.Y), 0, height - roundedHeight);
        return new PixelRect(x, y, roundedWidth, roundedHeight);
    }
}
