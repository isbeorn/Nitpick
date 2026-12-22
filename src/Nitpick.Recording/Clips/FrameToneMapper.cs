using System.Runtime.InteropServices;
using Nitpick.Imaging;
using Vortice.Direct3D11;

namespace Nitpick.Recording.Clips;

/// <summary>Tone maps linear frames on the GPU with the same curves as <see cref="SdrRenderer"/>.</summary>
public sealed class FrameToneMapper : IDisposable
{
    private readonly ID3D11Device _device;
    private readonly float _sdrWhiteNits;
    private readonly FullScreenPass _pass;

    /// <param name="sdrWhiteNits">Brightness of SDR white when the clip was recorded, which the balanced curve needs.</param>
    public FrameToneMapper(ID3D11Device device, float sdrWhiteNits)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sdrWhiteNits);
        _device = device;
        _sdrWhiteNits = sdrWhiteNits;
        _pass = new FullScreenPass(device, "FrameToneMapper.hlsl", Marshal.SizeOf<Constants>());
    }

    /// <summary>Writes the SDR version of <paramref name="source"/>, still linear with SDR white at 1.0 and nothing outside 0 to 1.</summary>
    /// <param name="source">R16G16B16A16_Float texture that can be a shader resource.</param>
    /// <param name="target">Another texture with the same size and format that can be a render target.</param>
    public void Apply(ID3D11Texture2D source, ID3D11Texture2D target, ToneMapSettings settings)
    {
        double sourcePeak = ColorMath.EncodePq(Math.Max(settings.Peak, 1f) * _sdrWhiteNits);
        double targetPeak = ColorMath.EncodePq(_sdrWhiteNits) / sourcePeak;
        var constants = new Constants(
            settings.Curve == ToneCurve.Soft ? 1u : 0u,
            settings.Curve == ToneCurve.Balanced ? 1u : 0u,
            settings.Peak,
            settings.Exposure,
            _sdrWhiteNits,
            (float)sourcePeak,
            (float)targetPeak,
            (float)(1.5 * targetPeak - 0.5));
        using ID3D11ShaderResourceView input = _device.CreateShaderResourceView(source);
        using ID3D11RenderTargetView output = _device.CreateRenderTargetView(target);
        var size = target.Description;
        _pass.Draw(output, (int)size.Width, (int)size.Height, in constants, input);
    }

    public void Dispose() => _pass.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Constants(
        uint IsSoft, uint IsBalanced, float Peak, float Exposure, float SdrWhiteNits, float SourcePeak, float TargetPeak, float Knee);
}
