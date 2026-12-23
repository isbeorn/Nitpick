using System.Windows.Media;
using System.Windows.Media.Imaging;
using Nitpick.Editor.Rendering;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using Vortice.Direct3D11;

namespace Nitpick.Editor.Clips;

/// <summary>
/// Turns decoded frames into small SDR pictures for the timeline. Scales and tone maps on the GPU, so only the small
/// picture is read back.
/// </summary>
internal sealed class ThumbnailRenderer : IDisposable
{
    /// <summary>Largest reduction of the decoded frame. The rest is left to the mip levels.</summary>
    private const int MaxReduction = 4;

    private readonly EditorGraphics _graphics;
    private readonly ClipReader _reader;
    private readonly float _sdrWhiteNits;
    private readonly FrameToneMapper? _mapper;

    private ID3D11Texture2D? _frame;
    private ID3D11Texture2D? _mips;
    private ID3D11ShaderResourceView? _mipView;
    private ID3D11Texture2D? _small;
    private ID3D11Texture2D? _mapped;
    private int _reduction;
    private int _level;
    private int _height;

    /// <param name="graphics">The device of the reader. Owned by the caller.</param>
    internal ThumbnailRenderer(EditorGraphics graphics, ClipReader reader, float sdrWhiteNits)
    {
        _graphics = graphics;
        _reader = reader;
        _sdrWhiteNits = sdrWhiteNits;
        _mapper = reader.Info.IsHdr ? new FrameToneMapper(graphics.Device, sdrWhiteNits) : null;
    }

    /// <summary>Returns a picture of the frame at <paramref name="time"/>, or null if there is none.</summary>
    /// <param name="height">The picture is at least this high, unless the clip is smaller, and less than twice as high.</param>
    internal BitmapSource? Render(TimeSpan time, int height)
    {
        if (height != _height)
            CreateTextures(height);

        _reader.Seek(time);
        if (!_reader.ReadFrame(_frame!, out _, _reduction))
            return null;

        ID3D11DeviceContext context = _graphics.Device.ImmediateContext;
        context.CopySubresourceRegion(_mips!, 0, 0, 0, 0, _frame!, 0);
        context.GenerateMips(_mipView!);
        context.CopySubresourceRegion(_small!, 0, 0, 0, 0, _mips!, (uint)_level);

        ID3D11Texture2D picture = _small!;
        if (_mapper is not null)
        {
            // The only curve that does not depend on the peak of the clip, which may not be known yet.
            _mapper.Apply(_small!, _mapped!, new ToneMapSettings(ToneCurve.Exact));
            picture = _mapped!;
        }

        LinearImage image = _graphics.ReadBack(picture, _sdrWhiteNits);
        byte[] pixels = SdrRenderer.Encode(image);
        for (int i = 0; i < pixels.Length; i += LinearImage.Channels)
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);

        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, pixels, image.Width * LinearImage.Channels);
        bitmap.Freeze();
        return bitmap;
    }

    public void Dispose()
    {
        ReleaseTextures();
        _mapper?.Dispose();
    }

    private void CreateTextures(int height)
    {
        ReleaseTextures();
        _reduction = Math.Clamp(_reader.Info.Height / height, 1, MaxReduction);
        (int width, int full) = _reader.Info.SizeAt(_reduction);
        _level = 0;
        while (full >> (_level + 1) >= height)
            _level++;

        _frame = Create(width, full, 1, ResourceOptionFlags.None);
        _mips = Create(width, full, _level + 1, ResourceOptionFlags.GenerateMips);
        _mipView = _graphics.Device.CreateShaderResourceView(_mips);
        _small = Create(Math.Max(width >> _level, 1), Math.Max(full >> _level, 1), 1, ResourceOptionFlags.None);
        if (_mapper is not null)
            _mapped = Create(Math.Max(width >> _level, 1), Math.Max(full >> _level, 1), 1, ResourceOptionFlags.None);
        _height = height;
    }

    private ID3D11Texture2D Create(int width, int height, int mipLevels, ResourceOptionFlags options)
    {
        var description = new Texture2DDescription(
            EditorGraphics.PixelFormat, (uint)width, (uint)height, 1, (uint)mipLevels, BindFlags.ShaderResource | BindFlags.RenderTarget)
        {
            MiscFlags = options,
        };
        return _graphics.Device.CreateTexture2D(description);
    }

    private void ReleaseTextures()
    {
        _mapped?.Dispose();
        _small?.Dispose();
        _mipView?.Dispose();
        _mips?.Dispose();
        _frame?.Dispose();
        _mapped = null;
        _small = null;
        _mipView = null;
        _mips = null;
        _frame = null;
        _height = 0;
    }
}
