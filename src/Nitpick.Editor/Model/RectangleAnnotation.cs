using System.Numerics;

namespace Nitpick.Editor.Model;

/// <summary>An outlined rectangle.</summary>
/// <param name="Fill">Color of the inside, or null to leave it open.</param>
internal sealed record RectangleAnnotation(int Id, RgbColor Color, float Size, Box Area, RgbColor? Fill) : Annotation(Id, Color, Size)
{
    internal override IReadOnlyList<Vector2> Handles => Area.Handles;

    internal override Box Bounds => Area.Inflate(Size / 2);

    /// <summary>The inside of an unfilled rectangle does not count, so shapes can be drawn in it.</summary>
    internal override bool Hit(Vector2 point, float tolerance)
    {
        float reach = Size / 2 + tolerance;
        if (!Area.Inflate(reach).Contains(point))
            return false;
        if (Fill is not null)
            return true;

        Box inside = Area.Inflate(-reach);
        return inside.Width <= 0 || inside.Height <= 0 || !inside.Contains(point);
    }

    internal override Annotation Translate(Vector2 delta) => this with { Area = Area.Translate(delta) };

    internal override Annotation MoveHandle(int index, Vector2 to) => this with { Area = Area.MoveHandle(index, to) };
}
