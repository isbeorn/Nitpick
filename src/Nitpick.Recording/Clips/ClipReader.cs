using System.Runtime.InteropServices;
using Nitpick.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nitpick.Recording.Clips;

/// <summary>Decodes a recording frame by frame on the GPU. Use from one thread at a time.</summary>
public sealed class ClipReader : IDisposable
{
    /// <summary>Time between measured frames in ranges too short to judge from key frames.</summary>
    private static readonly TimeSpan ShortStep = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan ShortRange = TimeSpan.FromSeconds(2);

    /// <summary>Most frames <see cref="FindPeak"/> measures in a long range.</summary>
    private const int PeakSamples = 60;

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11Multithread _multithread;
    private readonly VideoSource _source;
    private readonly ID3D11Texture2D _yuv;
    private readonly ID3D11ShaderResourceView _luma;
    private readonly ID3D11ShaderResourceView _chroma;
    private readonly FullScreenPass _convert;
    private readonly Constants _constants;

    /// <param name="device">From <see cref="VideoDevice.Create"/>.</param>
    /// <param name="sdrWhiteNits">Brightness of SDR white when the clip was recorded. Unused for SDR recordings.</param>
    public ClipReader(ID3D11Device device, string file, float sdrWhiteNits)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sdrWhiteNits);
        _device = device;
        _context = device.ImmediateContext;
        _multithread = _context.QueryInterface<ID3D11Multithread>();
        _source = new VideoSource(device, file);
        VideoFile video = _source.File;
        Info = new ClipInfo(video.Picture.Width, video.Picture.Height, video.FramesPerSecond, video.Duration, video.IsHdr, video.HasSound);

        bool hdr = Info.IsHdr;
        _yuv = device.CreateTexture2D(new Texture2DDescription(
            hdr ? Format.P010 : Format.NV12, (uint)Info.Width, (uint)Info.Height, mipLevels: 1, bindFlags: BindFlags.ShaderResource));
        _luma = CreatePlane(hdr ? Format.R16_UNorm : Format.R8_UNorm);
        _chroma = CreatePlane(hdr ? Format.R16G16_UNorm : Format.R8G8_UNorm);
        _convert = new FullScreenPass(device, "ClipReader.hlsl", Marshal.SizeOf<Constants>());
        _constants = new Constants(Info.Width / 2, Info.Height / 2, hdr ? 1u : 0u, sdrWhiteNits, Info.Width - 1, Info.Height - 1, Reduction: 1, Unused: 0);

        ID3D11ShaderResourceView CreatePlane(Format format) => device.CreateShaderResourceView(
            _yuv, new ShaderResourceViewDescription(_yuv, Vortice.Direct3D.ShaderResourceViewDimension.Texture2D, format));
    }

    public ClipInfo Info { get; }

    /// <summary>Makes <see cref="ReadFrame"/> continue with exactly the frame that is visible at <paramref name="time"/>.</summary>
    public void Seek(TimeSpan time) => _source.Seek(time);

    /// <summary>
    /// Decodes the next frame into <paramref name="target"/> as linear BT.709 with SDR white at 1.0, like
    /// <see cref="LinearImage"/>.
    /// </summary>
    /// <param name="target">R16G16B16A16_Float texture of the size <see cref="ClipInfo.SizeAt"/> gives that can be a render target.</param>
    /// <param name="time">When the frame is shown.</param>
    /// <param name="reduction">How many pixels in each direction are averaged into one.</param>
    /// <returns>False at the end of the clip.</returns>
    public bool ReadFrame(ID3D11Texture2D target, out TimeSpan time, int reduction = 1)
    {
        if (!_source.Advance(out time))
            return false;
        DrawCurrent(target, reduction);
        return true;
    }

    /// <summary>Like <see cref="ReadFrame"/> without producing the picture, to catch up when playback is late.</summary>
    public bool SkipFrame(out TimeSpan time) => _source.Advance(out time);

    /// <summary>
    /// Finds the brightness for <see cref="ToneMapSettings.Peak"/> by sampling the key frames of a range. Moves the
    /// reading position.
    /// </summary>
    public float FindPeak(TimeSpan start, TimeSpan end, CancellationToken cancellation)
    {
        // SDR recordings contain nothing brighter than white.
        if (!Info.IsHdr)
            return 1f;

        TimeSpan range = end - start;
        bool exact = range <= ShortRange;
        int samples = exact
            ? Math.Max(1, (int)Math.Ceiling(range / ShortStep))
            : Math.Min(PeakSamples, (int)Math.Ceiling(range / (ShortStep * 5)));
        using var meter = new PeakMeter(_device);
        using ID3D11Texture2D picture = _device.CreateTexture2D(new Texture2DDescription(
            Format.R16G16B16A16_Float, (uint)Info.Width, (uint)Info.Height, mipLevels: 1,
            bindFlags: BindFlags.ShaderResource | BindFlags.RenderTarget));
        using ID3D11ShaderResourceView view = _device.CreateShaderResourceView(picture);

        float peak = 1f;
        TimeSpan? measured = null;
        for (int i = 0; i < samples; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            TimeSpan wanted = start + range * i / samples;

            // Key frames cost one decoded frame each. The first one of a long range may lie before it, so read exactly.
            if (exact || i == 0)
                _source.Seek(wanted);
            else
                _source.SeekKeyFrame(wanted);
            if (!_source.Advance(out TimeSpan time) || time == measured)
                continue;

            measured = time;
            DrawCurrent(picture);
            peak = Math.Max(peak, meter.Measure(view, Info.Width, Info.Height));
        }

        return peak;
    }

    public void Dispose()
    {
        _convert.Dispose();
        _chroma.Dispose();
        _luma.Dispose();
        _yuv.Dispose();
        _source.Dispose();
        _multithread.Dispose();
    }

    /// <summary>The time of the frame <see cref="ReadFrame"/> would return next, without moving. False at the end.</summary>
    internal bool PeekFrame(out TimeSpan time) => _source.Peek(out time);

    /// <summary>Draws the frame last returned by <see cref="ReadFrame"/> or <see cref="SkipFrame"/>.</summary>
    internal void DrawCurrent(ID3D11Texture2D target, int reduction = 1)
    {
        (int width, int height) = Info.SizeAt(reduction);
        Constants constants = _constants with { Reduction = reduction };
        using ID3D11RenderTargetView view = _device.CreateRenderTargetView(target);
        using var held = new DeviceLock(_multithread);
        _source.CopyCurrent(_context, _yuv);
        _convert.Draw(view, width, height, in constants, _luma, _chroma);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Constants(
        float ChromaWidth, float ChromaHeight, uint IsHdr, float SdrWhiteNits, int LastColumn, int LastRow, int Reduction, int Unused);
}
