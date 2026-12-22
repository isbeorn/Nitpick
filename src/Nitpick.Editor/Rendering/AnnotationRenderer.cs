using System.Collections.Immutable;
using System.Numerics;
using Nitpick.Editor.Model;
using Nitpick.Imaging;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Box = Nitpick.Editor.Model.Box;

namespace Nitpick.Editor.Rendering;

/// <summary>
/// Draws the capture and its annotations in linear light, where 1.0 is SDR white. The canvas, the SDR file, and
/// the HDR file all use this, so they show the same annotations.
/// </summary>
internal sealed class AnnotationRenderer(EditorGraphics graphics) : IDisposable
{
    private readonly ID2D1SolidColorBrush _brush = graphics.Context.CreateSolidColorBrush(new Color4(0f, 0f, 0f, 1f), null);

    /// <summary>Paths of visible strokes. Annotations are immutable, so an entry never becomes outdated.</summary>
    private readonly Dictionary<Annotation, ID2D1PathGeometry> _paths = new(ReferenceEqualityComparer.Instance);

    public void Dispose()
    {
        foreach (ID2D1PathGeometry path in _paths.Values)
            path.Dispose();
        _paths.Clear();
        _brush.Dispose();
    }

    /// <summary>Draws into the current target. The caller sets the transform from image to target pixels.</summary>
    internal void Draw(EditorState state, BaseImage image, InterpolationMode interpolation)
    {
        graphics.Context.DrawBitmap(image.Bitmap, 1f, interpolation);
        foreach (Annotation item in state.Items)
            Draw(item, state, image);
        ForgetUnusedPaths(state);
    }

    /// <summary>Renders the cropped result at full resolution.</summary>
    internal LinearImage Render(EditorState state, BaseImage image)
    {
        ID2D1DeviceContext context = graphics.Context;
        (ID3D11Texture2D texture, ID2D1Bitmap1 target) = graphics.CreateTarget(state.Crop.Width, state.Crop.Height);
        using (texture)
        using (target)
        {
            context.Target = target;
            context.BeginDraw();
            context.Clear(new Color4(0f, 0f, 0f, 0f));
            context.Transform = Matrix3x2.CreateTranslation(-state.Crop.X, -state.Crop.Y);
            Draw(state, image, InterpolationMode.NearestNeighbor);
            context.Transform = Matrix3x2.Identity;
            context.EndDraw().CheckError();
            context.Target = null;

            LinearImage result = graphics.ReadBack(texture, image.Image.SdrWhiteNits);
            RemovePremultiplication(result);
            return result;
        }
    }

    #region Objects

    private void Draw(Annotation item, EditorState state, BaseImage image)
    {
        switch (item)
        {
            case StrokeAnnotation stroke:
                DrawStroke(stroke);
                break;
            case ArrowAnnotation arrow:
                DrawArrow(arrow.From, arrow.To, arrow.Size, arrow.Color);
                break;
            case ShapeAnnotation shape:
                DrawShape(shape);
                break;
            case TextAnnotation text:
                DrawText(text.Text, text.Font, text.Size, text.Position, text.Color);
                break;
            case NumberAnnotation number:
                DrawNumber(number, state.NumberOf(number));
                break;
            case CensorAnnotation censor:
                DrawCensor(censor, image);
                break;
            default:
                throw new NotSupportedException($"No drawing for {item.GetType().Name}.");
        }
    }

    private void DrawShape(ShapeAnnotation shape)
    {
        ID2D1DeviceContext context = graphics.Context;
        if (shape.Kind == ShapeKind.Ellipse)
        {
            var ellipse = new Ellipse(shape.Area.Center, shape.Area.Width / 2, shape.Area.Height / 2);
            if (shape.Fill is { } inside)
                context.FillEllipse(ellipse, Brush(inside));
            context.DrawEllipse(ellipse, Brush(shape.Color), shape.Size);
            return;
        }

        if (shape.Fill is { } fill)
            context.FillRectangle(ToRect(shape.Area), Brush(fill));
        context.DrawRectangle(ToRect(shape.Area), Brush(shape.Color), shape.Size);
    }

    private void DrawStroke(StrokeAnnotation stroke)
    {
        ID2D1DeviceContext context = graphics.Context;

        // Taking the darker value of ink and image keeps text readable, and overlapping strokes do not add up.
        context.PrimitiveBlend = stroke.IsMarker ? PrimitiveBlend.Min : PrimitiveBlend.SourceOver;
        if (stroke.Points.Length == 1)
        {
            context.FillEllipse(new Ellipse(stroke.Points[0], stroke.Size / 2, stroke.Size / 2), Brush(stroke.Color));
        }
        else
        {
            if (!_paths.TryGetValue(stroke, out ID2D1PathGeometry? path))
                _paths.Add(stroke, path = CreatePath(stroke.Points));
            context.DrawGeometry(path, Brush(stroke.Color), stroke.Size, graphics.RoundStroke);
        }

        context.PrimitiveBlend = PrimitiveBlend.SourceOver;
    }

