using Nitpick.Editor.Clips;
using Nitpick.Recording;
using Nitpick.Recording.Clips;

namespace Nitpick.App;

/// <summary>How videos are recorded.</summary>
internal sealed record RecordingSettings
{
    private const string ScratchName = "Scratch";

    /// <summary>Where exported clips are saved. Environment variables such as <c>%USERPROFILE%</c> are expanded.</summary>
    public string Folder { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Nitpick");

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

    /// <summary>The user's export presets. Null means the built-in ones, so that these can improve with an update.</summary>
    public IReadOnlyList<ExportPreset>? Presets { get; init; }

    /// <summary>Name of the preset used last.</summary>
    public string? LastPreset { get; init; }

    /// <summary>The resolution of the picture in the clip editor.</summary>
    public PreviewSize PreviewSize { get; init; } = PreviewSize.Full;

    /// <summary>What the clip window offers for exporting.</summary>
    internal IReadOnlyList<ExportPreset> OfferedPresets => Presets ?? ExportPreset.Defaults;

    /// <summary>Where original recordings wait until they are exported.</summary>
    internal string ScratchFolder => Path.Combine(Environment.ExpandEnvironmentVariables(Folder), ScratchName);

    internal RecordingSettings WithPresets(IReadOnlyList<ExportPreset> presets, string? last) =>
        this with { Presets = presets.SequenceEqual(ExportPreset.Defaults) ? null : presets, LastPreset = last };
}
