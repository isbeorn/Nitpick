using System.Runtime.InteropServices;
using Nitpick.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nitpick.Recording.Clips;

/// <summary>Cuts a part out of a linear picture and resizes it by averaging areas, which does not alias at any factor.</summary>
internal sealed class AreaScaler : IDisposable
{
    private readonly ID3D11DeviceContext _context;
    private readonly PixelRect _region;
    private readonly int _width;
    private readonly int _height;
    private readonly FullScreenPass? _pass;
    private readonly Target? _half;
    private readonly Target _output;

    /// <param name="region">Part of the source to keep.</param>
    /// <param name="width">Width of the result.</param>
    internal AreaScaler(ID3D11Device device, PixelRect region, int width, int height)
    {
        _context = device.ImmediateContext;
        _region = region;
        _width = width;
        _height = height;
        _output = new Target(device, width, height);
        if (region.Width == width && region.Height == height)
            return;

        _pass = new FullScreenPass(device, "AreaScaler.hlsl", Marshal.SizeOf<Constants>());
        _half = new Target(device, width, region.Height);
    }

    /// <summary>Holds the result of <see cref="Apply"/>.</summary>
    internal ID3D11Texture2D Output => _output.Texture;

    internal ID3D11ShaderResourceView OutputView => _output.ShaderView;

    internal void Apply(ID3D11Texture2D source, ID3D11ShaderResourceView sourceView)
    {
        if (_pass is null)
        {
            // Copying keeps a crop that needs no resizing exact.
            _context.CopySubresourceRegion(
                _output.Texture, 0, 0, 0, 0, source, 0, new(_region.X, _region.Y, 0, _region.Right, _region.Bottom, 1));
            return;
        }

        var horizontal = new Constants(_region.X, _region.Y, _region.Width, (float)_region.Width / _width, 1);
        _pass.Draw(_half!.RenderView, _width, _region.Height, in horizontal, sourceView);
        var vertical = new Constants(0, 0, _region.Height, (float)_region.Height / _height, 0);
        _pass.Draw(_output.RenderView, _width, _height, in vertical, _half.ShaderView);
    }

    public void Dispose()
    {
        _half?.Dispose();
        _output.Dispose();
        _pass?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Constants(
        int X, int Y, int Length, float Step, uint IsHorizontal, uint Unused1 = 0, uint Unused2 = 0, uint Unused3 = 0);

    private sealed class Target : IDisposable
    {
        internal Target(ID3D11Device device, int width, int height)
        {
            Texture = device.CreateTexture2D(new Texture2DDescription(
                Format.R16G16B16A16_Float, (uint)width, (uint)height, mipLevels: 1,
                bindFlags: BindFlags.ShaderResource | BindFlags.RenderTarget));
            ShaderView = device.CreateShaderResourceView(Texture);
            RenderView = device.CreateRenderTargetView(Texture);
        }

        internal ID3D11Texture2D Texture { get; }

        internal ID3D11ShaderResourceView ShaderView { get; }

        internal ID3D11RenderTargetView RenderView { get; }

        public void Dispose()
        {
            RenderView.Dispose();
            ShaderView.Dispose();
            Texture.Dispose();
        }
    }
}
