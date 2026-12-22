using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>The rectangle being drawn, in physical desktop pixels, shared by all overlay windows.</summary>
internal sealed class RegionSelection
{
    /// <summary>Smaller drags count as accidental clicks.</summary>
    private const int MinimumSize = 4;

    private Point? _start;

    internal Point Cursor { get; private set; }

    /// <summary>The current rectangle, or null before a drag starts.</summary>
    internal PixelRect? Area { get; private set; }

    internal void Begin(Point point)
    {
        _start = point;
        Move(point);
    }

    internal void Move(Point point)
    {
        Cursor = point;
        if (_start is not { } start)
            return;

        // Both end pixels are included, so a drag to the screen edge reaches the last pixel.
        Area = new PixelRect(
            Math.Min(start.X, point.X),
            Math.Min(start.Y, point.Y),
            Math.Abs(start.X - point.X) + 1,
            Math.Abs(start.Y - point.Y) + 1);
    }

    /// <summary>Ends the drag and returns the rectangle, or null if it was only a click.</summary>
    internal PixelRect? End(Point point)
    {
        if (_start is null)
            return null;

        Move(point);
        PixelRect? result = Area is { } area && area.Width >= MinimumSize && area.Height >= MinimumSize ? area : null;
        _start = null;
        Area = null;
        return result;
    }
}
