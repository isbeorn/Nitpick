using System.Numerics;
using Nitpick.Imaging;

namespace Nitpick.Editor.Model;

/// <summary>Hides part of the captured image. <see cref="Annotation.Size"/> is the block size of pixelation and blur.</summary>
internal sealed record CensorAnnotation(int Id, RgbColor Color, float Size, Box Area, CensorMode Mode) : Annotation(Id, Color, Size)
{
    /// <summary>The covered whole pixels. Rounded outward so no partly covered edge can leak content.</summary>
    internal PixelRect Pixels
    {
        get
        {
            (int left, int top) = ((int)MathF.Floor(Area.Left), (int)MathF.Floor(Area.Top));
            return new PixelRect(left, top, (int)MathF.Ceiling(Area.Right) - left, (int)MathF.Ceiling(Area.Bottom) - top);
        }
    }

    internal override IReadOnlyList<Vector2> Handles => Area.Handles;

    internal override Box Bounds => Area;

    internal override bool Hit(Vector2 point, float tolerance) => Area.Inflate(tolerance).Contains(point);

    internal override Annotation Translate(Vector2 delta) => this with { Area = Area.Translate(delta) };

    internal override Annotation MoveHandle(int index, Vector2 to) => this with { Area = Area.MoveHandle(index, to) };
}
