using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace Nitpick.Recording;

/// <summary>Writes an MP4 file with the hardware encoders Windows offers for a GPU device.</summary>
internal sealed class ClipWriter : IDisposable
{
    /// <summary>Frames the encoder may hold before new ones are dropped.</summary>
    private const int MaxPendingFrames = 16;

    private const int OutOfSamples = unchecked((int)0xC00D4A3E);

    private readonly VideoSettings _settings;
    private readonly IMFDXGIDeviceManager _manager;
    private readonly IMFVideoSampleAllocatorEx _allocator;
    private readonly IMFSinkWriter _writer;
    private readonly int _videoStream;
    private readonly int? _soundStream;
    private long _soundFrames;
    private PreciseTimer? _timer;

    static ClipWriter() => MediaFactory.MFStartup(useLightVersion: true).CheckError();

    /// <param name="path">Ends in <c>.mp4</c>.</param>
    /// <param name="device">Must allow video and use from several threads.</param>
    /// <param name="soundBitsPerSecond">AAC bit rate, 96,000 to 192,000 in steps of 32,000, or 0 for no sound.</param>
    internal ClipWriter(string path, ID3D11Device device, VideoSettings settings, int soundBitsPerSecond, ClipPurpose purpose)
    {
        _settings = settings;
        _manager = MediaFactory.MFCreateDXGIDeviceManager();
        _manager.ResetDevice(device).CheckError();

        using IMFAttributes options = MediaFactory.MFCreateAttributes(3);
        options.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u);
        options.Set(SinkWriterAttributeKeys.D3DManager, _manager);

        // Waiting for the encoder would delay the capture. The limited number of frames bounds memory instead.
        options.Set(SinkWriterAttributeKeys.DisableThrottling, 1u);
        _writer = MediaFactory.MFCreateSinkWriterFromURL(path, null!, options);

