using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.Recording;

/// <summary>What to record.</summary>
/// <param name="Area">Part of the monitor in desktop pixels. Odd sizes are cut to even ones, which video requires.</param>
/// <param name="ProcessId">The app to hear with <see cref="SoundSource.App"/>.</param>
public sealed record RecordingOptions(
    string Path,
    MonitorInfo Monitor,
    PixelRect Area,
    int FramesPerSecond = 60,
    bool IncludeCursor = true,
    SoundSource Sound = SoundSource.All,
    int? ProcessId = null,
    bool Microphone = false);
