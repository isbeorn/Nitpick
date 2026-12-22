using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>A line of text that shows for a moment in a corner of a fullscreen game. Clicks go through it.</summary>
internal sealed class GameMessage : IndicatorForm
{
    private const string Glyph = "\uE81C";
    private const int MessageHeight = 34;
    private const int Gap = 14;
    private const int GlyphSpace = 36;
    private const int EndSpace = 12;
    private const int ShortestTime = 2500;
    private const int TimePerLetter = 60;

    private static GameMessage? _shown;

    private readonly float _scale;
    private readonly Font _glyphFont;
    private readonly System.Windows.Forms.Timer _timer;

    private GameMessage(PixelRect monitor, float scale, string text)
        : base(Place(monitor, scale, text), clickThrough: true, rounded: true)
    {
        _scale = scale;
        Text = text;
        BackColor = ThemeColors.Bar;
        ForeColor = ThemeColors.Text;
        DoubleBuffered = true;
        TopMost = true;
        Font = CreateFont(scale);
        _glyphFont = new Font("Segoe Fluent Icons", 16 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _timer = new System.Windows.Forms.Timer { Interval = Math.Max(ShortestTime, text.Length * TimePerLetter), Enabled = true };
        _timer.Tick += (_, _) => Close();
    }

    /// <summary>Shows a message in place of the previous one.</summary>
    internal static void Show(MonitorInfo monitor, string text)
    {
        _shown?.Close();
        _shown = new GameMessage(monitor.Bounds, MonitorScale.Get(monitor), text);
        _shown.Show();
    }

    /// <summary>The upper right corner of the monitor.</summary>
    internal static Rectangle Place(PixelRect monitor, float scale, string text)
    {
        using Font font = CreateFont(scale);
        int width = (int)((GlyphSpace + EndSpace) * scale) + TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding).Width;
        var gap = (int)(Gap * scale);
        return new Rectangle(monitor.Right - gap - width, monitor.Y + gap, width, (int)(MessageHeight * scale));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var space = (int)(GlyphSpace * _scale);
        TextRenderer.DrawText(
            e.Graphics, Glyph, _glyphFont, new Rectangle(0, 0, space, Height), ForeColor, flags | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(space, 0, Width - space, Height), ForeColor, flags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_shown == this)
                _shown = null;
            _timer.Dispose();
            _glyphFont.Dispose();
            Font.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Font CreateFont(float scale) => new("Segoe UI", 14 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
}
