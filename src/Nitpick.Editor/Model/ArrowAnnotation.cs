using System.Numerics;

namespace Nitpick.Editor.Model;

/// <summary>A straight arrow that points at <paramref name="To"/>.</summary>
internal sealed record ArrowAnnotation(int Id, RgbColor Color, float Size, Vector2 From, Vector2 To) : Annotation(Id, Color, Size)
{
    internal override IReadOnlyList<Vector2> Handles => [From, To];

    internal override Box Bounds => Box.FromPoints(From, To).Inflate(HeadLength(From, To, Size) / 2 + Size / 2);

    internal override bool Hit(Vector2 point, float tolerance) =>
        DistanceToSegment(point, From, To) <= Size / 2 + tolerance
        || Vector2.Distance(point, To) <= HeadLength(From, To, Size) / 2 + tolerance;

    internal override Annotation Translate(Vector2 delta) => this with { From = From + delta, To = To + delta };

    internal override Annotation MoveHandle(int index, Vector2 to) => index == 0 ? this with { From = to } : this with { To = to };

    /// <summary>Length of the arrow head, which never takes more than most of a short arrow.</summary>
    internal static float HeadLength(Vector2 from, Vector2 to, float size) =>
        MathF.Min(size * 3.5f + 6, Vector2.Distance(from, to) * 0.8f);
}
