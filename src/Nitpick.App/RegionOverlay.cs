using System.Runtime.InteropServices;
using Nitpick.Capture;
using Nitpick.Imaging;
using Vortice.Direct3D11;

namespace Nitpick.App;

/// <summary>Lets the user draw a region on frozen captures of all monitors.</summary>
internal static class RegionOverlay
{
    /// <summary>Returns the drawn region in physical desktop pixels, or null if the user cancelled.</summary>
    internal static async Task<PixelRect?> SelectAsync(ID3D11Device device, IReadOnlyList<MonitorInfo> monitors, MonitorFrame[] frames)
    {
        using var graphics = new OverlayGraphics(device);
        var selection = new RegionSelection();
        var result = new TaskCompletionSource<PixelRect?>();
        var forms = new List<OverlayForm>(frames.Length);
        nint previous = GetForegroundWindow();
        try
        {
            for (int i = 0; i < frames.Length; i++)
            {
                var form = new OverlayForm(graphics, monitors[i], frames[i], selection);
                forms.Add(form);
                form.Cancelled += () => result.TrySetResult(null);
                form.PointerDown += point => Update(() => selection.Begin(point));
                form.PointerMoved += point => Update(() => selection.Move(point));
                form.PointerUp += point =>
                {
                    if (selection.End(point) is { } area)
                        result.TrySetResult(area);
                    else
                        forms.ForEach(f => f.Invalidate());
                };
            }

            // Losing focus does not cancel: another app may take it at any moment, and a click takes it back.
            forms.ForEach(f => f.Show());
            OverlayForm focused = forms.Find(f => f.Bounds.Contains(Cursor.Position)) ?? forms[0];
            SetForegroundWindow(focused.Handle);
            focused.Activate();
            return await result.Task;
        }
        finally
        {
            forms.ForEach(f => f.Dispose());
            SetForegroundWindow(previous);
        }

        void Update(Action change)
        {
            change();
            forms.ForEach(f => f.Invalidate());
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
