using System.Collections.Concurrent;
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
    private static readonly ConcurrentDictionary<VideoCodec, bool> Encoders = new();

    /// <summary>Whether the graphics card that <see cref="Create"/> uses can encode AV1.</summary>
    public static bool CanEncodeAv1 => CanEncode(VideoCodec.Av1);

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

    /// <summary>Whether the graphics card that <see cref="Create"/> uses can encode a format.</summary>
    internal static bool CanEncode(VideoCodec codec) => Encoders.GetOrAdd(codec, FindEncoder);

    /// <summary>
    /// Whether Windows can decode a format. Not remembered, because the user can install a decoder at any time.
    /// </summary>
    internal static bool CanDecode(VideoCodec codec)
    {
        MediaFactory.MFStartup(useLightVersion: true).CheckError();
        var input = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoEncoder.FormatOf(codec) };
        const EnumFlag kinds = EnumFlag.EnumFlagSyncmft | EnumFlag.EnumFlagAsyncmft | EnumFlag.EnumFlagHardware | EnumFlag.EnumFlagSortandfilter;
        return Exists(EncoderKeys.VideoDecoderCategory, kinds, input, null, null);
    }

    private static unsafe bool FindEncoder(VideoCodec codec)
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

        var output = new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoEncoder.FormatOf(codec) };
        return Exists(EncoderKeys.VideoEncoderCategory, EnumFlag.EnumFlagHardware | EnumFlag.EnumFlagSortandfilter, null, output, options);
    }

    private static unsafe bool Exists(Guid category, EnumFlag kinds, RegisterTypeInfo? input, RegisterTypeInfo? output, IMFAttributes? options)
    {
        MediaFactory.MFTEnum2(category, (uint)kinds, input, output, options, out nint transforms, out uint count);
        for (int i = 0; i < count; i++)
            Marshal.Release(((nint*)transforms)[i]);
        Marshal.FreeCoTaskMem(transforms);
        return count > 0;
    }
}
