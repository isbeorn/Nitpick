using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Nitpick.Imaging;

namespace Nitpick.Prototype;

/// <summary>
/// An ordinary SDR window showing the same pattern on both sides of its center: every gray, red, green, and
/// blue level, plus a white bar. Place the center on the edge between two monitors.
/// </summary>
internal sealed class SdrFixtureForm : FixtureForm
{
    internal const int PanelWidth = 256 * ColumnWidth;
    internal const int PanelHeight = 5 * RowHeight;

    private const int ColumnWidth = 3;
    private const int RowHeight = 60;

    private readonly Bitmap _pattern;

    internal SdrFixtureForm(PixelRect bounds)
        : base(bounds)
    {
        _pattern = CreatePattern(bounds.Width, PanelHeight);
    }

    /// <summary>The 8-bit color the pattern shows at a position inside one panel.</summary>
    internal static (byte R, byte G, byte B) Expected(int x, int y)
    {
        var level = (byte)(x / ColumnWidth);
        return (y / RowHeight) switch
        {
            0 => (level, level, level),
            1 => (level, 0, 0),
            2 => (0, level, 0),
            3 => (0, 0, level),
            _ => (255, 255, 255),
        };
    }

    protected override void Tick() => Invalidate(HeartbeatArea);

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(_pattern, 0, 0);
        using var brush = new SolidBrush(TickCount % 2 == 0 ? Color.DimGray : Color.Gray);
        e.Graphics.FillRectangle(brush, HeartbeatArea);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _pattern.Dispose();
        base.Dispose(disposing);
    }

    private static Bitmap CreatePattern(int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        var row = new byte[data.Stride];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                (row[x * 4 + 2], row[x * 4 + 1], row[x * 4]) = Expected(x % PanelWidth, y);
            }

            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
        }

        bitmap.UnlockBits(data);
        return bitmap;
    }
}
