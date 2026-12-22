using System.Drawing.Drawing2D;

namespace Nitpick.App;

/// <summary>Draws the items of a <see cref="TrayMenu"/>.</summary>
internal sealed class TrayMenuRenderer : ToolStripRenderer, IDisposable
{
    private const int TextStart = 46;
    private const int TextEnd = 38;
    private const int Inset = 5;
    private const int CornerRadius = 5;
    private const string SubmenuGlyph = "\uE76C";

    private const TextFormatFlags LeftText = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private float _scale = 1;
    private Font _text = CreateText(1);
    private Font _icons = CreateIcons(1);

    internal void SetScale(float scale)
    {
        if (scale == _scale)
            return;

        Dispose();
        _scale = scale;
        _text = CreateText(scale);
        _icons = CreateIcons(scale);
    }

    /// <summary>Width an item needs, including its icon.</summary>
    internal int MeasureWidth(ToolStripItem item) =>
        TextRenderer.MeasureText(item.Text, _text, Size.Empty, LeftText).Width + Scale(TextStart + TextEnd);

    public void Dispose()
    {
        _text.Dispose();
        _icons.Dispose();
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(ThemeColors.Bar);

    /// <summary>Draws the whole item, so that its parts follow this layout and not that of Windows Forms.</summary>
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        Graphics graphics = e.Graphics;
        var bounds = new Rectangle(Point.Empty, e.Item.Size);
        bool open = e.Item is ToolStripMenuItem { DropDown.Visible: true };
        if (e.Item.Enabled && (e.Item.Selected || open))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(ThemeColors.BarHover);
            using var shape = new GraphicsPath();
            shape.AddRoundedRectangle(Rectangle.Inflate(bounds, -Scale(Inset), 0), new Size(Scale(CornerRadius) * 2, Scale(CornerRadius) * 2));
            graphics.FillPath(brush, shape);
        }

        Color color = e.Item.Enabled ? ThemeColors.Text : ThemeColors.Disabled;
        if (e.Item is TrayMenuItem item)
        {
            var icon = new Rectangle(0, 0, Scale(TextStart), bounds.Height);
            DrawText(item.Glyph, _icons, icon, item.Enabled ? item.GlyphColor : color, TextFormatFlags.HorizontalCenter);
        }

        DrawText(e.Item.Text, _text, Rectangle.FromLTRB(Scale(TextStart), 0, bounds.Right, bounds.Bottom), color, TextFormatFlags.Left);
        if (e.Item is ToolStripMenuItem { HasDropDownItems: true })
            DrawText(SubmenuGlyph, _icons, new Rectangle(bounds.Right - Scale(TextEnd), 0, Scale(TextEnd), bounds.Height), color, TextFormatFlags.HorizontalCenter);

        void DrawText(string? text, Font font, Rectangle area, Color textColor, TextFormatFlags alignment) =>
            TextRenderer.DrawText(graphics, text, font, area, textColor, LeftText | alignment);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(ThemeColors.Line);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, Scale(8), y, e.Item.Width - Scale(8), y);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        // Windows draws the border around the rounded corners.
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // Already drawn with the background.
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        // Already drawn with the background.
    }

    private int Scale(int size) => (int)(size * _scale);

    private static Font CreateText(float scale) => new("Segoe UI Variable Text", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);

    private static Font CreateIcons(float scale) => new("Segoe Fluent Icons", 15 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
}
