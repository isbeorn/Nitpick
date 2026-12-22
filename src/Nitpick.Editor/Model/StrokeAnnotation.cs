using System.Collections.Immutable;
using System.Numerics;

namespace Nitpick.Editor.Model;

/// <summary>A freehand line, drawn as a smoothed curve through its points.</summary>
/// <param name="IsMarker">Highlights like a text marker instead of covering the image.</param>
internal sealed record StrokeAnnotation(int Id, RgbColor Color, float Size, ImmutableArray<Vector2> Points, bool IsMarker)
    : Annotation(Id, Color, Size)
{
    private Box PointBox => Box.Around(Points);

    internal override IReadOnlyList<Vector2> Handles => PointBox.Handles;

    internal override Box Bounds => PointBox.Inflate(Size / 2);

    internal override bool Hit(Vector2 point, float tolerance)
    {
        float reach = Size / 2 + tolerance;
        if (!PointBox.Inflate(reach).Contains(point))
            return false;
        if (Points.Length == 1)
            return Vector2.Distance(point, Points[0]) <= reach;

        for (int i = 1; i < Points.Length; i++)
        {
            if (DistanceToSegment(point, Points[i - 1], Points[i]) <= reach)
                return true;
        }

        return false;
    }

    internal override Annotation Translate(Vector2 delta) => this with { Points = [.. Points.Select(p => p + delta)] };

    /// <summary>Scales the whole stroke.</summary>
    internal override Annotation MoveHandle(int index, Vector2 to)
    {
        Box from = PointBox;
        Box target = from.MoveHandle(index, to);

        // A straight horizontal or vertical line has no extent to scale in the other direction.
        float scaleX = from.Width >= 1 ? target.Width / from.Width : 1;
        float scaleY = from.Height >= 1 ? target.Height / from.Height : 1;
        return this with
        {
            Points = [.. Points.Select(p => new Vector2(target.Left + (p.X - from.Left) * scaleX, target.Top + (p.Y - from.Top) * scaleY))],
        };
    }
}
