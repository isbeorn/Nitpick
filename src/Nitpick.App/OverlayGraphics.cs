using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DirectWrite;
using Vortice.DXGI;

namespace Nitpick.App;

/// <summary>Drawing resources shared by the overlay windows of one selection.</summary>
internal sealed class OverlayGraphics : IDisposable
{
    private readonly ID2D1Factory1 _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(Vortice.Direct2D1.FactoryType.SingleThreaded, DebugLevel.None);

    internal OverlayGraphics(ID3D11Device device)
    {
        Device = device;
        using IDXGIDevice dxgiDevice = device.QueryInterface<IDXGIDevice>();
        Direct2D = _factory.CreateDevice(dxgiDevice);
        Composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgiDevice);
    }

    /// <summary>The capture device. Not owned.</summary>
    internal ID3D11Device Device { get; }

    internal ID2D1Device Direct2D { get; }

    /// <summary>Puts the overlay on the screen through the desktop compositor.</summary>
    internal IDCompositionDevice Composition { get; }

    internal IDXGIFactory2 Dxgi { get; } = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);

    internal IDWriteFactory Text { get; } = DWrite.DWriteCreateFactory<IDWriteFactory>(Vortice.DirectWrite.FactoryType.Shared);

    public void Dispose()
    {
        Text.Dispose();
        Dxgi.Dispose();
        Composition.Dispose();
        Direct2D.Dispose();
        _factory.Dispose();
    }
}
