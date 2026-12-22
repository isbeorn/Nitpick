using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>A menu that looks like those of the editor, without starting the editor's thread.</summary>
internal sealed class TrayMenu : ContextMenuStrip
{
    private const int ItemHeight = 34;
    private const int SeparatorHeight = 9;
    private const int SmallestWidth = 230;
    private const int Border = 5;

    private const int CornerPreference = 33;
    private const int BorderColor = 34;
    private const int RoundCorners = 2;

    private readonly TrayMenuRenderer _renderer = new();
    private Size _size;
    private Point? _place;

    internal TrayMenu()
    {
        Renderer = _renderer;
        BackColor = ThemeColors.Bar;
        ShowImageMargin = false;
        ShowItemToolTips = false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int corners = RoundCorners;
        _ = DwmSetWindowAttribute(Handle, CornerPreference, in corners, sizeof(int));
        int border = ColorTranslator.ToWin32(ThemeColors.Line);
        _ = DwmSetWindowAttribute(Handle, BorderColor, in border, sizeof(int));
    }

    public override Size GetPreferredSize(Size proposedSize) => _size;

    protected override void OnOpening(CancelEventArgs e)
    {
        base.OnOpening(e);

        // A submenu was arranged together with its parent, before Windows Forms chose its place.
        if (e.Cancel || OwnerItem is not null)
            return;

        Point cursor = Cursor.Position;
        Arrange(MonitorScale.Get(cursor));
        _place = Place(cursor, _size, Screen.GetBounds(cursor));
        Location = _place.Value;
    }

    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        base.OnClosed(e);
        _place = null;
    }

    /// <summary>Keeps the chosen place. Windows Forms sets its own afterwards, made for the size of the last opening.</summary>
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        Point place = _place ?? new Point(x, y);
        base.SetBoundsCore(place.X, place.Y, width, height, specified);
    }

    /// <summary>Above and to the left of the cursor, because the tray is usually in the lower right corner.</summary>
    internal static Point Place(Point cursor, Size size, Rectangle screen)
    {
        int x = cursor.X - size.Width >= screen.Left ? cursor.X - size.Width : cursor.X;
        int y = cursor.Y - size.Height >= screen.Top ? cursor.Y - size.Height : cursor.Y;
        return new Point(
            Math.Max(screen.Left, Math.Min(x, screen.Right - size.Width)), Math.Max(screen.Top, Math.Min(y, screen.Bottom - size.Height)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _renderer.Dispose();
    }

    /// <summary>Sizes all items for the monitor the menu opens on.</summary>
    private void Arrange(float scale)
    {
        SuspendLayout();
        _renderer.SetScale(scale);
        var border = (int)(Border * scale);

        // Items fill the whole width and are drawn with a margin, because Windows Forms ignores a padding at the left.
        Padding = new Padding(0, border, 0, border);
        List<ToolStripItem> items = [.. Items.Cast<ToolStripItem>().Where(item => item.Available)];
        int width = Math.Max((int)(SmallestWidth * scale), items.Select(_renderer.MeasureWidth).DefaultIfEmpty().Max());
        foreach (ToolStripItem item in items)
        {
            item.AutoSize = false;
            item.Margin = Padding.Empty;
            item.Size = new Size(width, (int)((item is ToolStripSeparator ? SeparatorHeight : ItemHeight) * scale));
            if (item is ToolStripMenuItem { HasDropDownItems: true, DropDown: TrayMenu submenu })
                submenu.Arrange(scale);
        }

        _size = new Size(width, items.Sum(item => item.Height) + Padding.Vertical);
        ResumeLayout();
        Size = _size;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
