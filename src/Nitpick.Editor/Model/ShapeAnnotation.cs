using System.Numerics;

namespace Nitpick.Editor.Model;

/// <summary>An outlined rectangle or ellipse.</summary>
/// <param name="Area">The rectangle, or the box around the ellipse.</param>
/// <param name="Fill">Color of the inside, or null to leave it open.</param>
internal sealed record ShapeAnnotation(int Id, RgbColor Color, float Size, Box Area, RgbColor? Fill, ShapeKind Kind)
    : Annotation(Id, Color, Size)
{
    internal override IReadOnlyList<Vector2> Handles => Area.Handles;

    internal override Box Bounds => Area.Inflate(Size / 2);

    /// <summary>The inside of an unfilled shape does not count, so others can be drawn in it.</summary>
    internal override bool Hit(Vector2 point, float tolerance)
    {
        float reach = Size / 2 + tolerance;
        return IsInside(Area.Inflate(reach), point) && (Fill is not null || !IsInside(Area.Inflate(-reach), point));
    }

    internal override Annotation Translate(Vector2 delta) => this with { Area = Area.Translate(delta) };

    internal override Annotation MoveHandle(int index, Vector2 to) => this with { Area = Area.MoveHandle(index, to) };

    private bool IsInside(Box box, Vector2 point)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return false;
        if (Kind == ShapeKind.Rectangle)
            return box.Contains(point);

        // Scaled to a circle with a diameter of 1.
        Vector2 fromCenter = (point - box.Center) / new Vector2(box.Width, box.Height);
        return fromCenter.LengthSquared() <= 0.25f;
    }
}
