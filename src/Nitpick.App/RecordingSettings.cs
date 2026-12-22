using Nitpick.Recording;
using Nitpick.Recording.Clips;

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

    /// <summary>Length at which a recording stops by itself, so none is forgotten. 0 means no limit.</summary>
    public int MaxMinutes { get; init; } = 5;

    /// <summary>Shows the running time in a corner of fullscreen games. It does not appear in the recording.</summary>
    public bool TimerInGames { get; init; } = true;

    /// <summary>What the clip window offers for exporting.</summary>
    public IReadOnlyList<ExportPreset> Presets { get; init; } = ExportPreset.Defaults;

    /// <summary>Name of the preset used last.</summary>
    public string? LastPreset { get; init; }
}
