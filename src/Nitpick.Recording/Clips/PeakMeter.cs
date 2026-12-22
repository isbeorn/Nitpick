using Vortice.Direct3D11;

namespace Nitpick.Recording.Clips;

/// <summary>Measures on the GPU what <see cref="Nitpick.Imaging.HdrContent"/> measures on the CPU.</summary>
internal sealed class PeakMeter : IDisposable
{
    private const int BucketsPerUnit = 64;
    private const int BucketCount = 125 * BucketsPerUnit;

    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11Multithread _multithread;
    private readonly ID3D11ComputeShader _shader;
    private readonly ID3D11Buffer _histogram;
    private readonly ID3D11Buffer _staging;
    private readonly ID3D11UnorderedAccessView _view;

    internal PeakMeter(ID3D11Device device)
    {
        _context = device.ImmediateContext;
        _multithread = _context.QueryInterface<ID3D11Multithread>();
        _shader = device.CreateComputeShader(Shaders.Compile("PeakMeter.hlsl", "ComputeMain", "cs_5_0").Span);
        const uint bytes = BucketCount * sizeof(uint);
        _histogram = device.CreateBuffer(new BufferDescription(
            bytes, BindFlags.UnorderedAccess, miscFlags: ResourceOptionFlags.BufferStructured, structureByteStride: sizeof(uint)));
        _staging = device.CreateBuffer(new BufferDescription(bytes, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        _view = device.CreateUnorderedAccessView(_histogram);
    }

    /// <summary>
    /// The brightest channel relative to SDR white, ignoring the top 0.01% of pixels. Below 1.0 for pictures darker than
    /// SDR white.
    /// </summary>
    internal unsafe float Measure(ID3D11ShaderResourceView picture, int width, int height)
    {
        using var held = new DeviceLock(_multithread);
        _context.ClearState();
        _context.ClearUnorderedAccessView(_view, new Vortice.Mathematics.Int4(0, 0, 0, 0));
        _context.CSSetShader(_shader);
        _context.CSSetShaderResource(0, picture);
        _context.CSSetUnorderedAccessView(0, _view);
        _context.Dispatch((uint)(width + 7) / 8, (uint)(height + 7) / 8, 1);
        _context.ClearState();
        _context.CopyResource(_staging, _histogram);

        MappedSubresource map = _context.Map(_staging, 0, MapMode.Read);
        var counts = new ReadOnlySpan<uint>((void*)map.DataPointer, BucketCount);
        long ignored = (long)width * height / 10_000;
        int bucket = BucketCount - 1;
        for (long seen = counts[bucket]; seen <= ignored && bucket > 0; seen += counts[bucket])
            bucket--;
        _context.Unmap(_staging, 0);
        return bucket / (float)BucketsPerUnit;
    }

    public void Dispose()
    {
        _view.Dispose();
        _staging.Dispose();
        _histogram.Dispose();
        _shader.Dispose();
        _multithread.Dispose();
    }
}
