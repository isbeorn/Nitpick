using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Everything the user can configure, stored as <c>settings.json</c>.</summary>
internal sealed record AppSettings
{
    /// <summary>Where screenshots are saved. Environment variables such as <c>%USERPROFILE%</c> are expanded.</summary>
    public string Folder { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Nitpick");

    /// <summary>Saves game captures in a subfolder named after the game.</summary>
    public bool GameSubfolders { get; init; } = true;

    /// <summary>A .NET date format. Literal text needs single quotes, for example <c>'shot'_yyyy-MM-dd</c>.</summary>
    public string FileNamePattern { get; init; } = "yyyy-MM-dd_HH-mm-ss";

    /// <summary>Writes each screenshot to <see cref="Folder"/>. Otherwise only the editor saves it, on request.</summary>
    public bool SaveAutomatically { get; init; } = true;

    public SdrFormat SdrFormat { get; init; } = SdrFormat.NearLosslessPng;

    public PqMode PqFiles { get; init; } = PqMode.Auto;

    public ToneCurve DesktopCurve { get; init; } = ToneCurve.Exact;

    public ToneCurve GameCurve { get; init; } = ToneCurve.Balanced;

    /// <summary>
    /// Makes the capture key take the whole screen in fullscreen games, and the alternate key select a region.
    /// Otherwise games behave like the desktop.
    /// </summary>
    public bool FullScreenInGames { get; init; } = true;

    /// <summary>Includes the mouse cursor in captures.</summary>
    public bool IncludeCursor { get; init; }

    public bool PlaySound { get; init; } = true;

    /// <summary>A WAV file. Relative paths start at the app's own folder.</summary>
    public string SoundFile { get; init; } = @"Assets\camera-shutter-snap.wav";

    public bool ShowNotification { get; init; } = true;

    /// <summary>Opens each screenshot in the editor instead of showing a notification.</summary>
    public bool OpenEditor { get; init; }

    /// <summary>Extends <see cref="OpenEditor"/> to fullscreen games, which lose the focus then.</summary>
    public bool OpenEditorInGames { get; init; }

    /// <summary>Asks before the editor deletes a screenshot. The question itself can turn this off.</summary>
    public bool AskBeforeDeleting { get; init; } = true;

    /// <summary>Delay of the "Capture region after delay" command.</summary>
    public int DelaySeconds { get; init; } = 3;

    /// <summary>One of <see cref="UiLanguage.All"/>, or empty for the language of Windows.</summary>
    public string Language { get; init; } = "";

    public UpdateMode Updates { get; init; }

    public RecordingSettings Recording { get; init; } = new();

    public HindsightSettings Hindsight { get; init; } = new();

    public HotkeySettings Hotkeys { get; init; } = new();

    /// <summary>Corrections to game detection, matched by full executable path.</summary>
    public IReadOnlyList<GameOverride> Games { get; init; } = [];

    /// <summary>Adds a game without any corrections yet.</summary>
    /// <exception cref="FormatException">The game is already listed.</exception>
    internal AppSettings AddGame(string executable) => Games.Any(g => g.Matches(executable))
        ? throw new FormatException(Strings.FormatAlreadyInList(executable))
        : this with { Games = [.. Games, new GameOverride(executable)] };

    internal AppSettings ChangeGame(string executable, Func<GameOverride, GameOverride> change) =>
        this with { Games = [.. Games.Select(g => g.Matches(executable) ? change(g) : g)] };

    internal AppSettings RemoveGame(string executable) =>
        this with { Games = [.. Games.Where(g => !g.Matches(executable))] };
}
