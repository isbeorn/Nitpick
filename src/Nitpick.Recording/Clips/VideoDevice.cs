using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;

namespace Nitpick.Recording.Clips;

/// <summary>Creates GPU devices that can decode and encode video and be used from several threads.</summary>
public static class VideoDevice
{
    private static readonly Lazy<bool> Av1 = new(FindAv1Encoder);

    /// <summary>Whether the graphics card that <see cref="Create"/> uses can encode AV1.</summary>
    public static bool CanEncodeAv1 => Av1.Value;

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

    private static unsafe bool FindAv1Encoder()
    {
        MediaFactory.MFStartup(useLightVersion: true).CheckError();
        using IDXGIFactory1 factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        if (factory.EnumAdapters1(0, out IDXGIAdapter1? adapter).Failure)
            return false;

        // Another card in the PC may have an encoder that this one cannot use.
        using IMFAttributes options = MediaFactory.MFCreateAttributes(1);
        using (adapter)
        {
            Luid id = adapter.Description1.Luid;
            options.SetBlob(EncoderKeys.EnumAdapterLuid, new Span<byte>(&id, sizeof(Luid)));
        }

        var output = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = EncoderKeys.Av1 };
        MediaFactory.MFTEnum2(
            EncoderKeys.VideoEncoderCategory, (uint)(EnumFlag.EnumFlagHardware | EnumFlag.EnumFlagSortandfilter),
            null, output, options, out nint encoders, out uint count);
        for (int i = 0; i < count; i++)
            Marshal.Release(((nint*)encoders)[i]);
        Marshal.FreeCoTaskMem(encoders);
        return count > 0;
    }
}
