using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Shows in a corner of a fullscreen game that it is being recorded. Clicks go through it.</summary>
internal sealed class RecordingTimer : IndicatorForm
{
    private const int TimerHeight = 30;
    private const int Gap = 14;
    private const int DotSpace = 28;
    private const int EndSpace = 10;

    private const nint Topmost = -1;
    private const uint NoSize = 0x01;
    private const uint NoMove = 0x02;
    private const uint NoActivate = 0x10;

    private readonly float _scale;
    private string _time = "";

    /// <param name="widestTime">Decides the size, so it does not change during the recording.</param>
    internal RecordingTimer(PixelRect monitor, float scale, string widestTime)
        : base(Place(monitor, scale, widestTime), clickThrough: true, rounded: true)
    {
        _scale = scale;
        Text = "Nitpick recording";
        BackColor = RecordingColors.Bar;
        ForeColor = RecordingColors.Text;
        DoubleBuffered = true;
        Font = CreateFont(scale);
    }

    internal void ShowTime(string time)
    {
        // Every redraw makes Windows compose the game with this window again.
        if (time == _time)
            return;

        _time = time;
        Invalidate();

        // Some games put themselves above other windows whenever they get the focus.
        SetWindowPos(Handle, Topmost, 0, 0, 0, 0, NoSize | NoMove | NoActivate);
    }

    /// <summary>The upper right corner of the monitor.</summary>
    internal static Rectangle Place(PixelRect monitor, float scale, string widestTime)
    {
        using Font font = CreateFont(scale);
        int width = (int)((DotSpace + EndSpace) * scale) + TextRenderer.MeasureText(widestTime, font, Size.Empty, TextFormatFlags.NoPadding).Width;
        var gap = (int)(Gap * scale);
        return new Rectangle(monitor.Right - gap - width, monitor.Y + gap, width, (int)(TimerHeight * scale));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(RecordingColors.Red);
        float dot = 10 * _scale;
        e.Graphics.FillEllipse(brush, 10 * _scale, (Height - dot) / 2, dot, dot);
        var text = new Rectangle((int)(DotSpace * _scale), 0, Width - (int)(DotSpace * _scale), Height);
        TextRenderer.DrawText(e.Graphics, _time, Font, text, ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Font.Dispose();
        base.Dispose(disposing);
    }

    private static Font CreateFont(float scale) => new("Segoe UI", 14 * scale, FontStyle.Regular, GraphicsUnit.Pixel);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
