using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace Nitpick.App;

/// <summary>
/// Keeps original recordings until they are exported or deleted, also across restarts. What is known about each is
/// stored apart from the video, so recordings are still found after the videos folder was changed. Belongs to the UI
/// thread.
/// </summary>
internal sealed class ClipLibrary
{
    private const string InfoEnding = ".json";

    private readonly string _folder;
    private readonly List<RecordedClip> _unsaved = [];

    /// <summary>Finds the recordings of earlier sessions. Those that were exported already are deleted.</summary>
    /// <param name="folder">Where information about the recordings is stored.</param>
    internal ClipLibrary(string folder)
    {
        _folder = Directory.CreateDirectory(folder).FullName;
        foreach (string info in Directory.GetFiles(_folder, "*" + InfoEnding).Order(StringComparer.Ordinal))
        {
            RecordedClip clip = Load(info);
            if (!clip.IsExported && new FileInfo(clip.File) is { Exists: true, Length: > 0 })
                _unsaved.Add(clip);
            else if (Directory.Exists(Path.GetPathRoot(clip.File)))
                TryDelete(clip);
        }
    }

    /// <summary>Recordings that were neither exported nor deleted, oldest first.</summary>
    internal IReadOnlyList<RecordedClip> Unsaved => _unsaved;

    /// <summary>
    /// Chooses the file for a new recording and stores what is known about it, so the recording is found again if the
    /// app ends unexpectedly. <see cref="Add"/> completes it.
    /// </summary>
    /// <param name="folder">Where the recording is written. Created if needed.</param>
    /// <returns><paramref name="clip"/> with its file.</returns>
    internal RecordedClip Prepare(RecordedClip clip, string folder)
    {
        folder = Directory.CreateDirectory(folder).FullName;
        string name = CaptureFileNames.CreateName("yyyy-MM-dd_HH-mm-ss", clip.Time);
        for (int copy = 1; ; copy++)
        {
            RecordedClip prepared = clip with { File = Path.Combine(folder, copy == 1 ? $"{name}.mp4" : $"{name}_{copy}.mp4") };
            if (File.Exists(prepared.File) || File.Exists(InfoFile(prepared)))
                continue;

            Save(prepared);
            return prepared;
        }
    }

    /// <summary>Lists a finished recording.</summary>
    internal RecordedClip Add(RecordedClip prepared, TimeSpan length)
    {
        RecordedClip clip = prepared with { Length = length };
        Save(clip);
        _unsaved.Add(clip);
        return clip;
    }

    /// <summary>Remembers that the original may be deleted. It stays usable until <see cref="Delete"/>.</summary>
    internal void SetExported(string file)
    {
        if (Find(file) is not { } clip)
            return;

        RecordedClip exported = clip with { IsExported = true };
        Save(exported);
        _unsaved[_unsaved.IndexOf(clip)] = exported;
    }

    internal RecordedClip? Find(string file) => _unsaved.Find(clip => clip.File == file);

    /// <summary>Deletes a recording. One that was never exported goes to the recycle bin.</summary>
    internal void Delete(RecordedClip clip)
    {
        if (!clip.IsExported && File.Exists(clip.File))
            FileSystem.DeleteFile(clip.File, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        _unsaved.RemoveAll(other => other.File == clip.File);
        TryDelete(clip);
    }

    /// <summary>Removes a recording that failed.</summary>
    internal void Discard(RecordedClip prepared) => TryDelete(prepared);

    private string InfoFile(RecordedClip clip) => Path.Combine(_folder, Path.GetFileNameWithoutExtension(clip.File) + InfoEnding);

    private void Save(RecordedClip clip) => File.WriteAllText(InfoFile(clip), JsonSerializer.Serialize(clip));

    private static RecordedClip Load(string info)
    {
        // The first version kept the video next to its information and did not store its path.
        string neighbor = Path.ChangeExtension(info, ".mp4");
        try
        {
            RecordedClip? clip = JsonSerializer.Deserialize<RecordedClip>(File.ReadAllText(info));
            if (clip is not null)
                return clip.File.Length > 0 ? clip : clip with { File = neighbor };
        }
        catch (JsonException exception)
        {
            // The app or Windows ended while the file was written. The recording itself may be fine.
            Log.Write($"{info} is damaged: {exception.Message}");
        }

        return new RecordedClip { File = neighbor, Time = File.GetCreationTime(info), SdrWhiteNits = 200 };
    }

    /// <summary>Deletes a recording for good, together with its information.</summary>
    /// <remarks>If another program has it open, the next start of the app tries again.</remarks>
    private void TryDelete(RecordedClip clip)
    {
        try
        {
            if (File.Exists(clip.File))
                File.Delete(clip.File);
            File.Delete(InfoFile(clip));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Write($"{clip.File} could not be deleted: {exception.Message}");
        }
    }
}