    /// <summary>Runs curves through the midpoints of the drawn points, which rounds off jitter and corners.</summary>
    private ID2D1PathGeometry CreatePath(ImmutableArray<Vector2> points)
    {
        ID2D1PathGeometry path = graphics.CreatePath();
        using ID2D1GeometrySink sink = path.Open();
        sink.BeginFigure(points[0], FigureBegin.Hollow);
        for (int i = 1; i < points.Length - 1; i++)
        {
            sink.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = points[i], Point2 = (points[i] + points[i + 1]) / 2 });
        }

        sink.AddLine(points[^1]);
        sink.EndFigure(FigureEnd.Open);
        sink.Close();
        return path;
    }

    private void DrawArrow(Vector2 from, Vector2 to, float size, RgbColor color)
    {
        if (from == to)
            return;

        Vector2 direction = Vector2.Normalize(to - from);
        Vector2 side = new(-direction.Y, direction.X);
        float length = ArrowAnnotation.HeadLength(from, to, size);
        Vector2 back = to - direction * length;

        // The line ends inside the head, so its square end cannot stick out at the tip.
        graphics.Context.DrawLine(from, back + direction * (length * 0.3f), Brush(color), size, graphics.RoundStroke);
        using ID2D1PathGeometry head = graphics.CreatePath();
        using (ID2D1GeometrySink sink = head.Open())
        {
            sink.BeginFigure(to, FigureBegin.Filled);
            sink.AddLine(back + side * (length * 0.45f));
            sink.AddLine(back + direction * (length * 0.18f));
            sink.AddLine(back - side * (length * 0.45f));
            sink.EndFigure(FigureEnd.Closed);
            sink.Close();
        }

        graphics.Context.FillGeometry(head, Brush(color));
    }

    private void DrawNumber(NumberAnnotation number, int value)
    {
        ID2D1DeviceContext context = graphics.Context;
        RgbColor ink = number.Color.IsLight ? new RgbColor(0, 0, 0) : new RgbColor(255, 255, 255);
        if (number.Pointer is { } pointer && Vector2.Distance(pointer, number.Center) > number.Radius)
            DrawArrow(number.Center, pointer, number.PointerSize, number.Color);

        if (number.CaptionBox is { } caption)
        {
            float radius = number.CaptionPadding;
            var box = new System.Drawing.RectangleF(caption.Left, caption.Top, caption.Width, caption.Height);
            context.FillRoundedRectangle(new RoundedRectangle(box, radius, radius), Brush(number.Color));
            DrawText(number.Caption, TextFont.Default, number.CaptionSize, number.CaptionPosition, ink);
        }

        context.FillEllipse(new Ellipse(number.Center, number.Radius, number.Radius), Brush(number.Color));
        string text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float size = text.Length > 2 ? number.Size * 0.75f : number.Size;

        // Digits have no descender, so they sit below the middle of their line.
        const float digitDrop = 0.064f;
        DrawText(text, TextFont.Default, size, number.Center - TextLayouts.Measure(text, TextFont.Default, size) / 2 - new Vector2(0, size * digitDrop), ink);
    }

    private void DrawText(string text, TextFont font, float size, Vector2 position, RgbColor color)
    {
        using IDWriteTextLayout layout = TextLayouts.Create(text, font, size);
        graphics.Context.DrawTextLayout(position, layout, Brush(color), DrawTextOptions.EnableColorFont);
    }

    private void DrawCensor(CensorAnnotation censor, BaseImage image)
    {
        ID2D1DeviceContext context = graphics.Context;
        PixelRect area = censor.Pixels;
        if (area.IsEmpty)
            return;

        var rect = new Rect(area.X, area.Y, area.Width, area.Height);
        context.AntialiasMode = AntialiasMode.Aliased;
        if (censor.Mode == CensorMode.Solid)
        {
            context.FillRectangle(rect, Brush(censor.Color));
        }
        else
        {
            int block = Math.Max(2, (int)MathF.Round(censor.Size));
            ID2D1Bitmap1 blocks = image.GetBlocks(area, block);
            SizeI size = blocks.PixelSize;
            var target = new Vortice.RawRectF(area.X, area.Y, area.X + size.Width * block, area.Y + size.Height * block);
            context.PushAxisAlignedClip(new Vortice.RawRectF(area.X, area.Y, area.Right, area.Bottom), AntialiasMode.Aliased);
            context.DrawBitmap(blocks, target, 1f, InterpolationMode.NearestNeighbor, null, null);

            // Interpolation can be transparent at the edges, so the blur is drawn over the opaque blocks.
            if (censor.Mode == CensorMode.Blur)
                context.DrawBitmap(blocks, target, 1f, InterpolationMode.Cubic, null, null);
            context.PopAxisAlignedClip();
        }

        context.AntialiasMode = AntialiasMode.PerPrimitive;
    }

    #endregion

    #region Helpers

    private ID2D1SolidColorBrush Brush(RgbColor color)
    {
        _brush.Color = new Color4(RgbColor.Linear(color.R), RgbColor.Linear(color.G), RgbColor.Linear(color.B), 1f);
        return _brush;
    }

    private static Rect ToRect(Box box) => new(box.Left, box.Top, box.Width, box.Height);

    private void ForgetUnusedPaths(EditorState state)
    {
        if (_paths.Count <= state.Items.Count)
            return;

        var used = new HashSet<Annotation>(state.Items, ReferenceEqualityComparer.Instance);
        foreach (Annotation unused in _paths.Keys.Where(key => !used.Contains(key)).ToList())
        {
            _paths.Remove(unused, out ID2D1PathGeometry? path);
            path!.Dispose();
        }
    }

    /// <summary>Restores full colors where an annotation's soft edge lies over a transparent area.</summary>
    private static void RemovePremultiplication(LinearImage image) => Parallel.For(0, image.Height, y =>
    {
        Span<Half> row = image.Row(y);
        for (int i = 0; i < row.Length; i += LinearImage.Channels)
        {
            var alpha = (float)row[i + 3];
            if (alpha is <= 0f or >= 1f)
                continue;

            row[i] = (Half)((float)row[i] / alpha);
            row[i + 1] = (Half)((float)row[i + 1] / alpha);
            row[i + 2] = (Half)((float)row[i + 2] / alpha);
        }
    });

    #endregion
}
