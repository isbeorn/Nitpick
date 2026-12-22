using System.Globalization;

namespace Nitpick.App;

/// <summary>Paths of one capture's files. <paramref name="Pq"/> is only written for HDR content.</summary>
internal readonly record struct CaptureFileNames(string Sdr, string Pq)
{
    private static readonly string[] Endings = [".png", ".jpg", "_hdr.png", ".mp4"];

    /// <summary>Picks names no existing capture uses.</summary>
    /// <param name="game">Name of the captured game, or null.</param>
    internal static CaptureFileNames Choose(AppSettings settings, string? game, DateTime time)
    {
        string stem = ChooseStem(settings, settings.Folder, game, time);
        return new CaptureFileNames(stem + (settings.SdrFormat == SdrFormat.Jpg ? ".jpg" : ".png"), stem + "_hdr.png");
    }

    /// <summary>Picks a name for an exported recording that no existing file uses.</summary>
    /// <param name="game">Name of the recorded game, or null.</param>
    internal static string ChooseRecording(AppSettings settings, string? game, DateTime time) =>
        ChooseStem(settings, settings.Recording.Folder, game, time) + ".mp4";

    /// <summary>Returns a full path without extension.</summary>
    private static string ChooseStem(AppSettings settings, string folder, string? game, DateTime time)
    {
        folder = Environment.ExpandEnvironmentVariables(folder);
        if (settings.GameSubfolders && game is not null && Clean(game) is { Length: > 0 } subfolder)
            folder = Path.Combine(folder, subfolder);

        string name = CreateName(settings.FileNamePattern, time);
        for (int copy = 1; ; copy++)
        {
            string stem = Path.Combine(folder, copy == 1 ? name : $"{name}_{copy}");
            if (!Endings.Any(ending => File.Exists(stem + ending)))
                return stem;
        }
    }

    /// <summary>Applies a file name pattern, without extension.</summary>
    /// <exception cref="FormatException">The pattern is not a valid date format.</exception>
    internal static string CreateName(string pattern, DateTime time)
    {
        try
        {
            return Clean(time.ToString(pattern, CultureInfo.InvariantCulture));
        }
        catch (FormatException exception)
        {
            throw new FormatException($"\"{pattern}\" is not a valid file name pattern.", exception);
        }
    }

    /// <summary>Removes characters Windows does not allow in file names.</summary>
    private static string Clean(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = string.Concat(name.Select(c => invalid.Contains(c) ? ' ' : c));
        return string.Join(' ', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
    }
}
