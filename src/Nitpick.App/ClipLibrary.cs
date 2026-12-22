using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace Nitpick.App;

/// <summary>
/// Keeps original recordings until they are exported or deleted, also across restarts. Belongs to the UI thread.
/// </summary>
internal sealed class ClipLibrary
{
    private const string InfoEnding = ".json";

    private readonly string _folder;
    private readonly List<RecordedClip> _unsaved = [];

    /// <summary>Finds the recordings of earlier sessions. Those that were exported already are deleted.</summary>
    internal ClipLibrary(string folder)
    {
        _folder = Directory.CreateDirectory(folder).FullName;
        foreach (string info in Directory.GetFiles(_folder, "*" + InfoEnding).Order(StringComparer.Ordinal))
        {
            string file = Path.ChangeExtension(info, ".mp4");
            if (Load(info) is { } clip && !clip.IsExported && new FileInfo(file) is { Exists: true, Length: > 0 })
                _unsaved.Add(clip with { File = file });
            else
                TryDelete(file);
        }
    }

    /// <summary>Recordings that were neither exported nor deleted, oldest first.</summary>
    internal IReadOnlyList<RecordedClip> Unsaved => _unsaved;

    /// <summary>
    /// Chooses the file for a new recording and stores what is known about it, so the recording is found again if the
    /// app ends unexpectedly. <see cref="Add"/> completes it.
    /// </summary>
    /// <returns><paramref name="clip"/> with its file.</returns>
    internal RecordedClip Prepare(RecordedClip clip)
    {
        string name = CaptureFileNames.CreateName("yyyy-MM-dd_HH-mm-ss", clip.Time);
        for (int copy = 1; ; copy++)
        {
            RecordedClip prepared = clip with { File = Path.Combine(_folder, copy == 1 ? $"{name}.mp4" : $"{name}_{copy}.mp4") };
            if (File.Exists(InfoFile(prepared)))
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
        TryDelete(clip.File);
    }

    /// <summary>Removes a recording that failed.</summary>
    internal static void Discard(RecordedClip prepared) => TryDelete(prepared.File);

    private static string InfoFile(RecordedClip clip) => Path.ChangeExtension(clip.File, InfoEnding);

    private static void Save(RecordedClip clip) => File.WriteAllText(InfoFile(clip), JsonSerializer.Serialize(clip));

    private static RecordedClip? Load(string info)
    {
        try
        {
            return JsonSerializer.Deserialize<RecordedClip>(File.ReadAllText(info));
        }
        catch (JsonException exception)
        {
            // The app or Windows ended while the file was written. The recording itself may be fine.
            Log.Write($"{info} is damaged: {exception.Message}");
            return new RecordedClip { Time = File.GetCreationTime(info), SdrWhiteNits = 200 };
        }
    }

    /// <summary>Deletes a recording for good, together with its information.</summary>
    /// <remarks>If another program has it open, the next start of the app tries again.</remarks>
    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            File.Delete(Path.ChangeExtension(file, InfoEnding));
        }
        catch (IOException exception)
        {
            Log.Write($"{file} could not be deleted: {exception.Message}");
        }
    }
}
