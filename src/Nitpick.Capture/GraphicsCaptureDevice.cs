using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Nitpick.Capture;

/// <summary>
/// The GPU device shared by all Windows.Graphics.Capture sessions. Its immediate context is not thread-safe:
/// never draw with <see cref="Device"/> while a frame is being read.
/// </summary>
public sealed class GraphicsCaptureDevice : IDisposable
{
    public GraphicsCaptureDevice()
    {
        D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [], out ID3D11Device? device)
            .CheckError();
        Device = device!;
        using IDXGIDevice dxgiDevice = Device.QueryInterface<IDXGIDevice>();
        Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out nint inspectable));
        try
        {
            WinRtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            Marshal.Release(inspectable);
        }
    }

    public ID3D11Device Device { get; }

    internal IDirect3DDevice WinRtDevice { get; }

    /// <summary>Starts capturing a monitor. Dispose the session to stop.</summary>
    /// <param name="hideBorder">Asks Windows not to draw its capture border.</param>
    /// <param name="includeCursor">Draws the mouse cursor into the captured frames.</param>
    public GraphicsCaptureMonitorSession Open(MonitorInfo monitor, bool hideBorder = true, bool includeCursor = false)
    {
        // DisplayId and HMONITOR share the same numeric value.
        GraphicsCaptureItem item = GraphicsCaptureItem.TryCreateFromDisplayId(new Windows.Graphics.DisplayId((ulong)monitor.Handle))
            ?? throw new InvalidOperationException($"Windows refused to capture {monitor.DeviceName}.");
        return new GraphicsCaptureMonitorSession(this, item, monitor, hideBorder, includeCursor);
    }

    public void Dispose()
    {
        WinRtDevice.Dispose();
        Device.Dispose();
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
}
