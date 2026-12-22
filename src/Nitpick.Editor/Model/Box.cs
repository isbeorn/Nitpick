using System.Numerics;

namespace Nitpick.Editor.Model;

/// <summary>A rectangle in image pixels with ordered edges.</summary>
internal readonly record struct Box(float Left, float Top, float Right, float Bottom)
{
    internal float Width => Right - Left;

    internal float Height => Bottom - Top;

    internal Vector2 Center => new((Left + Right) / 2, (Top + Bottom) / 2);

    /// <summary>Corners and edge centers, clockwise from the top left.</summary>
    internal IReadOnlyList<Vector2> Handles =>
    [
        new(Left, Top), new(Center.X, Top), new(Right, Top), new(Right, Center.Y),
        new(Right, Bottom), new(Center.X, Bottom), new(Left, Bottom), new(Left, Center.Y),
    ];

    internal static Box FromPoints(Vector2 a, Vector2 b) =>
        new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.X, b.X), MathF.Max(a.Y, b.Y));

    /// <summary>Returns the smallest box around all points.</summary>
    internal static Box Around(IEnumerable<Vector2> points)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (Vector2 point in points)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        return FromPoints(min, max);
    }

    internal bool Contains(Vector2 point) => point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;

    /// <summary>Grows every side, or shrinks it if <paramref name="amount"/> is negative.</summary>
    internal Box Inflate(float amount) => new(Left - amount, Top - amount, Right + amount, Bottom + amount);

    internal Box Translate(Vector2 delta) => new(Left + delta.X, Top + delta.Y, Right + delta.X, Bottom + delta.Y);

    /// <summary>Moves one of <see cref="Handles"/>. Dragging past the opposite edge flips the box.</summary>
    internal Box MoveHandle(int index, Vector2 to)
    {
        float left = index is 0 or 6 or 7 ? to.X : Left;
        float right = index is 2 or 3 or 4 ? to.X : Right;
        float top = index is 0 or 1 or 2 ? to.Y : Top;
        float bottom = index is 4 or 5 or 6 ? to.Y : Bottom;
        return FromPoints(new Vector2(left, top), new Vector2(right, bottom));
    }
}
