using System.Diagnostics;
using System.Runtime.CompilerServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace Nitpick.Recording.Clips;

/// <summary>Runs a pixel shader once for every pixel of a target.</summary>
internal sealed class FullScreenPass : IDisposable
{
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11Multithread _multithread;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11Buffer _constants;
    private readonly ID3D11SamplerState _sampler;

    /// <param name="file">Embedded HLSL file with a <c>PixelMain</c>.</param>
    /// <param name="constantBytes">Size of the constant buffer, a multiple of 16.</param>
    internal FullScreenPass(ID3D11Device device, string file, int constantBytes)
    {
        _context = device.ImmediateContext;
        _multithread = _context.QueryInterface<ID3D11Multithread>();
        _vertexShader = device.CreateVertexShader(Shaders.Compile("FullScreen.hlsl", "VertexMain", "vs_5_0").Span);
        _pixelShader = device.CreatePixelShader(Shaders.Compile(file, "PixelMain", "ps_5_0").Span);
        _constants = device.CreateBuffer(new BufferDescription((uint)constantBytes, BindFlags.ConstantBuffer));
        _sampler = device.CreateSamplerState(SamplerDescription.LinearClamp);
    }

    /// <param name="first">Shader resource in slot 0.</param>
    /// <param name="second">Shader resource in slot 1, or null.</param>
    internal void Draw<T>(
        ID3D11RenderTargetView target, int width, int height, in T constants, ID3D11ShaderResourceView first, ID3D11ShaderResourceView? second = null)
        where T : unmanaged
    {
        Debug.Assert(Unsafe.SizeOf<T>() == (int)_constants.Description.ByteWidth);
        using var held = new DeviceLock(_multithread);

        // Another user of the device may have left a blend, scissor or geometry stage behind.
        _context.ClearState();
        _context.UpdateSubresource(in constants, _constants);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetShader(_vertexShader);
        _context.PSSetShader(_pixelShader);
        _context.PSSetConstantBuffer(0, _constants);
        _context.PSSetSampler(0, _sampler);
        _context.PSSetShaderResource(0, first);
        if (second is not null)
            _context.PSSetShaderResource(1, second);
        _context.OMSetRenderTargets(target);
        _context.RSSetViewport(0, 0, width, height);
        _context.Draw(3, 0);
        _context.ClearState();
    }

    public void Dispose()
    {
        _sampler.Dispose();
        _constants.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
        _multithread.Dispose();
    }
}
