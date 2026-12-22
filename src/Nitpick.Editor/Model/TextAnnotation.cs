using System.Numerics;
using Nitpick.Editor.Rendering;

namespace Nitpick.Editor.Model;

/// <summary>Text with its top left corner at <paramref name="Position"/>.</summary>
internal sealed record TextAnnotation(int Id, RgbColor Color, float Size, Vector2 Position, string Text, TextFont Font)
    : Annotation(Id, Color, Size)
{
    internal override Box Bounds
    {
        get
        {
            Vector2 extent = TextLayouts.Measure(Text, Font, Size);
            return new Box(Position.X, Position.Y, Position.X + MathF.Max(extent.X, Size / 4), Position.Y + extent.Y);
        }
    }

    internal override bool Hit(Vector2 point, float tolerance) => Bounds.Inflate(tolerance).Contains(point);

    internal override Annotation Translate(Vector2 delta) => this with { Position = Position + delta };
}
