using Nitpick.Imaging;
using Vortice;
using Vortice.DXGI;

namespace Nitpick.Capture;

/// <summary>Lists connected monitors. The calling process must be per-monitor DPI aware.</summary>
public static class MonitorEnumerator
{
    public static List<MonitorInfo> GetMonitors()
    {
        List<DisplayConfigNative.DisplayColor> colors = DisplayConfigNative.Query();
        var monitors = new List<MonitorInfo>();
        ForEachOutput((_, output) =>
        {
            OutputDescription1 description = output.Description1;
            if (!description.AttachedToDesktop)
                return false;

            // A display connected between both queries has no color entry yet; the next enumeration sees it.
            int color = colors.FindIndex(c => c.DeviceName == description.DeviceName);
            if (color < 0)
                return false;

            RawRect area = description.DesktopCoordinates;
            monitors.Add(new MonitorInfo(
                description.Monitor,
                description.DeviceName,
                colors[color].FriendlyName,
                new PixelRect(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top),
                ToDegrees(description.Rotation),
                colors[color].Mode,
                colors[color].SdrWhiteNits,
                description.MaxLuminance));
            return false;
        });
        return monitors;
    }

    /// <summary>Calls <paramref name="visit"/> for every DXGI output until it returns true.</summary>
    internal static bool ForEachOutput(Func<IDXGIAdapter1, IDXGIOutput6, bool> visit)
    {
        using IDXGIFactory1 factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1? adapter).Success; a++)
        {
            using (adapter)
            {
                for (uint o = 0; adapter!.EnumOutputs(o, out IDXGIOutput? output).Success; o++)
                {
                    using (output)
                    using (IDXGIOutput6 output6 = output!.QueryInterface<IDXGIOutput6>())
                    {
                        if (visit(adapter, output6))
                            return true;
                    }
                }
            }
        }

        return false;
    }

    private static int ToDegrees(ModeRotation rotation) => rotation switch
    {
        ModeRotation.Rotate90 => 90,
        ModeRotation.Rotate180 => 180,
        ModeRotation.Rotate270 => 270,
        _ => 0,
    };
}
