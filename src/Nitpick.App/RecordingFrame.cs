using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>A thin frame around the recorded area. Clicks go through it.</summary>
internal sealed class RecordingFrame : IndicatorForm
{
    private const int WsExTransparent = 0x00000020;

    /// <param name="area">The recorded area. The frame lies outside, except where the monitor ends.</param>
    internal RecordingFrame(PixelRect area, PixelRect monitor, float scale)
        : this(Outline(area, monitor, Width(scale)), Width(scale))
    {
    }

    private RecordingFrame(PixelRect outer, int width)
        : base(new Rectangle(outer.X, outer.Y, outer.Width, outer.Height))
    {
        BackColor = RecordingColors.Red;

        // Windows lets clicks through to other apps only for windows with an opacity.
        Opacity = 0.85;
        var ring = new Region(new Rectangle(0, 0, outer.Width, outer.Height));
        ring.Exclude(new Rectangle(width, width, outer.Width - 2 * width, outer.Height - 2 * width));
        Region = ring;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= WsExTransparent;
            return parameters;
        }
    }

    /// <summary>Returns the outer edge of a frame of the given width.</summary>
    internal static PixelRect Outline(PixelRect area, PixelRect monitor, int width) =>
        new PixelRect(area.X - width, area.Y - width, area.Width + 2 * width, area.Height + 2 * width).Intersect(monitor);

    private static new int Width(float scale) => Math.Max((int)MathF.Round(3 * scale), 2);
}
