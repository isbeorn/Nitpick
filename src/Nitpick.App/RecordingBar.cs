using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Shows the length of the recording and a stop button. Can be dragged out of the way.</summary>
internal sealed class RecordingBar : IndicatorForm
{
    private const int BarWidth = 156;
    private const int BarHeight = 40;
    private const int Gap = 10;

    private const int WmNcLeftButtonDown = 0x00A1;
    private const int HitCaption = 2;
    private const int CornerPreference = 33;

    private readonly float _scale;
    private readonly Label _time;

    internal RecordingBar(PixelRect area, PixelRect monitor, float scale)
        : base(Place(area, monitor, scale))
    {
        _scale = scale;
        Text = "Nitpick recording";
        BackColor = RecordingColors.Bar;
        ForeColor = RecordingColors.Text;
        DoubleBuffered = true;
        Font = new Font("Segoe UI", 14 * scale, FontStyle.Regular, GraphicsUnit.Pixel);

        var stop = new Button
        {
            Text = "Stop",
            FlatStyle = FlatStyle.Flat,
            BackColor = RecordingColors.BarHover,
            TabStop = false,
            Bounds = Scale(88, 6, 62, 28),
        };
        stop.FlatAppearance.BorderSize = 0;
        stop.FlatAppearance.MouseOverBackColor = RecordingColors.Red;
        stop.Click += (_, _) => StopClicked?.Invoke();

        _time = new Label
        {
            Text = "0:00",
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            Bounds = Scale(30, 0, 58, BarHeight),
        };
        _time.MouseDown += (_, e) => Drag(e);
        Controls.Add(stop);
        Controls.Add(_time);
    }

    internal event Action? StopClicked;

    internal void ShowTime(TimeSpan elapsed) => _time.Text = Format(elapsed);

    internal static string Format(TimeSpan elapsed) => elapsed.ToString(elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");

    /// <summary>Below the area, above it if there is no room, or inside it if it fills the monitor.</summary>
    internal static Rectangle Place(PixelRect area, PixelRect monitor, float scale)
    {
        var width = (int)(BarWidth * scale);
        var height = (int)(BarHeight * scale);
        var gap = (int)(Gap * scale);
        int x = Math.Clamp(area.X + (area.Width - width) / 2, monitor.X, monitor.Right - width);
        int y = area.Bottom + gap;
        if (y + height > monitor.Bottom)
            y = area.Y - gap - height;
        if (y < monitor.Y)
            y = area.Y + gap;
        return new Rectangle(x, y, width, height);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int rounded = 2;
        _ = DwmSetWindowAttribute(Handle, CornerPreference, in rounded, sizeof(int));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(RecordingColors.Red);
        e.Graphics.FillEllipse(brush, Scale(12, 14, 12, 12));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Drag(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Font.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Lets Windows move the window as if it had a title bar.</summary>
    private void Drag(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;

        ReleaseCapture();
        SendMessage(Handle, WmNcLeftButtonDown, HitCaption, 0);
    }

    private Rectangle Scale(int x, int y, int width, int height) =>
        new((int)(x * _scale), (int)(y * _scale), (int)(width * _scale), (int)(height * _scale));

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
