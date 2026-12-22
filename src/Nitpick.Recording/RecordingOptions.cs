using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.Recording;

/// <summary>What to record.</summary>
/// <param name="Area">Part of the monitor in desktop pixels. Adjusted as in <see cref="RecordingArea.Fit"/>.</param>
/// <param name="ProcessId">The app to hear with <see cref="SoundSource.App"/>.</param>
/// <param name="Curve">How HDR is tone mapped if this PC can only record SDR.</param>
public sealed record RecordingOptions(
    MonitorInfo Monitor,
    PixelRect Area,
    int FramesPerSecond = 60,
    bool IncludeCursor = true,
    SoundSource Sound = SoundSource.All,
    int? ProcessId = null,
    bool Microphone = false,
    ToneCurve Curve = ToneCurve.Soft);
