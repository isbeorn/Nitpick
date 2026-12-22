using System.Numerics;
using Nitpick.Editor.Rendering;

namespace Nitpick.Editor.Model;

/// <summary>A numbered circle with an optional pointer and caption.</summary>
/// <param name="Order">Creation order. The shown number is the rank among all numbered items.</param>
/// <param name="Pointer">Where the pointer ends, or null for none.</param>
internal sealed record NumberAnnotation(int Id, RgbColor Color, float Size, Vector2 Center, Vector2? Pointer, string Caption, int Order)
    : Annotation(Id, Color, Size)
{
    internal float Radius => Size * 0.85f;

    /// <summary>Width of the pointer line.</summary>
    internal float PointerSize => MathF.Max(Size / 6, 1.5f);

    /// <summary>Top left corner of the caption's text.</summary>
    internal Vector2 CaptionPosition =>
        new(Center.X + Radius + CaptionPadding * 2, Center.Y - TextLayouts.Measure(Caption, TextFont.Default, CaptionSize).Y / 2);

    internal float CaptionSize => Size * 0.8f;

    internal float CaptionPadding => Size * 0.25f;

    /// <summary>Background of the caption, or null without one.</summary>
    internal Box? CaptionBox
    {
        get
        {
            if (Caption.Length == 0)
                return null;

            Vector2 extent = TextLayouts.Measure(Caption, TextFont.Default, CaptionSize);
            Vector2 position = CaptionPosition;
            return new Box(position.X, position.Y, position.X + extent.X, position.Y + extent.Y).Inflate(CaptionPadding);
        }
    }

    internal override IReadOnlyList<Vector2> Handles => Pointer is { } pointer ? [pointer] : [];

    internal override Box Bounds
    {
        get
        {
            Box circle = new Box(Center.X, Center.Y, Center.X, Center.Y).Inflate(Radius);
            var corners = new List<Vector2> { new(circle.Left, circle.Top), new(circle.Right, circle.Bottom) };
            if (Pointer is { } pointer)
                corners.Add(pointer);
            if (CaptionBox is { } caption)
                corners.AddRange([new(caption.Left, caption.Top), new(caption.Right, caption.Bottom)]);
            return Box.Around(corners);
        }
    }

    internal override bool Hit(Vector2 point, float tolerance) =>
        Vector2.Distance(point, Center) <= Radius + tolerance
        || (CaptionBox?.Inflate(tolerance).Contains(point) ?? false)
        || (Pointer is { } pointer && DistanceToSegment(point, Center, pointer) <= PointerSize / 2 + tolerance);

    internal override Annotation Translate(Vector2 delta) => this with { Center = Center + delta, Pointer = Pointer + delta };

    internal override Annotation MoveHandle(int index, Vector2 to) => this with { Pointer = to };
}