        using IMFMediaType input = CreateVideoType(settings.IsHdr ? VideoFormatGuids.P010 : VideoFormatGuids.NV12);
        using (IMFMediaType output = CreateVideoType(FormatOf(settings.Codec)))
        {
            output.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)settings.BitsPerSecond);
            if (settings.Codec == VideoCodec.Hevc)
                output.Set(MediaTypeAttributeKeys.Mpeg2Profile, settings.IsHdr ? 2u : 1u);
            else if (settings.Codec == VideoCodec.Av1)
                output.Set(MediaTypeAttributeKeys.Mpeg2Profile, settings.IsHdr ? EncoderKeys.Av1Main10Bit : EncoderKeys.Av1Main8Bit);
            else if (settings.Codec == VideoCodec.H264 && purpose == ClipPurpose.Sharing)
                output.Set(MediaTypeAttributeKeys.Mpeg2Profile, EncoderKeys.H264HighProfile);
            _videoStream = _writer.AddStream(output);
        }

        using (IMFAttributes encoding = CreateEncoding(purpose))
            _writer.SetInputMediaType(_videoStream, input, encoding);

        if (soundBitsPerSecond > 0)
            _soundStream = AddSound(soundBitsPerSecond);

        _allocator = new IMFVideoSampleAllocatorEx(MediaFactory.MFCreateVideoSampleAllocatorEx(typeof(IMFVideoSampleAllocatorEx).GUID));
        _allocator.SetDirectXManager(_manager);
        using IMFAttributes textures = MediaFactory.MFCreateAttributes(2);
        textures.Set(EncoderKeys.TextureBindFlags, (uint)(BindFlags.RenderTarget | BindFlags.ShaderResource));
        _allocator.InitializeSampleAllocatorEx(2, MaxPendingFrames, textures, input);
        _writer.BeginWriting();
    }

    /// <summary>The encoder Windows picked.</summary>
    internal string EncoderName
    {
        get
        {
            using IMFSinkWriterEx writer = _writer.QueryInterface<IMFSinkWriterEx>();
            for (int i = 0; ; i++)
            {
                try
                {
                    writer.GetTransformForStream(_videoStream, i, out Guid category, out IMFTransform transform);
                    using (transform)
                    {
                        if (category == EncoderKeys.VideoEncoderCategory)
                            return transform.Attributes.GetString(EncoderKeys.FriendlyName);
                    }
                }
                catch (SharpGenException)
                {
                    return "unknown";
                }
            }
        }
    }

    /// <summary>Writes one frame. Returns false if the encoder is too far behind, so the frame was dropped.</summary>
    /// <param name="draw">Fills one slice of an NV12 or P010 texture.</param>
    internal bool WriteFrame(long frame, Action<ID3D11Texture2D, uint> draw)
    {
        IMFSample sample;
        try
        {
            sample = _allocator.AllocateSample();
        }
        catch (SharpGenException exception) when (exception.HResult == OutOfSamples)
        {
            return false;
        }

        using (sample)
        {
            using IMFMediaBuffer buffer = sample.GetBufferByIndex(0);
            using IMFDXGIBuffer surface = buffer.QueryInterface<IMFDXGIBuffer>();
            using var texture = new ID3D11Texture2D(surface.GetResource(typeof(ID3D11Texture2D).GUID));
            draw(texture, surface.SubresourceIndex);
            buffer.CurrentLength = buffer.MaxLength;
            TimeSpan time = _settings.TimeOf(frame);
            sample.SampleTime = time.Ticks;
            sample.SampleDuration = (_settings.TimeOf(frame + 1) - time).Ticks;
            _writer.WriteSample(_videoStream, sample);
        }

        return true;
    }

    /// <summary>Like <see cref="WriteFrame"/>, but waits for the encoder instead of dropping the frame.</summary>
    internal void WriteFrameWhenReady(long frame, Action<ID3D11Texture2D, uint> draw, CancellationToken cancellation)
    {
        while (!WriteFrame(frame, draw))
        {
            cancellation.ThrowIfCancellationRequested();
            _timer ??= new PreciseTimer();
            _timer.Set(TimeSpan.FromMilliseconds(2));
            _timer.WaitOne();
        }
    }

    /// <summary>Appends interleaved stereo samples at 48 kHz.</summary>
    internal unsafe void WriteSound(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty)
            return;

        using IMFMediaBuffer buffer = MediaFactory.MFCreateMemoryBuffer(samples.Length * sizeof(short));
        buffer.Lock(out nint data, out _, out _);
        var target = new Span<short>((void*)data, samples.Length);
        for (int i = 0; i < samples.Length; i++)
            target[i] = (short)MathF.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
        buffer.Unlock();
        buffer.CurrentLength = samples.Length * sizeof(short);

        int frames = samples.Length / SoundRecorder.Channels;
        using IMFSample sample = MediaFactory.MFCreateSample();
        sample.AddBuffer(buffer);
        sample.SampleTime = SoundTime(_soundFrames);
        sample.SampleDuration = SoundTime(_soundFrames + frames) - sample.SampleTime;
        _soundFrames += frames;
        _writer.WriteSample(_soundStream!.Value, sample);

        static long SoundTime(long frames) => frames * TimeSpan.TicksPerSecond / SoundRecorder.SampleRate;
    }

    /// <summary>Waits for the encoder and completes the file. Without this call the file cannot be played.</summary>
    internal void Complete() => _writer.Finalize();

    public void Dispose()
    {
        _timer?.Dispose();
        _writer.Dispose();
        _allocator.UninitializeSampleAllocator();
        _allocator.Dispose();
        _manager.Dispose();
    }

    private static Guid FormatOf(VideoCodec codec) => codec switch
    {
        VideoCodec.H264 => VideoFormatGuids.H264,
        VideoCodec.Hevc => VideoFormatGuids.Hevc,
        VideoCodec.Av1 => EncoderKeys.Av1,
        _ => throw new ArgumentOutOfRangeException(nameof(codec), codec, null),
    };

    private IMFMediaType CreateVideoType(Guid format)
    {
        IMFMediaType type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        type.Set(MediaTypeAttributeKeys.Subtype, format);
        type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
        MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, (uint)_settings.Width, (uint)_settings.Height).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, (uint)_settings.FramesPerSecond, 1).CheckError();
        MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError();
        type.Set(MediaTypeAttributeKeys.VideoPrimaries, _settings.IsHdr ? 9u : 2u);
        type.Set(MediaTypeAttributeKeys.TransferFunction, _settings.IsHdr ? 15u : 5u);
        type.Set(MediaTypeAttributeKeys.YuvMatrix, _settings.IsHdr ? 4u : 1u);
        type.Set(MediaTypeAttributeKeys.VideoNominalRange, 2u);
        return type;
    }

    private IMFAttributes CreateEncoding(ClipPurpose purpose)
    {
        uint bits = (uint)_settings.BitsPerSecond;
        IMFAttributes encoding = MediaFactory.MFCreateAttributes(6);
        encoding.Set(EncoderKeys.MeanBitRate, bits);
        if (purpose == ClipPurpose.Master)
        {
            encoding.Set(EncoderKeys.RateControlMode, EncoderKeys.UnconstrainedVbr);

            // Two key frames per second keep scrubbing in the clip editor fast.
            encoding.Set(EncoderKeys.GopSize, (uint)Math.Max(1, _settings.FramesPerSecond / 2));
        }
        else
        {
            encoding.Set(EncoderKeys.RateControlMode, EncoderKeys.PeakConstrainedVbr);
            encoding.Set(EncoderKeys.MaxBitRate, (uint)Math.Min(bits * 3L / 2, uint.MaxValue));
            encoding.Set(EncoderKeys.GopSize, (uint)(_settings.FramesPerSecond * 2));
            encoding.Set(EncoderKeys.BPictureCount, 2u);
            // The highest preset in practice: measured at 4K on NVIDIA, 100 takes more than twice as long for no
            // gain in quality.
            encoding.Set(EncoderKeys.QualityVsSpeed, 70u);
        }

        return encoding;
    }

    private int AddSound(int bitsPerSecond)
    {
        using IMFMediaType output = CreateSoundType(AudioFormatGuids.Aac);
        output.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)bitsPerSecond / 8);
        int stream = _writer.AddStream(output);

        const uint block = SoundRecorder.Channels * sizeof(short);
        using IMFMediaType input = CreateSoundType(AudioFormatGuids.Pcm);
        input.Set(MediaTypeAttributeKeys.AudioBlockAlignment, block);
        input.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, block * SoundRecorder.SampleRate);
        _writer.SetInputMediaType(stream, input, null!);
        return stream;
    }

    private static IMFMediaType CreateSoundType(Guid format)
    {
        IMFMediaType type = MediaFactory.MFCreateMediaType();
        type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
        type.Set(MediaTypeAttributeKeys.Subtype, format);
        type.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
        type.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)SoundRecorder.SampleRate);
        type.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)SoundRecorder.Channels);
        return type;
    }
}
