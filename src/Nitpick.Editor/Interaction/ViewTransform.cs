using System.Numerics;
using Nitpick.Editor.Model;

namespace Nitpick.Editor.Interaction;

/// <summary>Maps image pixels to physical screen pixels of the canvas. Zoom 1 shows one image pixel per screen pixel.</summary>
internal sealed class ViewTransform
{
    internal const float MinimumZoom = 0.05f;
    internal const float MaximumZoom = 32;

    private readonly float _margin;
    private float _top;
    private Vector2 _viewport = Vector2.One;
    private Vector2 _center;

    /// <param name="margin">Space around a fitted image in screen pixels.</param>
    /// <param name="top">Extra space above a fitted image, for controls that float over the canvas.</param>
    internal ViewTransform(Box area, float margin, float top)
    {
        _margin = margin;
        _top = top;
        Area = area;
        Fit();
    }

    /// <summary>The visible part of the image: the crop, or everything while cropping.</summary>
    internal Box Area { get; private set; }

    internal float Zoom { get; private set; }

    /// <summary>Whether the zoom follows the window size.</summary>
    internal bool IsFit { get; private set; }

    /// <summary>Image to screen. The offset is whole pixels, so 100% stays sharp.</summary>
    internal Matrix3x2 Matrix
    {
        get
        {
            Vector2 offset = _viewport / 2 - _center * Zoom;
            return Matrix3x2.CreateScale(Zoom) * Matrix3x2.CreateTranslation(MathF.Round(offset.X), MathF.Round(offset.Y));
        }
    }

    internal Vector2 ToImage(Vector2 screen)
    {
        Matrix3x2.Invert(Matrix, out Matrix3x2 inverse);
        return Vector2.Transform(screen, inverse);
    }

    /// <summary>Shows the whole area, never larger than 100%.</summary>
    internal void Fit()
    {
        IsFit = true;
        Vector2 space = Vector2.Max(_viewport - new Vector2(2 * _margin, 2 * _margin + _top), Vector2.One);
        Zoom = Math.Clamp(MathF.Min(space.X / Area.Width, space.Y / Area.Height), MinimumZoom, 1);
        _center = Area.Center - new Vector2(0, _top / 2 / Zoom);
    }

    /// <summary>Refits, or keeps a manual zoom and the center of the view.</summary>
    internal void Resize(Vector2 viewport)
    {
        _viewport = viewport;
        if (IsFit)
            Fit();
    }

    internal void SetArea(Box area) => SetArea(area, _top);

    /// <inheritdoc cref="ViewTransform(Box, float, float)"/>
    internal void SetArea(Box area, float top)
    {
        if (area == Area && top == _top)
            return;

        Area = area;
        _top = top;
        if (IsFit)
            Fit();
        else
            KeepInside();
    }

    /// <summary>Zooms manually and keeps the image point under <paramref name="anchor"/> in place.</summary>
    internal void ZoomTo(float zoom, Vector2 anchor)
    {
        Vector2 fixedPoint = ToImage(anchor);
        IsFit = false;
        Zoom = Math.Clamp(zoom, MinimumZoom, MaximumZoom);
        _center = fixedPoint + (_viewport / 2 - anchor) / Zoom;
        KeepInside();
    }

    /// <summary>Zooms manually around the middle of the view.</summary>
    internal void ZoomTo(float zoom) => ZoomTo(zoom, _viewport / 2);

    internal void Pan(Vector2 screenDelta)
    {
        IsFit = false;
        _center -= screenDelta / Zoom;
        KeepInside();
    }

    private void KeepInside() =>
        _center = Vector2.Clamp(_center, new Vector2(Area.Left, Area.Top), new Vector2(Area.Right, Area.Bottom));
}
