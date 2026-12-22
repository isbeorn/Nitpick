using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Nitpick.Editor.Clips;

/// <summary>
/// The strip below the video: preview pictures of the whole clip, the trim handles with the removed parts dimmed,
/// and the playhead.
/// </summary>
internal sealed class Timeline : FrameworkElement
{
    internal const double HandleWidth = 12;

    /// <summary>Space above and below the pictures for the knob of the playhead.</summary>
    private const double Inset = 6;

    private static readonly Brush Track = Frozen(Color.FromRgb(0x10, 0x10, 0x12));
    private static readonly Brush Dim = Frozen(Color.FromArgb(0xB8, 0x10, 0x10, 0x12));
    private static readonly Brush Playhead = Frozen(Colors.White);
    private static readonly Pen Shadow = FrozenPen(Frozen(Color.FromArgb(0x99, 0, 0, 0)), 4);
    private static readonly Pen Line = FrozenPen(Playhead, 2);

    private FrameGrid _frames = new(1, TimeSpan.Zero);
    private long _start;
    private long _end = 1;
    private long _frame;
    private BitmapSource?[] _pictures = [];
    private BitmapSource?[] _previousPictures = [];
    private TimelineHit? _drag;
    private double _grabOffset;

    /// <summary>A trim handle was grabbed.</summary>
    internal event Action? TrimStarted;

    /// <summary>A trim handle moved: the new start and end, and the frame at the handle.</summary>
    internal event Action<long, long, long>? Trimmed;

    internal event Action? TrimEnded;

    /// <summary>The playhead was put on a frame.</summary>
    internal event Action<long>? Scrubbed;

    internal FrameGrid Frames
    {
        set
        {
            _frames = value;
            _end = value.Count;
            InvalidateVisual();
        }
    }

    internal TimelineGeometry Geometry => new(ActualWidth, HandleWidth, _frames.Count);

    /// <summary>Height of the preview pictures in device independent pixels.</summary>
    internal double PictureHeight => Math.Max(ActualHeight - 2 * Inset, 0);

    internal void Update(long start, long end, long frame)
    {
        if ((start, end, frame) == (_start, _end, _frame))
            return;

        (_start, _end, _frame) = (start, end, frame);
        InvalidateVisual();
    }

    /// <summary>Makes room for new pictures. The old ones stay until theirs arrive.</summary>
    internal void ResetPictures(int count)
    {
        if (Array.Exists(_pictures, p => p is not null))
            _previousPictures = _pictures;
        _pictures = new BitmapSource?[count];
        InvalidateVisual();
    }

    internal void SetPicture(int index, BitmapSource picture)
    {
        if (index >= _pictures.Length)
            return;

        _pictures[index] = picture;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        TimelineGeometry geometry = Geometry;
        var accent = (Brush)FindResource("AccentBrush");
        var track = new Rect(geometry.Left, Inset, geometry.TrackWidth, PictureHeight);

        // Without a background, clicks between the drawn parts would pass through.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        drawing.DrawRectangle(Track, null, track);
        for (int i = 0; i < _pictures.Length; i++)
        {
            if ((_pictures[i] ?? Previous(i)) is not { } picture)
                continue;

            var slot = new Rect(track.X + i * track.Width / _pictures.Length, track.Y, track.Width / _pictures.Length, track.Height);
            var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            drawing.DrawRectangle(brush, null, slot);
        }

        double startX = geometry.ToX(_start);
        double endX = geometry.ToX(_end);
        drawing.DrawRectangle(Dim, null, new Rect(track.X, track.Y, Math.Max(startX - track.X, 0), track.Height));
        drawing.DrawRectangle(Dim, null, new Rect(endX, track.Y, Math.Max(track.Right - endX, 0), track.Height));
        drawing.DrawRectangle(accent, null, new Rect(startX, track.Y - 2, Math.Max(endX - startX, 0), 2));
        drawing.DrawRectangle(accent, null, new Rect(startX, track.Bottom, Math.Max(endX - startX, 0), 2));
        DrawHandle(drawing, accent, new Rect(startX - HandleWidth, track.Y - 2, HandleWidth, track.Height + 4));
        DrawHandle(drawing, accent, new Rect(endX, track.Y - 2, HandleWidth, track.Height + 4));

        double x = geometry.ToX(_frame + 0.5);
        drawing.DrawLine(Shadow, new Point(x, 2), new Point(x, ActualHeight - 2));
        drawing.DrawLine(Line, new Point(x, 2), new Point(x, ActualHeight - 2));
        drawing.DrawEllipse(Playhead, null, new Point(x, 4), 4, 4);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        double x = e.GetPosition(this).X;
        TimelineHit hit = Geometry.HitTest(x, _start, _end);
        if (!CaptureMouse())
            return;

        _drag = hit;
        e.Handled = true;
        if (hit == TimelineHit.Track)
        {
            Scrubbed?.Invoke(Geometry.FrameAt(x));
            return;
        }

        _grabOffset = x - Geometry.ToX(hit == TimelineHit.Start ? _start : _end);
        TrimStarted?.Invoke();
        Trimmed?.Invoke(_start, _end, hit == TimelineHit.Start ? _start : _end - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double x = e.GetPosition(this).X;
        TimelineGeometry geometry = Geometry;
        switch (_drag)
        {
            case null:
                Cursor = geometry.HitTest(x, _start, _end) == TimelineHit.Track ? Cursors.Hand : Cursors.SizeWE;
                break;
            case TimelineHit.Track:
                Scrubbed?.Invoke(geometry.FrameAt(x));
                break;
            case TimelineHit.Start:
                long start = geometry.StartAt(x - _grabOffset, _end);
                Trimmed?.Invoke(start, _end, start);
                break;
            case TimelineHit.End:
                long end = geometry.EndAt(x - _grabOffset, _start);
                Trimmed?.Invoke(_start, end, end - 1);
                break;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        TimelineHit? drag = _drag;
        _drag = null;
        if (drag is TimelineHit.Start or TimelineHit.End)
            TrimEnded?.Invoke();
    }

    private static void DrawHandle(DrawingContext drawing, Brush brush, Rect area)
    {
        drawing.DrawRoundedRectangle(brush, null, area, 3, 3);
        double x = area.X + area.Width / 2;
        drawing.DrawLine(Line, new Point(x, area.Y + area.Height * 0.35), new Point(x, area.Y + area.Height * 0.65));
    }

    private BitmapSource? Previous(int index) =>
        _previousPictures.Length == 0 ? null : _previousPictures[(int)((index + 0.5) * _previousPictures.Length / _pictures.Length)];

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
