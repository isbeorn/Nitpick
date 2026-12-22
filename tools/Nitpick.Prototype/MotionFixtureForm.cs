using System.Diagnostics;
using System.Media;
using System.Runtime.InteropServices;
using Nitpick.Imaging;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Nitpick.Prototype;

/// <summary>
/// Behaves like a demanding HDR game: draws moving detail as fast as it can. The top left corner shows the
/// time in milliseconds as 32 black or white squares, and the whole top edge flashes with a beep every second.
/// </summary>
internal sealed class MotionFixtureForm : FixtureForm
{
    internal const int BitSize = 32;
    internal const int BitCount = 32;

    private const string Shader = """
        cbuffer Constants : register(b0) { float Time; uint Stamp; uint Flash; uint Load; };

        float4 VertexMain(uint id : SV_VertexID) : SV_Position
        {
            float2 corner = float2((id << 1) & 2, id & 2);
            return float4(corner * float2(2, -2) + float2(-1, 1), 0, 1);
        }

        float4 PixelMain(float4 position : SV_Position) : SV_Target
        {
            int2 cell = int2(position.xy) / 32;
            if (cell.y == 0 && cell.x < 32)
                return (Stamp >> cell.x) & 1 ? 2.5 : 0;
            if (cell.y == 1)
                return Flash ? 2.5 : 0;

            float2 p = position.xy / 90 + float2(Time * 3, Time);
            float value = 0;
            for (uint i = 0; i < Load; i++)
            {
                p = float2(p.x * 0.8 + p.y * 0.6, p.y * 0.8 - p.x * 0.6) * (i < 50 ? 1.07 : 1);
                value += sin(p.x + Time + i) * cos(p.y - Time);
            }

            value = value / sqrt(Load) + 0.5;
            return float4(value * 3, value * value * 2, 1 - value, 1);
        }
        """;

    private readonly int _load;
    private readonly int _interval;
    private readonly ID3D11Device _device;
    private readonly IDXGISwapChain1 _swapChain;
    private readonly ID3D11Buffer _constants;
    private readonly Thread _thread;
    private readonly SoundPlayer _beep = new(CreateBeep());
    private volatile bool _closing;

    /// <param name="load">Work per pixel. More makes the test game slower.</param>
    /// <param name="interval">Monitor refreshes per frame, or 0 to draw as fast as possible.</param>
    internal MotionFixtureForm(PixelRect bounds, int load, int interval)
        : base(bounds)
    {
        _load = load;
        _interval = interval;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = false;
        D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [], out ID3D11Device? device)
            .CheckError();
        _device = device!;
        _constants = _device.CreateBuffer([new Constants(0, 0, 0, 0)], BindFlags.ConstantBuffer);
        using IDXGIFactory2 factory = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);
        _swapChain = factory.CreateSwapChainForHwnd(_device, Handle, new SwapChainDescription1(
            (uint)bounds.Width, (uint)bounds.Height, Format.R16G16B16A16_Float, stereo: false, Usage.RenderTargetOutput,
            bufferCount: 3, Scaling.None, SwapEffect.FlipDiscard, AlphaMode.Ignore, SwapChainFlags.AllowTearing));
        using IDXGISwapChain3 swapChain3 = _swapChain.QueryInterface<IDXGISwapChain3>();
        swapChain3.SetColorSpace1(ColorSpaceType.RgbFullG10NoneP709);
        _beep.Load();
        _thread = new Thread(Render) { IsBackground = true };
    }

    /// <summary>Milliseconds each frame took.</summary>
    internal List<double> FrameTimes { get; } = [];

    protected override void Tick()
    {
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _thread.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closing)
        {
            _closing = true;
            if (_thread.IsAlive)
                _thread.Join();
            _constants.Dispose();
            _swapChain.Dispose();
            _device.Dispose();
            _beep.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Render()
    {
        ID3D11DeviceContext context = _device.ImmediateContext;
        using ID3D11VertexShader vertexShader = _device.CreateVertexShader(Compile("VertexMain", "vs_5_0").Span);
        using ID3D11PixelShader pixelShader = _device.CreatePixelShader(Compile("PixelMain", "ps_5_0").Span);
        long previous = Stopwatch.GetTimestamp();
        long second = -1;
        while (!_closing)
        {
            TimeSpan now = Stopwatch.GetElapsedTime(0);
            if ((long)now.TotalSeconds != second)
            {
                second = (long)now.TotalSeconds;
                _beep.Play();
            }

            bool flash = now.Milliseconds < 100;
            context.UpdateSubresource(
                [new Constants((float)(now.TotalSeconds % 1000), (uint)now.TotalMilliseconds, flash ? 1u : 0u, (uint)_load)], _constants);
            using (ID3D11Texture2D buffer = _swapChain.GetBuffer<ID3D11Texture2D>(0))
            using (ID3D11RenderTargetView view = _device.CreateRenderTargetView(buffer))
            {
                context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                context.VSSetShader(vertexShader);
                context.PSSetShader(pixelShader);
                context.PSSetConstantBuffer(0, _constants);
                context.OMSetRenderTargets(view);
                context.RSSetViewport(0, 0, ClientSize.Width, ClientSize.Height);
                context.Draw(3, 0);
            }

            _swapChain.Present((uint)_interval, _interval > 0 ? PresentFlags.None : PresentFlags.AllowTearing).CheckError();
            long current = Stopwatch.GetTimestamp();
            FrameTimes.Add(Stopwatch.GetElapsedTime(previous, current).TotalMilliseconds);
            previous = current;
        }

        static ReadOnlyMemory<byte> Compile(string entry, string profile) =>
            Compiler.Compile(Shader, entry, "motion", profile, ShaderFlags.OptimizationLevel3, EffectFlags.None);
    }

    /// <summary>A quiet 100 ms tone at 1 kHz as a WAV file.</summary>
    private static MemoryStream CreateBeep()
    {
        const int rate = 48000;
        const int samples = rate / 10;
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + samples * 2);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(samples * 2);
            for (int i = 0; i < samples; i++)
                writer.Write((short)(Math.Sin(2 * Math.PI * 1000 * i / rate) * 0.02 * short.MaxValue));
        }

        stream.Position = 0;
        return stream;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Constants(float Time, uint Stamp, uint Flash, uint Load);
}
