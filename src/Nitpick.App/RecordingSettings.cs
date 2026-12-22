using Nitpick.Recording;

namespace Nitpick.App;

/// <summary>How videos are recorded.</summary>
internal sealed record RecordingSettings
{
    /// <summary>30 or 60.</summary>
    public int FramesPerSecond { get; init; } = 60;

    /// <summary><see cref="SoundSource.App"/> records only the game, and all sounds when no game is recorded.</summary>
    public SoundSource Sound { get; init; } = SoundSource.App;

    public bool Microphone { get; init; }

    public bool IncludeCursor { get; init; } = true;
}
