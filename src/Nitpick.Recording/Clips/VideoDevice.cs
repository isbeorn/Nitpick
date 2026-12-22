using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nitpick.Recording.Clips;

/// <summary>Creates GPU devices that can decode and encode video and be used from several threads.</summary>
public static class VideoDevice
{
    public static ID3D11Device Create()
    {
        D3D11.D3D11CreateDevice(
            (IDXGIAdapter?)null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
            [],
            out ID3D11Device? device).CheckError();
        using ID3D11Multithread multithread = device!.ImmediateContext.QueryInterface<ID3D11Multithread>();
        multithread.SetMultithreadProtected(true);
        return device;
    }
}
