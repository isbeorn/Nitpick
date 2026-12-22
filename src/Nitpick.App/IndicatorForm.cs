using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>A small window above all others that never takes the focus and does not appear in captures.</summary>
internal abstract class IndicatorForm : Form
{
    private const int WmDpiChanged = 0x02E0;
    private const int WsExTopmost = 0x00000008;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const uint ExcludeFromCapture = 0x11;
    private const int CornerPreference = 33;
    private const int RoundCorners = 2;

    private readonly bool _clickThrough;
    private readonly bool _rounded;

    /// <param name="clickThrough">Lets all clicks through to the window below and makes this one slightly transparent.</param>
    protected IndicatorForm(Rectangle bounds, bool clickThrough, bool rounded)
    {
        _clickThrough = clickThrough;
        _rounded = rounded;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);

        // Windows lets clicks through to other apps only for windows with an opacity.
        if (clickThrough)
            Opacity = 0.85;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= WsExTopmost | WsExToolWindow | WsExNoActivate | (_clickThrough ? WsExTransparent : 0);
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!SetWindowDisplayAffinity(Handle, ExcludeFromCapture))
            throw new Win32Exception();
        int corners = RoundCorners;
        if (_rounded)
            _ = DwmSetWindowAttribute(Handle, CornerPreference, in corners, sizeof(int));
    }

    /// <summary>Ignores DPI changes, because the window already has its final physical size.</summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmDpiChanged)
            return;
        base.WndProc(ref m);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
