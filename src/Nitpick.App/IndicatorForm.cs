using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>A small window above all others that never takes the focus and does not appear in captures.</summary>
internal abstract class IndicatorForm : Form
{
    private const int WmDpiChanged = 0x02E0;
    private const int WsExTopmost = 0x00000008;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const uint ExcludeFromCapture = 0x11;

    protected IndicatorForm(Rectangle bounds)
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= WsExTopmost | WsExToolWindow | WsExNoActivate;
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!SetWindowDisplayAffinity(Handle, ExcludeFromCapture))
            throw new Win32Exception();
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
}
