using System.Numerics;

namespace Nitpick.Editor.Model;

/// <summary>An immutable object drawn over the captured image. All coordinates are image pixels.</summary>
/// <param name="Id">Identifies the object across edits.</param>
/// <param name="Size">Line width, text height, or censor block size, depending on the type.</param>
internal abstract record Annotation(int Id, RgbColor Color, float Size)
{
    /// <summary>Points the user can drag.</summary>
    internal virtual IReadOnlyList<Vector2> Handles => [];

    /// <summary>The visible area.</summary>
    internal abstract Box Bounds { get; }

    /// <summary>Whether visible pixels are within <paramref name="tolerance"/> of a point.</summary>
    internal abstract bool Hit(Vector2 point, float tolerance);

    internal abstract Annotation Translate(Vector2 delta);

    /// <summary>Moves one of <see cref="Handles"/>.</summary>
    internal virtual Annotation MoveHandle(int index, Vector2 to) => this;

    /// <summary>Distance from a point to a line segment.</summary>
    protected static float DistanceToSegment(Vector2 point, Vector2 from, Vector2 to)
    {
        Vector2 line = to - from;
        float lengthSquared = line.LengthSquared();
        float t = lengthSquared > 0 ? Math.Clamp(Vector2.Dot(point - from, line) / lengthSquared, 0, 1) : 0;
        return Vector2.Distance(point, from + line * t);
    }
}
